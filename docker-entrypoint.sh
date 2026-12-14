#!/bin/sh
# docker-entrypoint.sh — Lee secrets y configura variables de entorno antes de iniciar la app
# Se ejecuta como usuario no-root (appuser) en el container final

set -eu

# Función para leer secret desde archivo (Docker secrets montan en /run/secrets/)
read_secret() {
    local secret_name="$1"
    local secret_path="/run/secrets/$secret_name"
    if [ -f "$secret_path" ]; then
        cat "$secret_path" | tr -d '\n'
    else
        echo ""  # vacío si no existe (para secrets opcionales como ARCA)
    fi
}

# Leer password del rol ecommerce_app desde secret
DB_APP_PASSWORD=$(read_secret "db_app_password")

# Si existe el secret, armar la connection string completa
# Program.cs usa GetConnectionString("Ecommerce")
if [ -n "$DB_APP_PASSWORD" ]; then
    export ConnectionStrings__Ecommerce="Host=postgres;Database=enlatado;Username=ecommerce_app;Password=${DB_APP_PASSWORD}"
    echo "Connection string configurada desde secret db_app_password"
else
    echo "ADVERTENCIA: Secret db_app_password no encontrado, usando connection string por defecto (fallará)"
fi

# Los demás secrets (JWT, ARCA) se leen directamente por la app via *PemFile / *PasswordFile
# No hace falta exportarlos como variables de entorno

# Ejecutar la aplicación
exec dotnet Api.dll "$@"
