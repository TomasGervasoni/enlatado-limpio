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

# 3.5. Crear productos de ejemplo para sucursal 1 (admin) y sucursal 2 (vendedor)
# Ropa: 2 productos con talles/colores y EAN-13 válidos
# Mercado: 2 productos con EAN-13 válidos
# Balanza: 1 producto con PLU
echo -e "${BLUE}=== Creando productos de ejemplo ===${NC}"

# Función para calcular dígito verificador GS1 (EAN-13)
# Pesos 3,1,3,1... desde la DERECHA (sin incluir el dígito verificador)
# (10 - (suma % 10)) % 10
gs1_check_digit() {
    local code12="$1"
    local sum=0
    local weight=1
    # Recorrer de derecha a izquierda
    for ((i=${#code12}-1; i>=0; i--)); do
        digit=${code12:i:1}
        if [[ $weight -eq 1 ]]; then
            sum=$((sum + digit * 3))
        else
            sum=$((sum + digit * 1))
        fi
        weight=$((3 - weight))  # Alterna entre 1 y 3
    done
    echo $(( (10 - (sum % 10)) % 10 ))
}

# Generar EAN-13 internos (prefijo 29 + sucursal 2d + secuencia 8d + DV)
# Para sucursal 1: 2901 + 00000001 + DV
# Para sucursal 2: 2902 + 00000001 + DV

# Productos para sucursal 1 (admin)
echo -e "${YELLOW}→${NC} Creando productos para sucursal 1 (admin)..."

# Ropa 1: Camisa - talles S,M,L / colores Azul,Blanco
# EAN base: 290100000001 (sin DV)
EAN_BASE="290100000001"
DV=$(gs1_check_digit "$EAN_BASE")
EAN_CAMISA="${EAN_BASE}${DV}"

# Ropa 2: Pantalón - talles 32,34,36 / colores Negro,Beige
EAN_BASE="290100000002"
DV=$(gs1_check_digit "$EAN_BASE")
EAN_PANTALON="${EAN_BASE}${DV}"

# Mercado 1: Leche 1L
EAN_BASE="290100000003"
DV=$(gs1_check_digit "$EAN_BASE")
EAN_LECHE="${EAN_BASE}${DV}"

# Mercado 2: Pan lactal
EAN_BASE="290100000004"
DV=$(gs1_check_digit "$EAN_BASE")
EAN_PAN="${EAN_BASE}${DV}"

# Balanza: Manzanas (PLU 1234, prefijo balanza 20)
# Formato balanza: 20 + PLU(5) + valor(5) + DV
# PLU=01234 (5 dígitos), valor=01500 (1.500 kg con 3 decimales = 01500)
# Total 12 dígitos: 200123401500
EAN_BASE="200123401500"
DV=$(gs1_check_digit "$EAN_BASE")
EAN_MANZANAS="${EAN_BASE}${DV}"

SQL_PRODUCTOS_SUC1=$(cat <<'SQLEOF'
DO $$
DECLARE
    v_producto_id INTEGER;
    v_variante_id INTEGER;
BEGIN
    -- Camisa (con variantes)
    INSERT INTO "Productos" ("SucursalId", "Codigo", "Nombre", "Descripcion", "PrecioLista", "PrecioCosto", "StockActual", "StockMinimo", "Unidad", "TieneVariantes", "Activo", "Atributos", "AlicuotaIva", "Creado")
    VALUES (1, 'CAMISA-001', 'Camisa Casual', 'Camisa de algodón 100%', 15000.00, 8000.00, 0, 2, 'Unidad', true, true, '{"codigoBarras": "2901000000015"}'::jsonb, 21.00, NOW())
    RETURNING "Id" INTO v_producto_id;

    -- Variantes Camisa: S-Azul, M-Azul, L-Azul, S-Blanco, M-Blanco, L-Blanco
    INSERT INTO "Variantes" ("ProductoId", "Sku", "Nombre", "Atributos", "PrecioExtra", "StockActual", "StockMinimo", "Activa", "Talle", "Color", "CodigoBarras")
    VALUES 
    (v_producto_id, 'CAMISA-001-S-AZUL', 'Camisa S Azul', '{}'::jsonb, 0, 10, 2, true, 'S', 'Azul', NULL),
    (v_producto_id, 'CAMISA-001-M-AZUL', 'Camisa M Azul', '{}'::jsonb, 0, 15, 2, true, 'M', 'Azul', NULL),
    (v_producto_id, 'CAMISA-001-L-AZUL', 'Camisa L Azul', '{}'::jsonb, 0, 8, 2, true, 'L', 'Azul', NULL),
    (v_producto_id, 'CAMISA-001-S-BLANCO', 'Camisa S Blanco', '{}'::jsonb, 0, 12, 2, true, 'S', 'Blanco', NULL),
    (v_producto_id, 'CAMISA-001-M-BLANCO', 'Camisa M Blanco', '{}'::jsonb, 0, 10, 2, true, 'M', 'Blanco', NULL),
    (v_producto_id, 'CAMISA-001-L-BLANCO', 'Camisa L Blanco', '{}'::jsonb, 0, 5, 2, true, 'L', 'Blanco', NULL);

    -- Pantalón (con variantes)
    INSERT INTO "Productos" ("SucursalId", "Codigo", "Nombre", "Descripcion", "PrecioLista", "PrecioCosto", "StockActual", "StockMinimo", "Unidad", "TieneVariantes", "Activo", "Atributos", "AlicuotaIva", "Creado")
    VALUES (1, 'PANTALON-001', 'Pantalón Chino', 'Pantalón chino stretch', 22000.00, 12000.00, 0, 1, 'Unidad', true, true, '{"codigoBarras": "2901000000022"}'::jsonb, 21.00, NOW())
    RETURNING "Id" INTO v_producto_id;

    INSERT INTO "Variantes" ("ProductoId", "Sku", "Nombre", "Atributos", "PrecioExtra", "StockActual", "StockMinimo", "Activa", "Talle", "Color", "CodigoBarras")
    VALUES 
    (v_producto_id, 'PANTALON-001-32-NEGRO', 'Pantalón 32 Negro', '{}'::jsonb, 0, 8, 1, true, '32', 'Negro', NULL),
    (v_producto_id, 'PANTALON-001-34-NEGRO', 'Pantalón 34 Negro', '{}'::jsonb, 0, 10, 1, true, '34', 'Negro', NULL),
    (v_producto_id, 'PANTALON-001-36-NEGRO', 'Pantalón 36 Negro', '{}'::jsonb, 0, 5, 1, true, '36', 'Negro', NULL),
    (v_producto_id, 'PANTALON-001-32-BEIGE', 'Pantalón 32 Beige', '{}'::jsonb, 0, 6, 1, true, '32', 'Beige', NULL),
    (v_producto_id, 'PANTALON-001-34-BEIGE', 'Pantalón 34 Beige', '{}'::jsonb, 0, 8, 1, true, '34', 'Beige', NULL),
    (v_producto_id, 'PANTALON-001-36-BEIGE', 'Pantalón 36 Beige', '{}'::jsonb, 0, 4, 1, true, '36', 'Beige', NULL);

    -- Leche 1L (sin variantes, producto de mercado)
    INSERT INTO "Productos" ("SucursalId", "Codigo", "Nombre", "Descripcion", "PrecioLista", "PrecioCosto", "StockActual", "StockMinimo", "Unidad", "TieneVariantes", "Activo", "Atributos", "AlicuotaIva", "Creado")
    VALUES (1, 'LECHE-001', 'Leche Entera 1L', 'Leche entera larga vida 1 litro', 1200.00, 800.00, 50, 10, 'Unidad', false, true, '{"codigoBarras": "2901000000039"}'::jsonb, 10.50, NOW());

    -- Pan Lactal (sin variantes, producto de mercado)
    INSERT INTO "Productos" ("SucursalId", "Codigo", "Nombre", "Descripcion", "PrecioLista", "PrecioCosto", "StockActual", "StockMinimo", "Unidad", "TieneVariantes", "Activo", "Atributos", "AlicuotaIva", "Creado")
    VALUES (1, 'PAN-001', 'Pan Lactal 500g', 'Pan lactal blanco 500g', 900.00, 500.00, 30, 5, 'Unidad', false, true, '{"codigoBarras": "2901000000046"}'::jsonb, 10.50, NOW());

    -- Manzanas (producto de balanza, se vende por peso)
    INSERT INTO "Productos" ("SucursalId", "Codigo", "Nombre", "Descripcion", "PrecioLista", "PrecioCosto", "StockActual", "StockMinimo", "Unidad", "TieneVariantes", "Activo", "Atributos", "AlicuotaIva", "Creado")
    VALUES (1, 'MANZANA-001', 'Manzanas Rojas', 'Manzanas rojas por kg', 2500.00, 1500.00, 100.000, 10.000, 'Kilogramo', false, true, '{"pluBalanza": "1234", "esBalanza": true}'::jsonb, 10.50, NOW());
END $$;
SQLEOF
)

echo "Ejecutando SQL para sucursal 1..."
docker compose exec -T \
    -e PGPASSWORD="$DB_PASSWORD" \
    postgres \
    psql -U enlatado -d enlatado -v ON_ERROR_STOP=1 -c "$SQL_PRODUCTOS_SUC1"

echo -e "${GREEN}✓${NC} Productos sucursal 1 creados"

# Productos para sucursal 2 (vendedor) - mismos productos pero códigos distintos
echo -e "${YELLOW}→${NC} Creando productos para sucursal 2 (vendedor)..."

# Precalcular EANs para sucursal 2 (prefijo 2902)
# 290200000001 -> DV=0 (suma= 3*1+1*0+3*0+1*0+3*0+1*0+3*0+1*0+3*0+1*0+3*2+1*9 = 3+0+0+0+0+0+0+0+0+0+6+9=18, 10-8=2? No wait)
# Let me just use the gs1_check_digit function
EAN_BASE="290200000001"
DV=$(gs1_check_digit "$EAN_BASE")
EAN_CAMISA_2="${EAN_BASE}${DV}"

EAN_BASE="290200000002"
DV=$(gs1_check_digit "$EAN_BASE")
EAN_PANTALON_2="${EAN_BASE}${DV}"

EAN_BASE="290200000003"
DV=$(gs1_check_digit "$EAN_BASE")
EAN_LECHE_2="${EAN_BASE}${DV}"

EAN_BASE="290200000004"
DV=$(gs1_check_digit "$EAN_BASE")
EAN_PAN_2="${EAN_BASE}${DV}"

EAN_BASE="200123401500"
DV=$(gs1_check_digit "$EAN_BASE")
EAN_MANZANAS_2="${EAN_BASE}${DV}"

SQL_PRODUCTOS_SUC2=$(cat <<'SQLEOF'
DO $$
DECLARE
    v_producto_id INTEGER;
BEGIN
    -- Camisa (con variantes)
    INSERT INTO "Productos" ("SucursalId", "Codigo", "Nombre", "Descripcion", "PrecioLista", "PrecioCosto", "StockActual", "StockMinimo", "Unidad", "TieneVariantes", "Activo", "Atributos", "AlicuotaIva", "Creado")
    VALUES (2, 'CAMISA-001', 'Camisa Casual', 'Camisa de algodón 100%', 15000.00, 8000.00, 0, 2, 'Unidad', true, true, '{"codigoBarras": "2902000000012"}'::jsonb, 21.00, NOW())
    RETURNING "Id" INTO v_producto_id;

    INSERT INTO "Variantes" ("ProductoId", "Sku", "Nombre", "Atributos", "PrecioExtra", "StockActual", "StockMinimo", "Activa", "Talle", "Color", "CodigoBarras")
    VALUES 
    (v_producto_id, 'CAMISA-001-S-AZUL', 'Camisa S Azul', '{}'::jsonb, 0, 5, 2, true, 'S', 'Azul', NULL),
    (v_producto_id, 'CAMISA-001-M-AZUL', 'Camisa M Azul', '{}'::jsonb, 0, 8, 2, true, 'M', 'Azul', NULL),
    (v_producto_id, 'CAMISA-001-L-AZUL', 'Camisa L Azul', '{}'::jsonb, 0, 3, 2, true, 'L', 'Azul', NULL),
    (v_producto_id, 'CAMISA-001-S-BLANCO', 'Camisa S Blanco', '{}'::jsonb, 0, 6, 2, true, 'S', 'Blanco', NULL),
    (v_producto_id, 'CAMISA-001-M-BLANCO', 'Camisa M Blanco', '{}'::jsonb, 0, 4, 2, true, 'M', 'Blanco', NULL),
    (v_producto_id, 'CAMISA-001-L-BLANCO', 'Camisa L Blanco', '{}'::jsonb, 0, 2, 2, true, 'L', 'Blanco', NULL);

    -- Pantalón
    INSERT INTO "Productos" ("SucursalId", "Codigo", "Nombre", "Descripcion", "PrecioLista", "PrecioCosto", "StockActual", "StockMinimo", "Unidad", "TieneVariantes", "Activo", "Atributos", "AlicuotaIva", "Creado")
    VALUES (2, 'PANTALON-001', 'Pantalón Chino', 'Pantalón chino stretch', 22000.00, 12000.00, 0, 1, 'Unidad', true, true, '{"codigoBarras": "2902000000029"}'::jsonb, 21.00, NOW())
    RETURNING "Id" INTO v_producto_id;

    INSERT INTO "Variantes" ("ProductoId", "Sku", "Nombre", "Atributos", "PrecioExtra", "StockActual", "StockMinimo", "Activa", "Talle", "Color", "CodigoBarras")
    VALUES 
    (v_producto_id, 'PANTALON-001-32-NEGRO', 'Pantalón 32 Negro', '{}'::jsonb, 0, 4, 1, true, '32', 'Negro', NULL),
    (v_producto_id, 'PANTALON-001-34-NEGRO', 'Pantalón 34 Negro', '{}'::jsonb, 0, 5, 1, true, '34', 'Negro', NULL),
    (v_producto_id, 'PANTALON-001-36-NEGRO', 'Pantalón 36 Negro', '{}'::jsonb, 0, 2, 1, true, '36', 'Negro', NULL),
    (v_producto_id, 'PANTALON-001-32-BEIGE', 'Pantalón 32 Beige', '{}'::jsonb, 0, 3, 1, true, '32', 'Beige', NULL),
    (v_producto_id, 'PANTALON-001-34-BEIGE', 'Pantalón 34 Beige', '{}'::jsonb, 0, 4, 1, true, '34', 'Beige', NULL),
    (v_producto_id, 'PANTALON-001-36-BEIGE', 'Pantalón 36 Beige', '{}'::jsonb, 0, 1, 1, true, '36', 'Beige', NULL);

    -- Leche 1L
    INSERT INTO "Productos" ("SucursalId", "Codigo", "Nombre", "Descripcion", "PrecioLista", "PrecioCosto", "StockActual", "StockMinimo", "Unidad", "TieneVariantes", "Activo", "Atributos", "AlicuotaIva", "Creado")
    VALUES (2, 'LECHE-001', 'Leche Entera 1L', 'Leche entera larga vida 1 litro', 1200.00, 800.00, 25, 10, 'Unidad', false, true, '{"codigoBarras": "2902000000036"}'::jsonb, 10.50, NOW());

    -- Pan Lactal
    INSERT INTO "Productos" ("SucursalId", "Codigo", "Nombre", "Descripcion", "PrecioLista", "PrecioCosto", "StockActual", "StockMinimo", "Unidad", "TieneVariantes", "Activo", "Atributos", "AlicuotaIva", "Creado")
    VALUES (2, 'PAN-001', 'Pan Lactal 500g', 'Pan lactal blanco 500g', 900.00, 500.00, 15, 5, 'Unidad', false, true, '{"codigoBarras": "2902000000043"}'::jsonb, 10.50, NOW());

    -- Manzanas (balanza)
    INSERT INTO "Productos" ("SucursalId", "Codigo", "Nombre", "Descripcion", "PrecioLista", "PrecioCosto", "StockActual", "StockMinimo", "Unidad", "TieneVariantes", "Activo", "Atributos", "AlicuotaIva", "Creado")
    VALUES (2, 'MANZANA-001', 'Manzanas Rojas', 'Manzanas rojas por kg', 2500.00, 1500.00, 50.000, 10.000, 'Kilogramo', false, true, '{"pluBalanza": "1234", "esBalanza": true}'::jsonb, 10.50, NOW());
END $$;
SQLEOF
)

echo "Ejecutando SQL para sucursal 2..."
docker compose exec -T \
    -e PGPASSWORD="$DB_PASSWORD" \
    postgres \
    psql -U enlatado -d enlatado -v ON_ERROR_STOP=1 -c "$SQL_PRODUCTOS_SUC2"

echo -e "${GREEN}✓${NC} Productos sucursal 2 creados"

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