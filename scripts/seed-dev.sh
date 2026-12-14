#!/bin/bash
# scripts/seed-dev.sh
# Crea datos de desarrollo para probar aislamiento entre sucursales:
# - Sucursal 2 de la misma empresa (PuntoVentaArca=2)
# - Usuario vendedor en sucursal 2 (usando comando crear-usuario)
#
# SOLO para desarrollo. NO corre en producción (no está en migraciones EF).
# Requiere: docker compose up -d y haber ejecutado scripts/crear-admin.sh antes.
#
# Uso: sh scripts/seed-dev.sh
#
# Variables de entorno opcionales:
#   SEED_SUCURSAL_NOMBRE     - Nombre sucursal 2 (default: "Sucursal Norte (Dev)")
#   SEED_PUNTO_VENTA         - Punto de venta ARCA (default: 2)
#   SEED_VENDEDOR_EMAIL      - Email vendedor (default: "vendedor2@demo.local")
#   SEED_VENDEDOR_NOMBRE     - Nombre vendedor (default: "Vendedor Sucursal 2")
#   SEED_VENDEDOR_ROL        - Rol (default: "Vendedor")
#   SEED_VENDEDOR_REQUIERE_2FA - Requiere 2FA (default: "false")

set -euo pipefail

# Colores
RED='\033[0;31m'
GREEN='\033[0;32m'
YELLOW='\033[1;33m'
BLUE='\033[0;34m'
NC='\033[0m'

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
PROJECT_ROOT="$(dirname "$SCRIPT_DIR")"
SECRETS_DIR="$PROJECT_ROOT/secrets"

# Configuración por defecto (sobrescribibles con env vars)
SEED_SUCURSAL_NOMBRE="${SEED_SUCURSAL_NOMBRE:-Sucursal Norte (Dev)}"
SEED_PUNTO_VENTA="${SEED_PUNTO_VENTA:-2}"
SEED_VENDEDOR_EMAIL="${SEED_VENDEDOR_EMAIL:-vendedor2@demo.local}"
SEED_VENDEDOR_NOMBRE="${SEED_VENDEDOR_NOMBRE:-Vendedor Sucursal 2}"
SEED_VENDEDOR_ROL="${SEED_VENDEDOR_ROL:-Vendedor}"
SEED_VENDEDOR_REQUIERE_2FA="${SEED_VENDEDOR_REQUIERE_2FA:-false}"
SEED_VENDEDOR_PASSWORD_FILE="$SECRETS_DIR/seed_vendedor2_password.txt"

echo -e "${BLUE}=== Seed Dev - Configuración ===${NC}"
echo "  Sucursal:           $SEED_SUCURSAL_NOMBRE (PuntoVenta: $SEED_PUNTO_VENTA)"
echo "  Vendedor email:     $SEED_VENDEDOR_EMAIL"
echo "  Vendedor nombre:    $SEED_VENDEDOR_NOMBRE"
echo "  Vendedor rol:       $SEED_VENDEDOR_ROL"
echo "  Requiere 2FA:       $SEED_VENDEDOR_REQUIERE_2FA"
echo "  Password file:      $SEED_VENDEDOR_PASSWORD_FILE"
echo ""

# 1. Verificar que docker compose está corriendo
echo -e "${BLUE}=== Verificando servicios Docker ===${NC}"
if ! docker compose ps api --format '{{.Status}}' | grep -q "healthy"; then
    echo -e "${RED}✗${NC} El servicio 'api' no está healthy. Ejecuta 'docker compose up -d' primero."
    exit 1
fi
if ! docker compose ps postgres --format '{{.Status}}' | grep -q "healthy"; then
    echo -e "${RED}✗${NC} El servicio 'postgres' no está healthy."
    exit 1
fi
echo -e "${GREEN}✓${NC} Servicios api y postgres están healthy"

# 2. Generar secret de contraseña para vendedor si no existe
if [[ -f "$SEED_VENDEDOR_PASSWORD_FILE" ]]; then
    echo -e "${GREEN}✓${NC} Secret vendedor ya existe: $SEED_VENDEDOR_PASSWORD_FILE"
else
    echo -e "${YELLOW}→${NC} Generando secret vendedor: $SEED_VENDEDOR_PASSWORD_FILE"
    mkdir -p "$SECRETS_DIR"
    chmod 700 "$SECRETS_DIR"
    openssl rand -base64 32 | tr -d '\r\n' > "$SEED_VENDEDOR_PASSWORD_FILE"
    chmod 600 "$SEED_VENDEDOR_PASSWORD_FILE"
    echo -e "${GREEN}  ✓ Creado${NC}"
fi

# 3. Crear sucursal 2 vía SQL directo (idempotente)
# Usamos el rol enlatado (superusuario) vía docker compose exec postgres
echo -e "${BLUE}=== Creando sucursal 2 (idempotente) ===${NC}"

# Leer password del superusuario desde secret
DB_PASSWORD_FILE="$SECRETS_DIR/db_password.txt"
if [[ ! -f "$DB_PASSWORD_FILE" ]]; then
    echo -e "${RED}✗${NC} No se encuentra $DB_PASSWORD_FILE. Ejecuta scripts/dev-secrets.sh primero."
    exit 1
fi
DB_PASSWORD=$(cat "$DB_PASSWORD_FILE" | tr -d '\n')

SQL_CREAR_SUCURSAL="
DO \$\$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM \"Sucursales\" WHERE \"Id\" = 2) THEN
        INSERT INTO \"Sucursales\" (\"Id\", \"EmpresaId\", \"Nombre\", \"PuntoVentaArca\", \"EsPrincipal\", \"Activa\")
        VALUES (2, 1, '$SEED_SUCURSAL_NOMBRE', $SEED_PUNTO_VENTA, false, true);
        RAISE NOTICE 'Sucursal 2 creada';
    ELSE
        RAISE NOTICE 'Sucursal 2 ya existe';
    END IF;
END \$\$;
"

echo "Ejecutando SQL en postgres..."
docker compose exec -T \
    -e PGPASSWORD="$DB_PASSWORD" \
    postgres \
    psql -U enlatado -d enlatado -v ON_ERROR_STOP=1 -c "$SQL_CREAR_SUCURSAL"

echo -e "${GREEN}✓${NC} Sucursal 2 lista"

# 4. Crear usuario vendedor en sucursal 2 usando el comando CLI crear-usuario
echo -e "${BLUE}=== Creando usuario vendedor en sucursal 2 ===${NC}"

# Exportar variables para docker compose exec
export USUARIO_EMAIL="$SEED_VENDEDOR_EMAIL"
export USUARIO_PASSWORD_FILE="/run/secrets/seed_vendedor2_password"
export USUARIO_SUCURSAL_ID="2"
export USUARIO_ROL="$SEED_VENDEDOR_ROL"
export USUARIO_NOMBRE_COMPLETO="$SEED_VENDEDOR_NOMBRE"
export USUARIO_REQUIERE_2FA="$SEED_VENDEDOR_REQUIERE_2FA"
export USUARIO_ACTIVO="true"

# El secret seed_vendedor2_password debe estar definido en docker-compose.yml
# Para simplificar, usamos docker compose run --rm con el secret montado ad-hoc
# ya que no está predefinido en el compose.

echo "Ejecutando crear-usuario en contenedor api..."

# Usamos docker compose run --rm para montar el secret temporalmente
# MSYS_NO_PATHCONV=1 evita que Git Bash en Windows convierta rutas estilo Unix
# (ej. /run/secrets/...) a rutas de Windows (ej. C:\run\secrets\...).
# Ver: https://github.com/git-for-windows/git/wiki/MSYS2-path-conversion

# Los argumentos llegan al ENTRYPOINT (docker-entrypoint.sh), que hace
# `exec dotnet Api.dll "$@"` → acá solo pasamos "crear-usuario", NO "dotnet Api.dll ...".
# --rm asegura que el contenedor se elimine al terminar (docker ps -a | grep api-run queda vacío).

MSYS_NO_PATHCONV=1 docker compose run --rm \
    -e USUARIO_EMAIL="$USUARIO_EMAIL" \
    -e USUARIO_SUCURSAL_ID="$USUARIO_SUCURSAL_ID" \
    -e USUARIO_ROL="$USUARIO_ROL" \
    -e USUARIO_NOMBRE_COMPLETO="$USUARIO_NOMBRE_COMPLETO" \
    -e USUARIO_REQUIERE_2FA="$USUARIO_REQUIERE_2FA" \
    -e USUARIO_ACTIVO="$USUARIO_ACTIVO" \
    -e USUARIO_PASSWORD_FILE="/run/secrets/seed_vendedor2_password" \
    -v "$SEED_VENDEDOR_PASSWORD_FILE:/run/secrets/seed_vendedor2_password:ro" \
    api \
    crear-usuario

EXIT_CODE=$?

echo ""
if [[ $EXIT_CODE -eq 0 ]]; then
    echo -e "${GREEN}=== SEED DEV COMPLETADO ===${NC}"
    echo -e "Sucursal 2: ${BLUE}$SEED_SUCURSAL_NOMBRE${NC} (PuntoVenta: $SEED_PUNTO_VENTA)"
    echo -e "Vendedor:   ${BLUE}$SEED_VENDEDOR_EMAIL${NC} (Sucursal 2, Rol: $SEED_VENDEDOR_ROL)"
    echo -e "Password:   guardada en ${YELLOW}$SEED_VENDEDOR_PASSWORD_FILE${NC}"
    echo ""
    echo -e "Para probar aislamiento:"
    echo -e "  1. Login vendedor sucursal 2:"
    echo -e "     curl -X POST http://localhost:8080/api/v1/auth/login \\"
    echo -e "       -H 'Content-Type: application/json' \\"
    echo -e "       -d '{\"email\":\"$SEED_VENDEDOR_EMAIL\",\"password\":\"$(cat $SEED_VENDEDOR_PASSWORD_FILE)\"}'"
    echo -e "  2. Con ese token, GET /api/v1/productos → debería ver SOLO productos de sucursal 2"
    echo -e "  3. Login admin (sucursal 1) → GET /api/v1/productos → ve productos de sucursal 1"
else
    echo -e "${RED}=== ERROR ===${NC}"
    echo -e "El comando crear-usuario falló con código $EXIT_CODE"
    exit $EXIT_CODE
fi