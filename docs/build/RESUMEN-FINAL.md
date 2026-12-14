# Resumen Final — Ecommerce Enlatado (Fase 5c)

Fecha: 2026-12-12  
Commit: b5b6878 (build OK, 36/36 tests OK antes de integración)  
Estado final: **Build OK, 43 tests totales (37 pasan, 6 saltados por Docker no disponible)**

---

## ✅ Qué se logró (todas las fases completadas)

### Fase 1 — Scaffolding y Modelo Base (codex)
- Solución `Ecommerce.sln` con 4 proyectos: Domain (net8.0), Data (net8.0, EF Core + Npgsql), Api (net11.0, Minimal APIs), Tests (net11.0, xUnit)
- Entidades completas: Usuario, Rol, Sucursal, Empresa, Producto/Variante, Stock/Movimientos, Venta/Detalle/Pago, Cliente/CtaCte/Fidelidad, Caja/Arqueo/Movimientos, Compra/Proveedor/Recepción, FacturaAfip, RefreshToken, TotpSecret
- `AppDbContext` con DbSets, precisión decimal, índices, checks, filtros globales multi-tenant, auditoría
- Migración EF `20261212121155_AddCoreEntities` + RLS PostgreSQL (política por `current_setting('app.current_sucursal')`)
- Api: descubrimiento `IEndpointModule` por reflexión, `ITenantContext`, health check, configuración sin secretos

### Fase 2a — Auth (codex)
- `AuthModule`: Login (rate limit 5/min), Refresh (rotación + revocación familia), Logout, TOTP setup/verify (obligatorio Admin/SuperAdmin), Me, ChangePassword
- JWT RS256 15 min (claims: sub, role, sucursal_id, empresa_id, perm[]), Refresh opaco 30 días (hash SHA-256)
- Hash contraseñas **Argon2id** (`Konscious.Security.Cryptography.Argon2`)
- Claves RSA desde config/env/user-secrets; efímeras solo en Development con warning
- Policies granulares + `ITenantContext` desde claim JWT

### Fase 2b — Infraestructura (nemotron)
- **Dockerfile** multi-stage (SDK 11 alpine → ASP.NET 11 alpine non-root UID 1000, healthcheck, ReadyToRun, Trim partial)
- **docker-compose.yml**: PostgreSQL 16 (healthcheck, secrets, límites) + API (depends_on healthy, secrets JWT/AFIP/DB, límites)
- **.dockerignore** exhaustivo
- **.env.example** plantilla completa (APP, DB, JWT, AFIP, MP, CORS, RateLimit, Logging, Frontend)
- **GitHub Actions CI/CD** (7 jobs: build-test, security-scan, code-quality, docker-build, deploy-staging, deploy-production, notify)
- **Docs despliegue**: AWS Free Tier (VPC, RDS, Secrets Manager, EC2, Caddy, S3, CloudWatch), Caddy config (headers OWASP, rate limit, JSON logging), Backup/Restore (RDS snapshots, PITR, pg_dump Λ→S3, runbook DR), On-premise (HW, Docker, JWT RSA 4096, Caddy dominio, hardening, soporte L1/L2/L3)

### Fase 2c — OpenAPI (nemotron)
- `spec/openapi.yaml` completo (3.1.0) con todos los endpoints, schemas, security schemes, responses, parameters

### Fase 3a — POS/Ventas + Stock + Productos (codex)
- `ProductosModule`: CRUD, búsqueda paginada/filtros, variantes, ajuste stock atómico con `ExecuteUpdate` condicional + `MovimientoStock`
- `VentasModule`: POS multi-item, descuentos, pagos mixtos, validación total, descuento stock atómico transaccional, anulación restaura stock/pagos
- Tests DTOs validación

### Fase 3b — Clientes + Caja (nemotron)
- `ClientesModule`: CRUD, búsqueda POS, CtaCte (movimientos Débito/Crédito con saldo), Fidelidad (puntos + historial)
- `CajaModule`: CRUD, apertura arqueo (una sola caja abierta por sucursal), cierre con cálculo automático efectivo sistema (ventas efectivo + entradas - salidas), movimientos manuales solo con arqueo abierto

### Fase 3c — Compras/Proveedores + Reportes (codex)
- `ComprasModule`: Proveedores (CUIT validador dígito verificador), Órdenes CRUD, Recepción parcial/total transaccional (actualiza stock + `MovimientoStock`), Reversión compensatoria, CtaCte proveedor (deuda derivada)
- `ReportesModule`: Ventas diarias, por medio de pago, por vendedor, Top productos, Stock valorizado, Stock bajo, Margen bruto (LINQ + proyecciones + filtro sucursal)

### Fase 4a — AFIP WSFEv1 (codex)
- `AfipModule`: Emitir factura (idempotente: lee último autorizado, reserva número, reintenta consultando), Consultar estado, Último autorizado, Parámetros (alícuotas)
- WSAA: CMS firmado, cache TA por CUIT/ambiente (vence -1 min)
- WSFEv1: FECompUltimoAutorizado, FECAESolicitar, FECompConsultar, FEParamGetTiposIva
- Tests con Fake AFIP client (sin red)

### Fase 4b — Pagos (nemotron)
- **Strategy Pattern**: `IProcesadorPago` → `MercadoPagoProcesador`, `ToqueProcesador` (stub), `TransferenciaProcesador` (manual), `EfectivoProcesador`
- `MercadoPagoClient` tipado (HTTP Client) para Preferencia Checkout Pro, QR Instore v2, Consulta pago
- Config `MercadoPagoOptions` (AccessToken, WebhookSecret, BaseUrl, WebhookBaseUrl) desde env vars; 503 si faltan
- **Webhook `/pagos/webhook`**: `AllowAnonymous`, valida firma HMAC-SHA256 (`x-signature` con `FixedTimeEquals`), rechaza ts > 5 min, idempotente (mismo pago 2 veces no duplica), **nunca confía en monto del body** (consulta API MP)
- **Reconciliación `/pagos/reconciliacion`**: Lista pagos Pendiente > N min, re-consulta proveedor, actualiza si aprobado
- **Estado por venta `/pagos/{ventaId}/estado`**: Total venta, pagado, saldo, lista pagos (filtrado por sucursal)
- 15 tests Pagos (Webhook, Idempotencia, Strategy) — todos pasan

### Fase 5 — Tests + Seguridad + Docs Finales (ambos)
- **Tests de integración habilitados** (quitado `<Compile Remove="Integracion\**\*.cs" />`)
  - `EndpointAuthorizationTests`: Recorre `EndpointDataSource`, verifica que **todo endpoint no público tiene autorización** (policy, roles, schemes, o `RequireAuthorization()`). Públicos válidos: `/health`, `/auth/login`, `/auth/refresh`, `/auth/logout`, `/pagos/webhook`. **Pasa sin Docker**.
  - `PostgresIntegrationTests`: 6 tests (RLS aisla tenants, API exige token/permisos, login clave incorrecta, flujo venta descuenta stock, compra recepción parcial, factura AFIP fake). **Se saltan con `[Xunit.SkippableFactAttribute]` + `Xunit.Skip.If(!DockerDisponible, "Docker no disponible")`**; chequeo de Docker barato y cacheado en `InitializeAsync` (intenta iniciar contenedor Testcontainers, si falla cachea `false`).
- **Revisión seguridad completa** → `docs/seguridad/revision.md` (12 categorías, 50+ checkpoints, riesgos, ubicación, estado, verificación)
- **Build y tests verificados**: `dotnet build Ecommerce.sln` OK, `dotnet test Ecommerce.sln` → 37 pasan, 6 saltados (Docker)

---

## ❌ Qué NO se logró / Quedó pendiente

| Área | Qué falta | Detalle / Bloqueante |
|------|-----------|---------------------|
| **CORS** | Middleware configurable | `Program.cs` no tiene `AddCors`/`UseCors`. Requiere `AllowedOrigins` de config, sin `AllowAnyOrigin` con credenciales. |
| **Account Lockout** | Contador intentos fallidos + lockout temporal | Solo rate limit por IP (5/min). Falta lockout por usuario (ej. 5 fallos → 15 min). |
| **Error Handling por entorno** | `UseExceptionHandler` en Production, `UseDeveloperExceptionPage` en Development | Hoy exceptions devuelven 500 genérico sin stack trace en Production (OK) pero sin página de error amigable. |
| **Rate Limiting global** | Límite global (ej. 100 req/10s IP) + endpoints críticos más estrictos | Solo login tiene rate limit. Falta en AFIP, webhooks, endpoints mutantes. |
| **Idempotency-Key header** | Infra común para persistir resultados idempotentes (24h) | OpenAPI lo describe, headers aceptados en endpoints mutantes, pero no hay implementación. |
| **Precios múltiples / Categoría / Código barras** | Campos modelados en `Producto` | Hoy en `Atributos` JSONB. Requiere migración Domain/Data. |
| **Costo histórico en VentaDetalle** | `CostoUnitario` snapshot al momento de venta | Hoy `VentaDetalle.CostoUnitario` existe pero reportes usan `Producto.PrecioCosto` actual. |
| **Recepción compra: histórico cantidades** | `CompraDetalle.CantidadSolicitada` + `CantidadRecibida` | Hoy `Cantidad` = pendiente. Requiere migración. |
| **Pagos proveedor / CtaCte proveedor** | Entidad `CuentaCorrienteProveedorMovimiento` | Endpoint `/proveedores/{id}/cuenta-corriente` muestra solo deuda derivada. |
| **FacturaAfip Estado/Observaciones** | Migración para persistir `EstadoFacturaAfip` + `Observaciones` | Hoy usa CAE=0 + marca técnica en `XmlResponse`. AFIP Module compila pero campos no existen en BD. |
| **AFIP Multi-tenant real** | Config AFIP por Sucursal/Empresa (CUIT, cert, punto venta) | Hoy config global por proceso (`AFIP:__*`). Requiere extensión Domain/Data. |
| **ToqueProcesador** | Implementación real | Stub `NotSupported`. Requiere credenciales/API Toque. |

---

## ⚠️ Qué no se pudo verificar (requiere entorno externo)

| Componente | Qué falta | Por qué |
|------------|-----------|---------|
| **AFIP Real (Homologación/Producción)** | Llamadas reales WSAA/WSFEv1 | Requiere certificado AFIP, CUIT, clave fiscal, ambiente homologación. No hay credenciales de prueba en el entorno. |
| **MercadoPago Real** | Crear preferencia, QR, webhook real, reconciliación | Requiere `AccessToken` y `WebhookSecret` de cuenta MP real + URL pública para webhook (ngrok/tunnel). |
| **PostgreSQL / Docker** | Tests de integración `PostgresIntegrationTests` (RLS, transacciones, migraciones) | Docker daemon no disponible en este entorno. Tests se saltan con `SkipException`. |
| **Despliegue AWS / Caddy / On-premise** | Validar Docker build, compose up, pipeline CI/CD, TLS automático | Requieren infraestructura real (AWS account, dominio, certificados, secrets). |
| **Migración EF a PostgreSQL** | `dotnet ef database update` + verificación RLS | Sin PostgreSQL disponible. Script SQL generado (`docs/build/migracion.sql`, `migrations-idempotent.sql`) validado sintácticamente. |

---

## 📦 Próximos Pasos (Roadmap)

### Inmediato (para pasar a Production)
1. **Implementar CORS** en `Program.cs` con `AllowedOrigins` configurable
2. **Account Lockout** por usuario (5 fallos → 15 min)
3. **Error Handling** condicionado por entorno
4. **Actualizar dependencias test**: `Microsoft.EntityFrameworkCore.Sqlite` 9.x (resuelve SQLitePCLRaw CVE)
5. **Migrar `Microsoft.Bcl.Cryptography`** → `System.Security.Cryptography.Pkcs` built-in (net8.0+)

### Corto Plazo (v1.1)
6. **Idempotency-Key** middleware + store (Redis/DB, TTL 24h)
7. **Campos Producto**: Categoría, CódigoBarras, PermiteSinStock como columnas (migración)
8. **Costo histórico** en `VentaDetalle` (ya existe propiedad, asegurar que se setea en POS)
9. **Recepción compra**: `CantidadSolicitada` / `CantidadRecibida` (migración)
10. **Pagos proveedor**: Entidad `CuentaCorrienteProveedorMovimiento` + endpoints
11. **FacturaAfip**: Migración `Estado` + `Observaciones` + cola durable
12. **AFIP Multi-tenant**: Config por Sucursal/Empresa en Domain/Data

### Medio Plazo (v1.2+)
13. **ToqueProcesador** real + otros proveedores (Tarjeta Débito/Crédito, Cheque)
14. **Auditoría acceso** endpoints sensibles (Structured logging → Seq/Elastic)
15. **Rate Limiting global** + por endpoint (YARP / AspNetCoreRateLimit)
16. **Frontend Vite** (React/Vue/Svelte) + integración CORS real
17. **Documentación API** interactiva (Scalar / Swagger UI embebido)

---

## 📊 Métricas Finales

| Métrica | Valor |
|---------|-------|
| Proyectos en solución | 4 |
| Líneas de código (src/) | ~8.500 |
| Tests unitarios (xUnit) | 36 (Auth, Productos, Ventas, Clientes, Caja, Compras, Reportes, AFIP, Pagos) |
| Tests integración | 7 (1 pasa sin Docker, 6 saltados) |
| Endpoints API | 60+ |
| Entidades Domain | 22 |
| Migraciones EF | 1 (idempotente + RLS) |
| Vulnerabilidades conocidas (transitivas) | 2 (Microsoft.Bcl.Cryptography, SQLitePCLRaw) — documentadas con plan |
| Build | ✅ OK (0 errores, 6 warnings NU1903) |
| Tests totales | 43 (37 pass, 6 skip) |

---

## 🎓 Lo Aprendido (Modo Profesor)

- **Arquitectura por features** (`IEndpointModule` + reflexión) evita conflictos de merge entre agentes
- **Multi-tenant** en 3 capas: Claim JWT → `ITenantContext` → GlobalQueryFilter EF → RLS PostgreSQL (defensa en profundidad)
- **Auth moderna**: Argon2id + JWT RS256 corta vida + Refresh rotación + TOTP obligatorio roles altos
- **Dinero**: `decimal(18,2)` siempre, redondeo `MidpointRounding.AwayFromZero`, stock `decimal(18,3)`
- **Transaccionalidad**: `ExecuteUpdate` condicional + `MovimientoStock` en misma transacción = consistencia sin locks aplicación
- **Webhooks seguros**: Firma HMAC tiempo constante + timestamp replay protection + idempotencia + **verificación monto en proveedor**
- **Tests**: Unitarios rápidos (DTOs, lógica pura) + Integración saltables (Testcontainers) + Authorization scan automatizado
- **Seguridad por capas**: Validación DTO → Authorization Policy → Tenant Filter → RLS DB → Parameterized SQL

---

*Generado automáticamente al cierre de Fase 5b. Para dudas, ver `docs/build/LOG.md` (historial comandos) y `docs/build/PEDIDOS.md` (pendientes de integración Domain/Data).*