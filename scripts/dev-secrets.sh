#!/bin/bash
# scripts/dev-secrets.sh
# Genera secrets locales para desarrollo (./secrets/)
# NO sobrescribe archivos existentes. Ejecutar una vez antes de 'docker compose up'.
# Los archivos generados se ignoran por .gitignore (secrets/).

set -euo pipefail

SECRETS_DIR="$(dirname "$0")/../secrets"
mkdir -p "$SECRETS_DIR"
chmod 700 "$SECRETS_DIR"

# Función: crea archivo solo si no existe
create_if_missing() {
    local file="$1"
    local generator="$2"
    local description="$3"

    if [[ -f "$file" ]]; then
        echo "✓ $description ya existe: $file (no se toca)"
    else
        echo "→ Generando $description: $file"
        eval "$generator" > "$file"
        chmod 600 "$file"
        echo "  ✓ Creado"
    fi
}

echo "=== Generando secrets de desarrollo en $SECRETS_DIR ==="

# 1. db_password.txt - Password del superusuario postgres (enlatado)
create_if_missing \
    "$SECRETS_DIR/db_password.txt" \
    'openssl rand -base64 32 | tr -d "\r\n"' \
    "Password superusuario postgres (enlatado)"

# 2. db_app_password.txt - Password del rol ecommerce_app (NO superusuario)
create_if_missing \
    "$SECRETS_DIR/db_app_password.txt" \
    'openssl rand -base64 32 | tr -d "\r\n"' \
    "Password rol ecommerce_app (app)"

# 3. jwt_private_key.pem - Clave privada RSA 2048 para firmar JWT
create_if_missing \
    "$SECRETS_DIR/jwt_private_key.pem" \
    'openssl genrsa 2048' \
    "Clave privada JWT (RSA 2048)"

# 4. jwt_public_key.pem - Clave pública derivada de la privada
if [[ ! -f "$SECRETS_DIR/jwt_public_key.pem" ]]; then
    if [[ -f "$SECRETS_DIR/jwt_private_key.pem" ]]; then
        echo "→ Generando clave pública JWT: $SECRETS_DIR/jwt_public_key.pem"
        openssl rsa -in "$SECRETS_DIR/jwt_private_key.pem" -pubout > "$SECRETS_DIR/jwt_public_key.pem"
        chmod 644 "$SECRETS_DIR/jwt_public_key.pem"
        echo "  ✓ Creada"
    else
        echo "⚠ No se puede generar jwt_public_key.pem sin jwt_private_key.pem"
    fi
else
    echo "✓ Clave pública JWT ya existe: $SECRETS_DIR/jwt_public_key.pem (no se toca)"
fi

# 5. arca_cert.pfx - Certificado ARCA (dummy vacío para desarrollo)
# En producción se reemplaza con el certificado real .pfx
create_if_missing \
    "$SECRETS_DIR/arca_cert.pfx" \
    'echo "DUMMY_CERTIFICATE_REPLACE_IN_PRODUCTION"' \
    "Certificado ARCA (dummy)"

# 6. arca_cert_password.txt - Password del certificado ARCA (dummy)
create_if_missing \
    "$SECRETS_DIR/arca_cert_password.txt" \
    'echo "dummy_password"' \
    "Password certificado ARCA (dummy)"

# 7. mercadopago_access_token.txt - Access Token MP (sandbox dummy)
create_if_missing \
    "$SECRETS_DIR/mercadopago_access_token.txt" \
    'echo "TEST_ACCESS_TOKEN_SANDBOX"' \
    "MercadoPago Access Token (sandbox dummy)"

# 8. mercadopago_webhook_secret.txt - Webhook Secret MP (para validar firma HMAC)
create_if_missing \
    "$SECRETS_DIR/mercadopago_webhook_secret.txt" \
    'openssl rand -base64 32 | tr -d "\r\n"' \
    "MercadoPago Webhook Secret (HMAC-SHA256)"

# 9. vapid_private_key.txt - Clave privada VAPID (ECDSA P-256) para Web Push
# RFC 8292: la clave privada se usa para firmar JWTs de autenticación al push service
create_if_missing \
    "$SECRETS_DIR/vapid_private_key.txt" \
    'openssl ecparam -genkey -name prime256v1 -noout | openssl ec -outform DER | tail -c +8 | head -c 32 | base64 | tr "+/" "-_" | tr -d "=\r\n"' \
    "Clave privada VAPID (ECDSA P-256, base64url)"

# 10. vapid_public_key.txt - Clave pública VAPID derivada de la privada
# Se envía al cliente (frontend) para que el navegador la use al suscribirse
if [[ ! -f "$SECRETS_DIR/vapid_public_key.txt" ]]; then
    if [[ -f "$SECRETS_DIR/vapid_private_key.txt" ]]; then
        echo "→ Generando clave pública VAPID: $SECRETS_DIR/vapid_public_key.txt"
        # Convertir privada (base64url) a pública (base64url, uncompressed point 0x04 + X + Y)
        python3 -c "
import base64, sys
# Leer privada base64url -> bytes
with open('$SECRETS_DIR/vapid_private_key.txt') as f:
    priv_b64url = f.read().strip()
# base64url -> base64 estándar
priv_b64 = priv_b64url.replace('-', '+').replace('_', '/')
# Padding
priv_b64 += '=' * (-len(priv_b64) % 4)
priv_bytes = base64.b64decode(priv_b64)
# Derivar pública con cryptography (si está) o fallback a openssl
try:
    from cryptography.hazmat.primitives.asymmetric import ec
    from cryptography.hazmat.primitives import serialization
    priv_key = ec.derive_private_key(int.from_bytes(priv_bytes, 'big'), ec.SECP256R1())
    pub_bytes = priv_key.public_key().public_bytes(
        encoding=serialization.Encoding.X962,
        format=serialization.PublicFormat.UncompressedPoint
    )
    # Uncompressed point: 0x04 + X(32) + Y(32) = 65 bytes
    pub_b64url = base64.urlsafe_b64encode(pub_bytes).decode().rstrip('=')
    print(pub_b64url)
except ImportError:
    # Fallback: usar openssl para derivar
    import subprocess, tempfile, os
    with tempfile.NamedTemporaryFile(mode='wb', delete=False, suffix='.der') as f:
        f.write(b'\\x30\\x41\\x02\\x01\\x01\\x04\\x20' + priv_bytes + b'\\xa0\\x07\\x06\\x05\\x2b\\x81\\x04\\x00\\x0a\\x03\\x42\\x00\\x04' + b'\\x00'*64)  # estructura DER aproximada
        der_path = f.name
    try:
        result = subprocess.run(['openssl', 'ec', '-inform', 'DER', '-in', der_path, '-pubout', '-outform', 'DER'], capture_output=True)
        if result.returncode == 0:
            # DER public key: 0x30 0x59 0x30 0x13 0x06 0x07 0x2a 0x86 0x48 0xce 0x3d 0x02 0x01 0x06 0x08 0x2a 0x86 0x48 0xce 0x3d 0x03 0x01 0x07 0x03 0x42 0x00 [65 bytes uncompressed]
            der_pub = result.stdout
            # Buscar 0x04 (uncompressed point marker)
            idx = der_pub.find(b'\\x04')
            if idx >= 0 and len(der_pub) >= idx + 66:
                pub_point = der_pub[idx:idx+66]
                pub_b64url = base64.urlsafe_b64encode(pub_point).decode().rstrip('=')
                print(pub_b64url)
            else:
                print('ERROR_DERIVING_PUBLIC_KEY', file=sys.stderr)
        else:
            print('ERROR_OPENSSL', file=sys.stderr)
    finally:
        os.unlink(der_path)
" > "$SECRETS_DIR/vapid_public_key.txt"
        chmod 644 "$SECRETS_DIR/vapid_public_key.txt"
        echo "  ✓ Creada"
    else
        echo "⚠ No se puede generar vapid_public_key.txt sin vapid_private_key.txt"
    fi
else
    echo "✓ Clave pública VAPID ya existe: $SECRETS_DIR/vapid_public_key.txt (no se toca)"
fi

echo ""
echo "=== Secrets generados ==="
ls -la "$SECRETS_DIR"
echo ""
echo "IMPORTANTE: Agregar 'secrets/' a .gitignore si no está (ya debería estarlo)."
echo "NUNCA commitear la carpeta secrets/ ni su contenido."
