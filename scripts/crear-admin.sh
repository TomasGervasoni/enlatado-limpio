#!/bin/bash
# scripts/crear-admin.sh
# Crea el primer usuario administrador de forma segura en Docker Compose.
# Genera (si no existe) el secret admin_password.txt con openssl,
# y ejecuta el comando crear-admin dentro del contenedor api.
# Imprime al final el email y DÓNDE está la contraseña (NO la imprime).
#
# Uso: sh scripts/crear-admin.sh
#
# Variables de entorno opcionales (se pueden sobrescribir):
#   ADMIN_EMAIL          - Email del admin (default: admin@demo.local)
#   ADMIN_SUCURSAL_ID    - ID de sucursal (default: 1)
#   ADMIN_NOMBRE_COMPLETO - Nombre completo (default: "Administrador")

set -euo pipefail

# Colores para output
RED='\033[0;31m'
GREEN='\033[0;32m'
YELLOW='\033[1;33m'
BLUE='\033[0;34m'
NC='\033[0m' # No Color

# Configuración por defecto (pueden sobrescribirse con variables de entorno)
ADMIN_EMAIL="${ADMIN_EMAIL:-admin@demo.local}"
ADMIN_SUCURSAL_ID="${ADMIN_SUCURSAL_ID:-1}"
ADMIN_NOMBRE_COMPLETO="${ADMIN_NOMBRE_COMPLETO:-Administrador}"

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
PROJECT_ROOT="$(dirname "$SCRIPT_DIR")"
SECRETS_DIR="$PROJECT_ROOT/secrets"
ADMIN_PASSWORD_FILE="$SECRETS_DIR/admin_password.txt"

echo -e "${BLUE}=== Crear Admin - Configuración ===${NC}"
echo "  Email:           $ADMIN_EMAIL"
echo "  Sucursal ID:     $ADMIN_SUCURSAL_ID"
echo "  Nombre completo: $ADMIN_NOMBRE_COMPLETO"
echo "  Password file:   $ADMIN_PASSWORD_FILE"
echo ""

# 1. Generar secret de contraseña si no existe
if [[ -f "$ADMIN_PASSWORD_FILE" ]]; then
    echo -e "${GREEN}✓${NC} Secret de contraseña ya existe: $ADMIN_PASSWORD_FILE (no se toca)"
else
    echo -e "${YELLOW}→${NC} Generando secret de contraseña admin: $ADMIN_PASSWORD_FILE"
    mkdir -p "$SECRETS_DIR"
    chmod 700 "$SECRETS_DIR"
    # Generar password seguro: 32 bytes base64 = 43 chars, muy fuerte
    openssl rand -base64 32 | tr -d '\r\n' > "$ADMIN_PASSWORD_FILE"
    chmod 600 "$ADMIN_PASSWORD_FILE"
    echo -e "${GREEN}  ✓ Creado${NC} (43 caracteres, base64, 256 bits de entropía)"
fi

# 2. Verificar que docker compose está corriendo (api debe estar healthy)
echo -e "${BLUE}=== Verificando servicios Docker ===${NC}"
if ! docker compose ps api --format '{{.Status}}' | grep -q "healthy"; then
    echo -e "${RED}✗${NC} El servicio 'api' no está healthy. Ejecuta 'docker compose up -d' primero."
    exit 1
fi
echo -e "${GREEN}✓${NC} Servicio api está healthy"

# 3. Ejecutar comando crear-admin en un contenedor NUEVO y efímero del servicio api.
# Usamos SIEMPRE `docker compose run --rm` (NUNCA `exec` sobre el contenedor corriendo
# ni `run` sin --rm): así el contenedor termina solo al finalizar el comando y no
# quedan contenedores "api-run" colgados (verificable con: docker ps -a | grep api-run).
# Los argumentos llegan al ENTRYPOINT (docker-entrypoint.sh), que hace
# `exec dotnet Api.dll "$@"` → acá solo pasamos "crear-admin", NO "dotnet Api.dll ...".
echo -e "${BLUE}=== Ejecutando crear-admin en contenedor api (run --rm) ===${NC}"

# MSYS_NO_PATHCONV=1 evita que Git Bash en Windows convierta rutas estilo Unix
# (ej. /run/secrets/...) a rutas de Windows (ej. C:\run\secrets\...).
# Ver: https://github.com/git-for-windows/git/wiki/MSYS2-path-conversion

MSYS_NO_PATHCONV=1 docker compose run --rm \
    -e ADMIN_EMAIL="$ADMIN_EMAIL" \
    -e ADMIN_SUCURSAL_ID="$ADMIN_SUCURSAL_ID" \
    -e ADMIN_NOMBRE_COMPLETO="$ADMIN_NOMBRE_COMPLETO" \
    -e ADMIN_PASSWORD_FILE="/run/secrets/admin_password" \
    api \
    crear-admin

EXIT_CODE=$?

echo ""
if [[ $EXIT_CODE -eq 0 ]]; then
    echo -e "${GREEN}=== ÉXITO ===${NC}"
    echo -e "Usuario admin creado/verificado:"
    echo -e "  Email: ${BLUE}$ADMIN_EMAIL${NC}"
    echo -e "  Contraseña guardada en: ${YELLOW}$ADMIN_PASSWORD_FILE${NC} (secret Docker: admin_password)"
    echo -e ""
    echo -e "${YELLOW}IMPORTANTE:${NC} La contraseña NO se muestra por seguridad."
    echo -e "Para verla: ${BLUE}cat $ADMIN_PASSWORD_FILE${NC}"
    echo -e "Para login: ${BLUE}curl -X POST http://localhost:8080/api/v1/auth/login -H 'Content-Type: application/json' -d '{\"email\":\"$ADMIN_EMAIL\",\"password\":\"$(cat $ADMIN_PASSWORD_FILE)\"}'${NC}"
else
    echo -e "${RED}=== ERROR ===${NC}"
    echo -e "El comando crear-admin falló con código $EXIT_CODE"
    echo -e "Revisa los logs arriba para más detalles."
fi

exit $EXIT_CODE