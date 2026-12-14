#!/bin/bash
# init-sql/01-roles.sh
# Se ejecuta automáticamente por docker-entrypoint-initdb.d de PostgreSQL
# Crea el rol ecommerce_app (NO superusuario, NO bypass RLS, NO dueño de tablas)
# y configura default privileges para que el rol tenga acceso a objetos futuros creados por 'enlatado'

set -euo pipefail

# Leer password del secret de Docker (archivo montado en /run/secrets/db_app_password)
if [[ ! -f /run/secrets/db_app_password ]]; then
    echo "ERROR: No se encontró el secret /run/secrets/db_app_password" >&2
    exit 1
fi
APP_PASSWORD=$(cat /run/secrets/db_app_password)

# Crear rol ecommerce_app si no existe
# NOSUPERUSER: no puede hacer admin de DB
# NOBYPASSRLS: respeta Row Level Security (crítico para aislamiento multi-tenant)
# NOCREATEDB: no puede crear bases de datos
# NOCREATEROLE: no puede crear otros roles
# LOGIN: puede conectarse
# PASSWORD: desde secret (nunca en texto plano en el script)
psql -v ON_ERROR_STOP=1 --username "$POSTGRES_USER" --dbname "$POSTGRES_DB" <<-EOSQL
    DO \$\$
    BEGIN
        IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'ecommerce_app') THEN
            CREATE ROLE ecommerce_app WITH
                NOSUPERUSER
                NOBYPASSRLS
                NOCREATEDB
                NOCREATEROLE
                LOGIN
                PASSWORD '$APP_PASSWORD';
            RAISE NOTICE 'Rol ecommerce_app creado';
        ELSE
            -- Actualizar password por si cambió
            ALTER ROLE ecommerce_app WITH PASSWORD '$APP_PASSWORD';
            RAISE NOTICE 'Rol ecommerce_app ya existía, password actualizado';
        END IF;
    END
    \$\$;

    -- Otorgar permisos de uso en schema public
    GRANT USAGE ON SCHEMA public TO ecommerce_app;

    -- Default privileges para TABLAS futuras creadas por 'enlatado'
    -- Así el rol ecommerce_app puede SELECT/INSERT/UPDATE/DELETE sin ser owner
    ALTER DEFAULT PRIVILEGES FOR ROLE enlatado IN SCHEMA public
        GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO ecommerce_app;

    -- Default privileges para SEQUENCES futuras creadas por 'enlatado'
    -- Necesario para que INSERT en tablas con serial/identity funcione
    ALTER DEFAULT PRIVILEGES FOR ROLE enlatado IN SCHEMA public
        GRANT USAGE, SELECT ON SEQUENCES TO ecommerce_app;

    -- Otorgar permisos sobre tablas Y sequences EXISTENTES (por si el init corre después de migraciones)
    GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA public TO ecommerce_app;
    GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA public TO ecommerce_app;

    -- Verificación
    \du ecommerce_app
EOSQL

echo "init-sql/01-roles.sh completado: rol ecommerce_app listo con default privileges"
