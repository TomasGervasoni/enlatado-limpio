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

echo ""
echo "=== Secrets generados ==="
ls -la "$SECRETS_DIR"
echo ""
echo "IMPORTANTE: Agregar 'secrets/' a .gitignore si no está (ya debería estarlo)."
echo "NUNCA commitear la carpeta secrets/ ni su contenido."
