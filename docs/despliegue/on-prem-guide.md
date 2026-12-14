# Guía Despliegue On-Prem (Licencia Perpetua)

> **Para**: Clientes que compran licencia perpetua y hostean en su propia infraestructura.
> **Requisitos mínimos**: 1 servidor Linux (VM o bare metal) con Docker + Docker Compose.
> **Arquitectura**: Single-node (todo en un host). Para HA: 2+ nodos + load balancer externo.

---

## 1. Requisitos de Hardware

| Componente | Mínimo (≤10 usuarios concurrentes) | Recomendado (≤50 usuarios) |
|------------|-----------------------------------|----------------------------|
| **CPU** | 2 vCPUs (x86_64) | 4 vCPUs |
| **RAM** | 4 GB | 8-16 GB |
| **Disco** | 50 GB SSD (BD + logs + PDFs) | 100+ GB SSD/NVMe |
| **Red** | 100 Mbps | 1 Gbps |
| **OS** | Ubuntu 22.04 LTS / Debian 12 / Rocky Linux 9 | Igual |

> ⚠️ **ARM64 (Raspberry Pi, Apple Silicon)**: Las imágenes Docker son multi-arch (linux/amd64, linux/arm64). Funciona pero performance 3D/video en frontend puede ser limitado.

---

## 2. Preparación del Servidor

### 2.1 Usuario y permisos

```bash
# Crear usuario dedicado (no root)
sudo adduser --disabled-password --gecos "" enlatado
sudo usermod -aG docker enlatado  # Tras instalar Docker

# Directorio de la app
sudo mkdir -p /opt/enlatado
sudo chown enlatado:enlatado /opt/enlatado
```

### 2.2 Instalar Docker + Docker Compose Plugin

```bash
# Ubuntu / Debian
sudo apt update && sudo apt install -y ca-certificates curl gnupg lsb-release
sudo install -m 0755 -d /etc/apt/keyrings
curl -fsSL https://download.docker.com/linux/ubuntu/gpg | sudo gpg --dearmor -o /etc/apt/keyrings/docker.gpg
echo "deb [arch=$(dpkg --print-architecture) signed-by=/etc/apt/keyrings/docker.gpg] https://download.docker.com/linux/ubuntu $(lsb_release -cs) stable" | sudo tee /etc/apt/sources.list.d/docker.list > /dev/null
sudo apt update && sudo apt install -y docker-ce docker-ce-cli containerd.io docker-compose-plugin

# Verificar
docker --version
docker compose version

# Habilitar servicio
sudo systemctl enable --now docker
```

### 2.3 Firewall (UFW - Ubuntu)

```bash
sudo ufw default deny incoming
sudo ufw default allow outgoing
sudo ufw allow 22/tcp comment 'SSH'
sudo ufw allow 80/tcp comment 'HTTP (Caddy)'
sudo ufw allow 443/tcp comment 'HTTPS (Caddy)'
# Puerto 5432 SOLO localhost (no abrir)
sudo ufw enable
sudo ufw status verbose
```

### 2.4 Swap (si RAM ≤ 4GB)

```bash
# 2GB swap file
sudo fallocate -l 2G /swapfile
sudo chmod 600 /swapfile
sudo mkswap /swapfile
sudo swapon /swapfile
echo '/swapfile none swap sw 0 0' | sudo tee -a /etc/fstab
```

### 2.5 Timezone y NTP

```bash
sudo timedatectl set-timezone America/Argentina/Cordoba
sudo apt install -y chrony
sudo systemctl enable --now chrony
```

---

## 3. Despliegue de la Aplicación

### 3.1 Obtener archivos de entrega

El cliente recibe:
- `docker-compose.yml` (versión on-prem, sin secrets AWS)
- `.env.example` → renombrar a `.env` y completar
- `Caddyfile` (configurado para su dominio)
- `init-sql/` (scripts SQL opcionales: RLS, seed data)
- `README-DEPLOY.md` (este archivo resumido)

### 3.2 Clonar / copiar al servidor

```bash
# Como usuario enlatado
cd /opt/enlatado

# Opción A: Git (si repo privado accesible)
git clone https://github.com/tu-org/enlatado.git .

# Opción B: Tarball entregado por proveedor
tar -xzf enlatado-onprem-v1.0.0.tar.gz
```

### 3.3 Configurar variables de entorno (`.env`)

```bash
cp .env.example .env
# Editar .env con valores reales (ver sección 4)
nano .env
```

**Variables CRÍTICAS a completar:**

```bash
# .env (ejemplo completado)
ASPNETCORE_ENVIRONMENT=Production
APP_VERSION=1.0.0

# Database (PostgreSQL local en Docker)
DB_HOST=postgres
DB_PORT=5432
DB_NAME=enlatado
DB_USER=enlatado
# DB_PASSWORD y DB_APP_PASSWORD se generan via secrets (ver 3.4 y 3.5)

# JWT (generar claves RSA - ver sección 5)
JWT_ISSUER=enlatado-api
JWT_AUDIENCE=enlatado-clients
JWT_ACCESS_TOKEN_MINUTES=15
JWT_REFRESH_TOKEN_DAYS=30

# CORS (dominio real del frontend)
CORS_ALLOWED_ORIGINS=https://tudominio.com,https://app.tudominio.com

# ARCA (solo si usa facturación)
ARCA_AMBIENTE=Produccion
ARCA_CUIT_EMISOR=20123456789
ARCA_PUNTO_VENTA_DEFAULT=1
# ARCA_CERTIFICADO_PATH y PASSWORD se configuran via Docker secrets (ver 3.5)

# MercadoPago (opcional)
MP_SANDBOX=false
# MP_ACCESS_TOKEN, MP_PUBLIC_KEY, MP_WEBHOOK_SECRET en secrets
```

### 3.4 Generar secrets de desarrollo (opcional: script automático)

Para desarrollo local, usar el script incluido que genera todos los secrets de una vez (no sobrescribe si ya existen):

```bash
# Desde la raíz del proyecto
chmod +x scripts/dev-secrets.sh
./scripts/dev-secrets.sh
```

Esto crea en `./secrets/`:
- `db_password.txt` — password superusuario postgres (enlatado)
- `db_app_password.txt` — password rol ecommerce_app (NO superusuario, respeta RLS)
- `jwt_private_key.pem` / `jwt_public_key.pem` — par RSA 2048 para JWT
- `arca_cert.pfx` / `arca_cert_password.txt` — dummies para desarrollo (reemplazar en prod)

> **Producción**: En servidor on-prem, generar manualmente con `openssl rand -base64 32` para passwords y `openssl genrsa 4096` para claves JWT (ver sección 5 para RSA 4096 en prod).

### 3.5 Docker Secrets (para valores sensibles)

```bash
# Crear directorio secrets si no existe (el script dev-secrets.sh ya lo hace)
mkdir -p /opt/enlatado/secrets
chmod 700 /opt/enlatado/secrets

# Password BD superusuario (enlatado) — GENERAR SEGURO:
openssl rand -base64 32 | tr -d '\n' > /opt/enlatado/secrets/db_password.txt
chmod 600 /opt/enlatado/secrets/db_password.txt

# Password BD rol aplicación (ecommerce_app) — GENERAR SEGURO (DISTINTO al anterior):
openssl rand -base64 32 | tr -d '\n' > /opt/enlatado/secrets/db_app_password.txt
chmod 600 /opt/enlatado/secrets/db_app_password.txt

# JWT: claves RSA 4096 (producción)
openssl genrsa -out /opt/enlatado/secrets/jwt_private_key.pem 4096
openssl rsa -in /opt/enlatado/secrets/jwt_private_key.pem -pubout -out /opt/enlatado/secrets/jwt_public_key.pem
chmod 600 /opt/enlatado/secrets/jwt_private_key.pem
chmod 644 /opt/enlatado/secrets/jwt_public_key.pem

# ARCA Certificado (si aplica)
# cp /ruta/al/certificado.pfx /opt/enlatado/secrets/arca_cert.pfx
# echo "password_cert" > /opt/enlatado/secrets/arca_cert_password.txt
# chmod 600 /opt/enlatado/secrets/arca_*

# MercadoPago (si aplica)
# echo "APP_USR-xxxxx" > /opt/enlatado/secrets/mp_access_token.txt
# echo "whsec_xxxxx" > /opt/enlatado/secrets/mp_webhook_secret.txt
# chmod 600 /opt/enlatado/secrets/mp_*

chown -R enlatado:enlatado /opt/enlatado/secrets
```

### 3.6 Caddyfile para dominio del cliente

```caddyfile
# /opt/enlatado/Caddyfile
{
    admin off
    email admin@tudominio.com  # Para avisos Let's Encrypt
}

api.tudominio.com {
    reverse_proxy api:8080 {
        header_up Host {host}
        header_up X-Real-IP {remote}
        header_up X-Forwarded-For {remote}
        header_up X-Forwarded-Proto {scheme}
    }

    header {
        X-Frame-Options "DENY"
        X-Content-Type-Options "nosniff"
        Referrer-Policy "strict-origin-when-cross-origin"
        Permissions-Policy "geolocation=(), microphone=()"
        Strict-Transport-Security "max-age=31536000; includeSubDomains; preload"
    }

    encode zstd gzip

    # Rate limiting básico
    @ratelimit { rate 200/10s }
    respond @ratelimit 429 "Too Many Requests"
}

# Si hostean frontend en mismo servidor (opcional, usualmente en Vercel)
# app.tudominio.com {
#     root * /usr/share/nginx/html
#     try_files {path} /index.html
#     file_server
#     encode zstd gzip
#     header { Cache-Control "public, max-age=31536000, immutable" }
# }
```

### 3.7 docker-compose.yml On-Prem (adaptado)

```yaml
# /opt/enlatado/docker-compose.yml
version: '3.8'

services:
  postgres:
    image: postgres:16-alpine
    container_name: enlatado-postgres
    environment:
      POSTGRES_DB: enlatado
      POSTGRES_USER: enlatado
      POSTGRES_PASSWORD_FILE: /run/secrets/db_password
      POSTGRES_INITDB_ARGS: "--auth-host=scram-sha-256"
    volumes:
      - pgdata:/var/lib/postgresql/data
      - ./init-sql:/docker-entrypoint-initdb.d:ro
    secrets:
      - db_password
    # SOLO localhost (seguridad)
    ports:
      - "127.0.0.1:5432:5432"
    healthcheck:
      test: ["CMD-SHELL", "pg_isready -U enlatado -d enlatado"]
      interval: 10s
      timeout: 5s
      retries: 5
      start_period: 10s
    restart: unless-stopped
    deploy:
      resources:
        limits:
          memory: 1G

  # Migrator: one-shot que aplica migraciones con rol dueño 'enlatado'
  migrator:
    image: postgres:16-alpine
    container_name: enlatado-migrator
    environment:
      PGPASSWORD_FILE: /run/secrets/db_password
      POSTGRES_HOST: postgres
      POSTGRES_DB: enlatado
      POSTGRES_USER: enlatado
    volumes:
      - ./docs/build/migracion.sql:/migracion.sql:ro
    secrets:
      - db_password
    entrypoint: >
      /bin/sh -c "
        echo 'Esperando a que PostgreSQL esté listo...' &&
        until pg_isready -h postgres -U enlatado -d enlatado; do sleep 2; done &&
        echo 'Aplicando migración idempotente...' &&
        psql -h postgres -U enlatado -d enlatado -v ON_ERROR_STOP=1 -f /migracion.sql &&
        echo 'Migración completada exitosamente'
      "
    depends_on:
      postgres:
        condition: service_healthy
    restart: "no"
    deploy:
      resources:
        limits:
          memory: 256M

  api:
    image: ghcr.io/tu-org/enlatado/api:latest  # O imagen local si no hay registry
    container_name: enlatado-api
    environment:
      ASPNETCORE_ENVIRONMENT: Production
      # Connection string usa rol ecommerce_app (NO superusuario) — RLS se aplica
      # El entrypoint del container lee /run/secrets/db_app_password y arma la variable
      ConnectionStrings__Ecommerce: "Host=postgres;Database=enlatado;Username=ecommerce_app;Password=__FROM_SECRET__"
      Jwt__PrivateKeyPemFile: /run/secrets/jwt_private_key
      Jwt__PublicKeyPemFile: /run/secrets/jwt_public_key
      Jwt__Issuer: ${JWT_ISSUER}
      Jwt__Audience: ${JWT_AUDIENCE}
      Jwt__AccessTokenMinutes: ${JWT_ACCESS_TOKEN_MINUTES}
      Jwt__RefreshTokenDays: ${JWT_REFRESH_TOKEN_DAYS}
      Arca__Certificado__Path: /run/secrets/arca_cert
      Arca__Certificado__PasswordFile: /run/secrets/arca_cert_password
      Arca__Ambiente: ${ARCA_AMBIENTE}
      Arca__CuitEmisor: ${ARCA_CUIT_EMISOR}
      Arca__PuntoVentaDefault: ${ARCA_PUNTO_VENTA_DEFAULT}
      Cors__AllowedOrigins: ${CORS_ALLOWED_ORIGINS}
      Logging__LogLevel__Default: Information
      Logging__LogLevel__Microsoft: Warning
    secrets:
      - db_password
      - db_app_password
      - jwt_private_key
      - jwt_public_key
      - arca_cert
      - arca_cert_password
    # NO exponer puerto 8080 al host (Caddy lo hace)
    # ports: ["127.0.0.1:8080:8080"]
    depends_on:
      migrator:
        condition: service_completed_successfully
    healthcheck:
      test: ["CMD", "wget", "--no-verbose", "--tries=1", "--spider", "http://localhost:8080/health"]
      interval: 30s
      timeout: 5s
      retries: 3
      start_period: 20s
    restart: unless-stopped
    deploy:
      resources:
        limits:
          memory: 1.5G
          cpus: '1.0'

  caddy:
    image: caddy:2-alpine
    container_name: enlatado-caddy
    ports:
      - "80:80"
      - "443:443"
      - "443:443/udp"
    volumes:
      - ./Caddyfile:/etc/caddy/Caddyfile:ro
      - caddy_data:/data
      - caddy_config:/config
    depends_on:
      - api
    restart: unless-stopped
    deploy:
      resources:
        limits:
          memory: 128M

secrets:
  db_password:
    file: ./secrets/db_password.txt
  db_app_password:
    file: ./secrets/db_app_password.txt
  jwt_private_key:
    file: ./secrets/jwt_private_key.pem
  jwt_public_key:
    file: ./secrets/jwt_public_key.pem
  arca_cert:
    file: ./secrets/arca_cert.pfx
  arca_cert_password:
    file: ./secrets/arca_cert_password.txt

volumes:
  pgdata:
    driver: local
  caddy_data:
  caddy_config:
```

### 3.8 Levantar la aplicación

```bash
cd /opt/enlatado

# Primera vez: generar secrets (si no se hizo en 3.4), build y up
# ./scripts/dev-secrets.sh   # Solo desarrollo local; en prod usar secrets manuales (3.5)
docker compose up -d --build

# Verificar estado
docker compose ps
docker compose logs -f api

# Health checks
curl -f http://localhost:8080/health
curl -f https://api.tudominio.com/health

# Verificaciones de seguridad (RLS y rol no-superusuario)
# 1. El rol ecommerce_app NO debe ser superusuario ni bypass RLS
docker compose exec postgres psql -U enlatado -d enlatado -c "select rolsuper, rolbypassrls from pg_roles where rolname='ecommerce_app'"
# Debe devolver: f | f

# 2. La API debe estar conectada como ecommerce_app
docker compose exec postgres psql -U enlatado -d enlatado -c "select usename from pg_stat_activity where datname='enlatado'"
# Debe mostrar: ecommerce_app (entre otros)
```

---

## 4. Configuración Post-Instalación

### 4.1 Primer usuario administrador (Seguro)

El primer usuario administrador se crea de forma segura usando un comando CLI que lee la contraseña desde un **Docker secret** (archivo), nunca desde variables de entorno ni argumentos de línea de comandos (que quedarían en el historial).

**Pasos:**

```bash
# 1. Generar secrets si no existen (incluye admin_password.txt)
chmod +x scripts/dev-secrets.sh
./scripts/dev-secrets.sh

# 2. Configurar email del admin (opcional, default: admin@demo.local)
export ADMIN_EMAIL="admin@tudominio.com"
export ADMIN_SUCURSAL_ID="1"  # ID de la sucursal principal
export ADMIN_NOMBRE_COMPLETO="Administrador Principal"

# 3. Ejecutar comando crear-admin dentro del contenedor api
#    Lee la contraseña desde /run/secrets/admin_password (generado en paso 1)
docker compose exec \
    -e ADMIN_EMAIL="$ADMIN_EMAIL" \
    -e ADMIN_SUCURSAL_ID="$ADMIN_SUCURSAL_ID" \
    -e ADMIN_NOMBRE_COMPLETO="$ADMIN_NOMBRE_COMPLETO" \
    -e ADMIN_PASSWORD_FILE="/run/secrets/admin_password" \
    api \
    dotnet Api.dll crear-admin
```

**Resultado esperado:**
```
Usuario administrador creado exitosamente:
  Email: admin@tudominio.com
  ID: 1
  Sucursal: Sucursal Centro (Demo) (ID: 1)
  Rol: Admin
  Requiere 2FA: Sí (se configurará en el primer login)
  Contraseña: almacenada en /opt/enlatado/secrets/admin_password.txt (no se muestra por seguridad)
```

**Primer login y activación 2FA:**

```bash
# 4. Login inicial (devuelve totpSetup para configurar app autenticadora)
ADMIN_PASS=$(cat /opt/enlatado/secrets/admin_password.txt)
curl -X POST https://api.tudominio.com/api/v1/auth/login \
  -H "Content-Type: application/json" \
  -d "{\"email\":\"$ADMIN_EMAIL\",\"password\":\"$ADMIN_PASS\"}"

# Respuesta esperada (requires2FA: true):
# {
#   "accessToken": "",
#   "refreshToken": "",
#   "expiresIn": 0,
#   "requires2FA": true,
#   "totpSetup": {
#     "secret": "JBSWY3DPEHPK3PXP",
#     "qrCodeUrl": "otpauth://totp/...",
#     "manualEntryKey": "JBSWY3DPEHPK3PXP"
#   }
# }

# 5. Configurar 2FA en app autenticadora (Google Authenticator, Authy, etc.)
#    Escanear QR o ingresar manualEntryKey

# 6. Verificar código 2FA
curl -X POST https://api.tudominio.com/api/v1/auth/2fa/verify \
  -H "Content-Type: application/json" \
  -H "Authorization: Bearer <accessToken_del_paso_4>" \
  -d '{"code":"123456"}'

# 7. Login normal con 2FA
curl -X POST https://api.tudominio.com/api/v1/auth/login \
  -H "Content-Type: application/json" \
  -d "{\"email\":\"$ADMIN_EMAIL\",\"password\":\"$ADMIN_PASS\",\"totpCode\":\"123456\"}"
```

> **Seguridad**: La contraseña NUNCA se pasa por línea de comandos ni variables de entorno. Se lee desde un archivo secret montado en `/run/secrets/admin_password`. El hash usa Argon2id (igual que el login). El comando es idempotente: si el usuario ya existe, avisa y sale con código 0.

### 4.2 Configurar ARCA (si aplica)

1. Colocar certificado `.pfx` en `/opt/enlatado/secrets/arca_cert.pfx`
2. Password en `/opt/enlatado/secrets/arca_cert_password.txt`
3. Reiniciar API: `docker compose restart api`
4. Probar en `/auth/arca/test-connection` (endpoint interno)

### 4.3 Configurar MercadoPago (si aplica)

```bash
# Secrets
echo "APP_USR-xxxxx" > /opt/enlatado/secrets/mp_access_token.txt
echo "whsec_xxxxx" > /opt/enlatado/secrets/mp_webhook_secret.txt
chmod 600 /opt/enlatado/secrets/mp_*

# Agregar al docker-compose.yml (secrets + env vars en api)
# Reiniciar: docker compose up -d api
```

---

## 5. Mantenimiento Operativo

### 5.1 Actualización de versión (nueva release)

```bash
cd /opt/enlatado

# 1. Backup antes de actualizar
./backup.sh  # Ver script en backup-restore.md

# 2. Pull nueva imagen
docker compose pull

# 3. Rolling update (zero-downtime si hay replicas; acá single node)
docker compose up -d --no-deps api

# 4. Verificar
docker compose logs -f api
curl -f https://api.tudominio.com/health/ready
```

### 5.2 Backup Diario (Cron)

```bash
# /opt/enlatado/backup.sh (ver backup-restore.md)
# crontab -e
0 2 * * * /opt/enlatado/backup.sh >> /var/log/enlatado-backup.log 2>&1
```

### 5.3 Log Rotation

```bash
# /etc/logrotate.d/enlatado
/var/log/enlatado-*.log {
    daily
    rotate 30
    compress
    delaycompress
    missingok
    notifempty
    create 640 enlatado enlatado
}

/opt/enlatado/logs/*.log {
    daily
    rotate 14
    compress
    delaycompress
    missingok
    notifempty
}
```

### 5.4 Monitoreo Básico

```bash
# Script de health check para cron cada 5 min
# /opt/enlatado/health-check.sh
#!/bin/bash
if ! curl -sf https://api.tudominio.com/health/ready > /dev/null; then
    echo "$(date) ALERT: API down" | mail -s "Enlatado API DOWN" admin@tudominio.com
    # O webhook a Slack/Telegram
fi

# crontab
*/5 * * * * /opt/enlatado/health-check.sh
```

### 5.5 Métricas con Prometheus + Grafana (Opcional, recomendado)

```yaml
# docker-compose.monitoring.yml
services:
  prometheus:
    image: prom/prometheus:latest
    volumes:
      - ./prometheus.yml:/etc/prometheus/prometheus.yml:ro
      - prometheus_data:/prometheus
    ports: ["127.0.0.1:9090:9090"]

  grafana:
    image: grafana/grafana:latest
    volumes:
      - grafana_data:/var/lib/grafana
    ports: ["127.0.0.1:3000:3000"]
    environment:
      - GF_SECURITY_ADMIN_PASSWORD=admin123

volumes:
  prometheus_data:
  grafana_data:
```

---

## 6. Troubleshooting Común

| Síntoma | Causa probable | Solución |
|---------|----------------|----------|
| `502 Bad Gateway` en Caddy | API no healthy | `docker compose logs api` → revisar errores startup / migraciones |
| `Connection refused` a postgres | Postgres no arrancó | `docker compose logs postgres` → verificar password, disco lleno |
| TLS no funciona (Caddy) | Puerto 80/443 bloqueado / DNS mal | Verificar firewall, DNS `A` apunta a IP pública, puertos abiertos en router |
| `JWT validation failed` | Claves RSA no coinciden | Verificar que `jwt_private_key.pem` y `jwt_public_key.pem` sean par; reiniciar API |
| Migraciones no corren | BD ya existe con schema distinto | `docker compose exec api dotnet ef database update` manual |
| ARCA error "Certificado inválido" | PFX corrupto / password mal | Verificar `openssl pkcs12 -in /opt/enlatado/secrets/arca_cert.pfx -nodes` |
| Disco lleno | Logs / PDFs / BD sin limpieza | `docker system prune -f`, configurar logrotate, revisar retention PDFs |

---

## 7. Seguridad Hardening Checklist (Entrega)

- [ ] Usuario `enlatado` sin password (solo SSH key)
- [ ] SSH: `PermitRootLogin no`, `PasswordAuthentication no`, `Port 2222` (no estándar)
- [ ] UFW: Solo 22, 80, 443 abiertos; 5432 solo localhost
- [ ] Docker: `no-new-privileges:true` en compose (agregar a cada servicio)
- [ ] Secrets: permisos 600, owner `enlatado`, fuera del repo
- [ ] Caddy: Rate limiting habilitado, security headers presentes
- [ ] PostgreSQL: `scram-sha-256`, SSL forzado (`rds.force_ssl=1` en postgresql.conf)
- [ ] Backups: Cifrados en reposo (GPG / age) si se guardan en disco externo
- [ ] Actualizaciones: `unattended-upgrades` configurado (security only)
- [ ] Auditoría: `pg_audit` habilitado en PostgreSQL (ver `init-sql/`)

---

## 8. Soporte y Escalamiento

| Nivel | Qué cubre | Contacto | SLA |
|-------|-----------|----------|-----|
| **L1** | Configuración, logs, reinicios, backup/restore | Cliente (admin interno) | Inmediato |
| **L2** | Bugs app, migraciones fallidas, performance, ARCA/MP | Proveedor (tú) | 24h hábiles |
| **L3** | Infra crítica (disco lleno, red, HW), security incident | Proveedor + Cliente | 4h crítico |

**Canales**: Email `soporte@tudominio.com` | WhatsApp Business | GitHub Issues (repo privado)

---

## 9. Referencias

- [Docker Compose Spec](https://docs.docker.com/compose/compose-file/)
- [Caddy Documentation](https://caddyserver.com/docs/)
- [PostgreSQL 16 Admin](https://www.postgresql.org/docs/16/admin.html)
- [ASP.NET Core en Docker](https://learn.microsoft.com/aspnet/core/host-and-deploy/docker/)
- [Let's Encrypt Rate Limits](https://letsencrypt.org/docs/rate-limits/)