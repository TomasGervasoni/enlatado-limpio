# Ecommerce Enlatado

Sistema de gestión comercial "enlatado" (producto, no consultoría) para locales físicos de Argentina: kioscos, almacenes, indumentaria con variantes talle/color, ferretería.

**Stack**: ASP.NET Core 11 Minimal APIs + EF Core + PostgreSQL 16 + Vanilla JS (Vite, PWA)  
**Arquitectura**: Multi-tenant por sucursal con Row-Level Security nativo en PostgreSQL

---

## Qué incluye

- **4 apps en 1**: API backend + 3 SPAs PWA (Tienda pública, Caja POS, Panel Dueño)
- **Stock sólido**: Reglas claras, `StockService` única vía, movimientos auditados, reservas online, conteo físico, cambio de talle
- **Pagos**: MercadoPago Checkout Pro + QR, webhook con validación HMAC-SHA256 e idempotencia
- **Facturación ARCA (ex AFIP)**: WSAA/WSFEv1, Factura A/B/C, NC A/B/C, punto de venta por sucursal
- **Web Push VAPID**: Avisos stock mínimo y pedidos sin stock sin servicio externo
- **Auth seguro**: Argon2id, JWT RS256 (15min), Refresh Token rotativo (30d), TOTP 2FA obligatorio Admin
- **Códigos de barras**: EAN-13 fábrica, internos (prefijo 29), balanza (PLU+peso), escaneo unificado
- **Despliegue**: Docker Compose (dev + on-prem), multi-stage Dockerfile non-root, Caddy TLS automático

---

## Cómo correr en desarrollo

```bash
# Prerrequisitos: Docker Desktop, .NET 11 SDK, Node.js 22+

# 1. Generar secrets (una vez)
./scripts/dev-secrets.sh

# 2. Levantar stack completo (PostgreSQL + Migrator + API)
docker compose up -d --build

# 3. Crear usuario administrador (lee password desde secret)
docker compose exec api dotnet Api.dll crear-admin

# 4. (Opcional) Seed datos demo: 2 sucursales, usuarios, productos con EAN-13 válidos
./scripts/seed-dev.sh

# 5. Acceder a las apps
#    API Health:     http://localhost:8080/health
#    Tienda (pwa):   http://localhost:8080/tienda/
#    Caja (POS):     http://localhost:8080/caja/
#    Dueño (admin):  http://localhost:8080/dueno/
```

## Tests

```bash
# Backend (xUnit + Testcontainers PostgreSQL real)
dotnet test Ecommerce.sln

# Frontend (Vitest + jsdom)
npm --prefix src/Web test
npm --prefix src/Web run build   # Genera en src/Api/wwwroot/
```

---

## Documentación técnica completa

📄 **[ENLATADO.md](ENLATADO.md)** — Documento exhaustivo para otro asistente de IA: modelo de datos, módulos, stack exacto, árbol de carpetas, reglas de stock, códigos de barras, web push, pagos, ARCA, seguridad, RLS, secretos, tests, despliegue on-prem, licencias, qué está hecho/qué falta, y criterio de empaquetado.

---

## Despliegue on-prem (licencia perpetua)

Ver guía completa: [`docs/despliegue/on-prem-guide.md`](docs/despliegue/on-prem-guide.md)

Incluye: hardware, firewall, Docker, secrets, Caddy, primer admin, ARCA/MP/VAPID, backup, monitoreo, hardening checklist.

---

## Licencia

Código propietario — Licencia perpetua por local / SaaS mensual.  
Dependencias: solo MIT / Apache-2.0 (ver `docs/build/LICENCIAS.md`).