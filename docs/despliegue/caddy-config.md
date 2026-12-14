# Caddy Configuration — Reverse Proxy + TLS Automático

> **Por qué Caddy**: Termina TLS (Let's Encrypt gratis), config simple, headers de seguridad por defecto, rate limiting nativo, cero dependencias. Ahorra ALB (~$18/mes) en AWS Free Tier.

---

## 1. Caddyfile Completo (Producción)

```caddyfile
# /etc/caddy/Caddyfile  (o montado como volumen en docker-compose)

# =============================================================================
# Global options
# =============================================================================
{
    # Email para Let's Encrypt (renovaciones, avisos de expiración)
    admin off  # Desactivar admin endpoint por seguridad
    # Si querés admin local: admin localhost:2019

    # Logs estructurados JSON (para CloudWatch / Loki)
    log {
        output stdout
        format json
        level INFO
    }

    # Access logs en formato JSON
    # access_log {
    #     output stdout
    #     format json
    # }

    # Métricas Prometheus (opcional)
    # metrics /metrics
}

# =============================================================================
# API Backend (ASP.NET Core en puerto 8080)
# =============================================================================
api.enlatado.com.ar {
    # Reverse proxy al contenedor 'api' en docker-compose network
    reverse_proxy api:8080 {
        # Headers estándar para que la API sepa origen real
        header_up Host {host}
        header_up X-Real-IP {remote}
        header_up X-Forwarded-For {remote}
        header_up X-Forwarded-Proto {scheme}
        header_up X-Forwarded-Host {host}
        header_up X-Forwarded-Port {port}

        # Timeouts (importante para requests largos: AFIP, reportes)
        transport http {
            read_timeout  60s
            write_timeout 60s
            idle_timeout  120s
        }

        # Health check passthrough (Caddy no lo cachea)
        # La API responde en /health y /health/ready
    }

    # =========================================================================
    # Security Headers (OWASP recomendados)
    # =========================================================================
    header {
        # Prevenir clickjacking
        X-Frame-Options "DENY"

        # Prevenir MIME sniffing
        X-Content-Type-Options "nosniff"

        # Referrer policy estricta
        Referrer-Policy "strict-origin-when-cross-origin"

        # Permissions Policy (features browser)
        Permissions-Policy "geolocation=(), microphone=(), camera=(), payment=()"

        # HSTS: 1 año, subdominios, preload (cuidado: solo si HTTPS 100% garantizado)
        Strict-Transport-Security "max-age=31536000; includeSubDomains; preload"

        # CSP básica (ajustar según frontend: Stitch, 3D, video)
        # Content-Security-Policy "default-src 'self'; script-src 'self' 'unsafe-inline'; style-src 'self' 'unsafe-inline'; img-src 'self' data: https:; font-src 'self' data:; connect-src 'self' https://api.mercadopago.com; frame-src 'self'; media-src 'self' https:; object-src 'none'; base-uri 'self'; form-action 'self';"

        # Remover header Server (information disclosure)
        -Server
    }

    # =========================================================================
    # Rate Limiting (protección básica DoS)
    # =========================================================================
    # 100 requests por 10 segundos por IP (burst 200)
    @ratelimit {
        rate 100/10s
        # O por header si usás API keys: rate 1000/1m {header.X-API-Key}
    }
    respond @ratelimit 429 "Too Many Requests" {
        header Retry-After "10"
        header Content-Type "text/plain"
    }

    # =========================================================================
    # Compresión (brotli > gzip)
    # =========================================================================
    encode zstd gzip

    # =========================================================================
    # Logging específico para API
    # =========================================================================
    log {
        output stdout
        format json
        level INFO
        # Excluir health checks del log de acceso (ruido)
        # filter { not path /health* }
    }
}

# =============================================================================
# Frontend (Vercel maneja esto, pero si hosteás local/on-prem)
# =============================================================================
# enlatado.com.ar {
#     root * /usr/share/nginx/html
#     try_files {path} /index.html
#     file_server
#
#     # Cache agresivo para assets estáticos (hash en nombre)
#     @static {
#         path *.js *.css *.png *.jpg *.jpeg *.gif *.ico *.svg *.woff *.woff2 *.webp *.avif
#     }
#     header @static Cache-Control "public, max-age=31536000, immutable"
#
#     encode zstd gzip
#
#     header {
#         X-Frame-Options "DENY"
#         X-Content-Type-Options "nosniff"
#         Referrer-Policy "strict-origin-when-cross-origin"
#         Strict-Transport-Security "max-age=31536000; includeSubDomains; preload"
#     }
# }

# =============================================================================
# Webhooks MercadoPago (endpoint público, sin auth)
# =============================================================================
# webhook.mercadopago.enlatado.com.ar {
#     reverse_proxy api:8080 {
#         header_up Host {host}
#         header_up X-Real-IP {remote}
#     }
#     # Rate limit más permisivo para webhooks (MP reintenta)
#     @mpwebhook {
#         path /webhooks/mercadopago/*
#         rate 50/1m
#     }
#     respond @mpwebhook 429 "Rate limited"
# }

# =============================================================================
# Health check endpoint expuesto directamente (para ALB/Route53 health check)
# =============================================================================
# health.enlatado.com.ar {
#     reverse_proxy api:8080
#     # Sin rate limit, sin auth, respuesta rápida
# }
```

---

## 2. Docker Compose Integration

### 2.1 Servicio Caddy en `docker-compose.yml`

```yaml
services:
  caddy:
    image: caddy:2-alpine
    container_name: enlatado-caddy
    ports:
      - "80:80"
      - "443:443"
      - "443:443/udp"  # HTTP/3 QUIC
    volumes:
      - ./Caddyfile:/etc/caddy/Caddyfile:ro
      - caddy_data:/data           # Certificados Let's Encrypt (persistir!)
      - caddy_config:/config       # Configuración runtime
    depends_on:
      - api
    networks:
      - enlatado-network
    restart: unless-stopped
    deploy:
      resources:
        limits:
          memory: 128M
          cpus: '0.1'

volumes:
  caddy_data:
  caddy_config:
```

### 2.2 Network compartida

```yaml
networks:
  enlatado-network:
    driver: bridge
```

> **Importante**: Los contenedores `api` y `caddy` deben estar en la misma network para que `reverse_proxy api:8080` resuelva.

---

## 3. Configuración Desarrollo Local (HTTPS con mkcert)

### 3.1 Generar certificados locales de confianza

```bash
# Instalar mkcert (una vez)
# Windows: choco install mkcert / scoop install mkcert
# Linux:   sudo apt install libnss3-tools && go install filippo.io/mkcert@latest
# Mac:     brew install mkcert nss

# Crear CA local y certs para *.localhost
mkcert -install
mkcert -cert-file ./secrets/localhost.pem -key-file ./secrets/localhost-key.pem "*.localhost" localhost 127.0.0.1 ::1
```

### 3.2 Caddyfile.dev (desarrollo local)

```caddyfile
# Caddyfile.dev
{
    admin off
    local_certs
}

api.localhost {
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
    }

    encode zstd gzip

    tls ./secrets/localhost.pem ./secrets/localhost-key.pem
}

# Frontend Vite dev server (proxy para HMR)
app.localhost {
    reverse_proxy frontend:5173 {
        header_up Host {host}
        header_up Upgrade {http.request.header.Upgrade}
        header_up Connection "upgrade"
    }
    tls ./secrets/localhost.pem ./secrets/localhost-key.pem
}
```

### 3.3 docker-compose.override.yml (dev)

```yaml
# docker-compose.override.yml (gitignored)
services:
  caddy:
    image: caddy:2-alpine
    ports:
      - "80:80"
      - "443:443"
      - "443:443/udp"
    volumes:
      - ./Caddyfile.dev:/etc/caddy/Caddyfile:ro
      - ./secrets:/secrets:ro
      - caddy_data:/data
      - caddy_config:/config
    depends_on:
      - api
      - frontend
    networks:
      - enlatado-network

  frontend:
    build:
      context: .
      dockerfile: src/Frontend/Dockerfile.dev
    volumes:
      - ./src/Frontend:/app
      - /app/node_modules
    environment:
      VITE_API_URL: https://api.localhost
    networks:
      - enlatado-network
```

---

## 4. Rate Limiting Avanzado

### 4.1 Por IP + Usuario (cuando hay auth)

```caddyfile
# Rate limit distinto para autenticados vs anónimos
@authenticated {
    header Authorization *
}
@anonymous {
    not header Authorization
}

# Autenticados: 1000 req/min
rate_limit @authenticated {
    zone authenticated 1000/1m
    key {header.Authorization}
}

# Anónimos: 100 req/min por IP
rate_limit @anonymous {
    zone anonymous 100/1m
    key {remote_ip}
}
```

### 4.2 Endpoints críticos (AFIP, Login, Pagos)

```caddyfile
# Login: 5 req/min por IP (anti-brute force)
@login {
    path /auth/login
    method POST
}
rate_limit @login {
    zone login 5/1m
    key {remote_ip}
}

# AFIP: 10 req/min por IP (costo por request)
@afip {
    path /ventas/*/facturar
    method POST
}
rate_limit @afip {
    zone afip 10/1m
    key {remote_ip}
}

# Webhooks MP: 50 req/min (MP reintenta con backoff)
@mpwebhook {
    path /webhooks/mercadopago/*
}
rate_limit @mpwebhook {
    zone mpwebhook 50/1m
    key {remote_ip}
}
```

---

## 5. Logging Estructurado (JSON para CloudWatch/Loki)

```caddyfile
{
    log {
        output stdout
        format json {
            time_format "RFC3339"
            time_local false
        }
        level INFO
        # Campos adicionales útiles
        # {"request_id": "{header.X-Request-ID}", "user_id": "{header.X-User-ID}"}
    }

    # Access log separado (más detalle)
    # access_log {
    #     output stdout
    #     format json
    # }
}
```

**Ejemplo log JSON:**

```json
{
  "level": "info",
  "ts": "2024-01-15T10:30:45.123Z",
  "logger": "http.log.access",
  "msg": "handled request",
  "request": {
    "method": "GET",
    "uri": "/api/productos?page=1",
    "proto": "HTTP/2.0",
    "remote_ip": "203.0.113.45",
    "host": "api.enlatado.com.ar",
    "headers": {
      "user-agent": ["Mozilla/5.0..."],
      "authorization": ["Bearer ***"]
    },
    "tls": {
      "version": "TLS 1.3",
      "cipher_suite": "TLS_AES_256_GCM_SHA384"
    }
  },
  "status": 200,
  "size": 1245,
  "duration": 0.045,
  "resp_headers": {
    "content-type": ["application/json"],
    "cache-control": ["no-cache"]
  }
}
```

---

## 6. Métricas Prometheus (Opcional)

```caddyfile
{
    # Exponer métricas en /metrics (scrape por Prometheus)
    metrics /metrics
}
```

**Métricas clave exportadas:**

| Métrica | Tipo | Descripción |
|---------|------|-------------|
| `caddy_http_requests_total` | Counter | Requests totales por host, método, status |
| `caddy_http_request_duration_seconds` | Histogram | Latencia de requests |
| `caddy_http_response_size_bytes` | Histogram | Tamaño respuesta |
| `caddy_tls_handshakes_total` | Counter | Handshakes TLS |
| `caddy_certificates_loaded_total` | Gauge | Certificados cargados |

---

## 7. Troubleshooting Común

| Problema | Causa | Solución |
|----------|-------|----------|
| `502 Bad Gateway` | API no arrancó / healthcheck falla | `docker compose logs api` → ver error startup |
| Certificado no renueva | Rate limit Let's Encrypt (50/semana) | Esperar, o usar DNS challenge (`tls { dns cloudflare ... }`) |
| `429 Too Many Requests` | Rate limit muy agresivo | Ajustar `rate` en Caddyfile o excluir IPs internas |
| HSTS preload error | Sitio no carga por HTTPS | Verificar que puerto 80 redirija a 443 (Caddy lo hace auto) |
| WebSockets no funcionan (HMR Vite) | Falta upgrade headers | Ver `header_up Upgrade`, `header_up Connection` en Caddyfile.dev |
| Logs no aparecen en CloudWatch | CloudWatch Agent no configurado | Ver `ec2-userdata.sh` en `aws-setup.md` |

---

## 8. Referencias

- [Caddy Documentation](https://caddyserver.com/docs/)
- [Caddy Rate Limiting](https://caddyserver.com/docs/caddyfile/directives/rate_limit)
- [Caddy JSON Logging](https://caddyserver.com/docs/json-logging)
- [Let's Encrypt Rate Limits](https://letsencrypt.org/docs/rate-limits/)
- [OWASP Secure Headers](https://cheatsheetseries.owasp.org/cheatsheets/HTTP_Headers_Cheat_Sheet.html)