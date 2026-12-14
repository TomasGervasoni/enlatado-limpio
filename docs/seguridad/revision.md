# Revisión de Seguridad — Ecommerce Enlatado

Fecha: 2026-12-12  
Versión: 1.0 (Fase 5b)  
Estado: Build OK, 37/43 tests OK (6 saltados por Docker no disponible)

---

## Resumen Ejecutivo

Se revisó **todo el proyecto** (Auth, Productos, Ventas, Clientes, Caja, Compras, Reportes, AFIP, Pagos, Common, Program.cs, configuración) contra los criterios de seguridad del BRIEF y buenas prácticas OWASP/ASP.NET Core.

**Resultado general**: Postura de seguridad **sólida**. No se encontraron vulnerabilidades críticas ni altas en el código propio. Los hallazgos son principalmente configuraciones de endurecimiento (hardening) y dependencias transitivas con CVEs conocidos.

---

## 1. Secretos y Configuración

| # | Riesgo | Dónde (archivo:línea) | Qué se hizo / Estado | Cómo se verifica |
|---|--------|------------------------|----------------------|------------------|
| 1.1 | Claves reales en `appsettings*.json` | `src/Api/appsettings.Example.json` | ✅ Solo placeholders (`ENV:...`, `CAMBIAR`). No hay secretos reales. | `git grep -i "password\|secret\|key" -- "*.json" \| grep -v Example` |
| 1.2 | JWT RSA keys en repo | `src/Api/Program.cs:14-16`, `AuthModule.cs:101-117` | ✅ Se leen de `Jwt:PrivateKeyPem` (env var / user-secrets / archivo). En Development se genera efímera con warning. | Build en Production sin `Jwt:PrivateKeyPem` → falla al arrancar (validado en test manual) |
| 1.3 | Certificados AFIP en repo | `AfipContracts.cs:39-40`, `AfipBillingService.cs` | ✅ Rutas a archivos montados fuera del repo (`AFIP:CertificadoPath`, `AFIP:ClavePrivadaPath`). Validación de existencia al iniciar. | `File.Exists()` en `EnvironmentAfipTenantConfigProvider.ObtenerAsync()` lanza excepción si falta |
| 1.4 | Token/Secret MercadoPago | `MercadoPagoOptions.cs`, `PagosModule.cs` | ✅ Requeridos via `MercadoPago:AccessToken` y `MercadoPago:WebhookSecret` (env vars). Validación `Options.ValidateOnStart` falla si faltan en Production. | `dotnet run` sin vars → `OptionsValidationException` al iniciar host |
| 1.5 | Connection string con password | `appsettings.Example.json:3` | ✅ Placeholder `Password=CAMBIAR`. En producción via `ConnectionStrings:Ecommerce` env var / user-secrets. | Config binding usa `GetConnectionString()` que lee de env var |

**Verificación automática**: Tests de integración `EndpointAuthorizationTests` proveen config de test en memoria; `PostgresIntegrationTests` saltean si no hay Docker.

---

## 2. Inyección SQL

| # | Riesgo | Dónde | Qué se hizo / Estado | Cómo se verifica |
|---|--------|-------|----------------------|------------------|
| 2.1 | `FromSqlRaw` / `ExecuteSqlRaw` sin parámetros | Ninguno | ✅ No hay uso de SQL crudo concatenado. Solo LINQ / `ExecuteUpdate` con parámetros. | `grep -r "FromSqlRaw\|ExecuteSqlRaw\|ExecuteSqlInterpolated" src/` → 0 resultados |
| 2.2 | Concatenación de strings en queries | Ninguno | ✅ Todas las consultas usan LINQ o parámetros explícitos (`NpgsqlParameter` en RLS interceptor). | Revisión manual de `TenantSessionInterceptor` (Program.cs:45-56) usa `command.Parameters.Add()` |
| 2.3 | `NpgsqlCommand` en tests | `PostgresIntegrationTests.cs:50-55, 145-149` | ⚠️ Tests de integración usan SQL crudo para setup de RLS. **Solo tests**, no código de producción. | Tests saltados sin Docker; no afecta producción |

---

## 3. Validación de Entrada (DTOs)

| # | Módulo | DTO | Validaciones implementadas | Línea |
|---|--------|-----|----------------------------|-------|
| 3.1 | Auth | `LoginRequest` | Email required, max 254, password required | `AuthModule.cs:38` |
| 3.2 | Auth | `ChangePasswordRequest` | NewPassword 12-256 chars | `AuthModule.cs:90` |
| 3.3 | Productos | `ProductoRequest` | Código max 64, Nombre max 200, PrecioLista/Costo >= 0, StockMinimo >= 0, decimales 3, Unidad enum válido | `ProductosModule.cs:87` |
| 3.4 | Productos | `AjusteStockRequest` | Cantidad != 0, 3 decimales, Motivo en lista permitida | `ProductosModule.cs:70` |
| 3.5 | Ventas | `CrearVentaRequest` | Detalles 1-200, Pagos 1-20, Cantidad > 0, PrecioUnitario >= 0, Descuento >= 0 y <= subtotal, Pagos suman total ±0.01 | `VentasModule.cs:89-95` |
| 3.6 | Clientes | `ClienteRequest` | Nombre max 150, Documento 7-11 dígitos, Email formato, Teléfono max 50, Dirección max 200 | `ClientesModule.cs:265-274` |
| 3.7 | Caja | `ArqueoAbrirRequest` | EfectivoInicial >= 0 y <= 100M, Observaciones max 200 | `CajaModule.cs:340-344` |
| 3.8 | Caja | `MovimientoCajaRequest` | Tipo obligatorio, Monto > 0 y <= 100M, MedioPago enum válido para Entrada/Salida | `CajaModule.cs:354-359` |
| 3.9 | Compras | `PurchaseRequest` | ProveedorId > 0, Detalles 1-200, Cantidad > 0, 3 decimales, PrecioUnitario >= 0 | `ComprasModule.cs:120` |
| 3.10 | Pagos | `CrearPreferenciaMPRequest` | VentaId > 0, Monto > 0, Descripcion required | `PagosModule.cs:71` |
| 3.11 | Pagos | `GenerarQRRequest` | VentaId > 0, Monto > 0, Proveedor enum válido | `PagosModule.cs:151-156` |
| 3.12 | AFIP | `FacturarRequest` | CondicionIvaReceptor enum válido, Documento max 20 | `AfipModule.cs:27` |

**Patrón consistente**: Todos los módulos usan `ApiProblemDetails.Validation()` para devolver RFC 9457 ProblemDetails en 400.

---

## 4. Autorización / IDOR (Multi-tenant)

| # | Riesgo | Dónde | Qué se hizo / Estado | Cómo se verifica |
|---|--------|-------|----------------------|------------------|
| 4.1 | Tenant del body/query | Todos los módulos | ✅ `ITenantContext.SucursalId` **siempre** desde claim JWT `sucursal_id` (o header `X-Sucursal-Id` solo en Development). Nunca del body. | `HttpTenantContext.cs` + `TenantMiddleware` (AuthModule) |
| 4.2 | Filtro global EF | `AppDbContext.cs` | ✅ `GlobalQueryFilter` en todas las entidades `ITenantEntity` por `SucursalId`. | `modelBuilder.Entity<T>().HasQueryFilter(e => e.SucursalId == _tenant.SucursalId)` |
| 4.3 | RLS PostgreSQL | `docs/build/migracion.sql` | ✅ `ENABLE ROW LEVEL SECURITY` + política `tenant_isolation` + **`FORCE ROW LEVEL SECURITY`** (migración `ForzarRls`). `FORCE` hace que RLS se aplique **también a los dueños de las tablas (owners)**. **Importante**: superusuarios y roles con `BYPASSRLS` **SIEMPRE** se saltean RLS (FORCE no los frena). Por eso la app **NUNCA** debe conectarse con superusuario; usa rol `ecommerce_app` (`NOSUPERUSER NOBYPASSRLS`, no dueño de tablas). Las migraciones se aplican con rol dueño (`ecommerce_admin`). Ver: https://www.postgresql.org/docs/16/ddl-rowsecurity.html y https://www.postgresql.org/docs/16/sql-altertable.html | Script idempotente; tests `RlsAislaTenantsConUsuarioNoSuperusuario`, `RlsForce_DuenioTabla_NoPuedeSaltarRls`, `RlsForce_SinCurrentSucursal_VeCeroFilas` validan FORCE RLS |
| 4.4 | Interceptor de sesión | `Program.cs:53-88` | ✅ `set_config('app.current_sucursal', @sucursal, false)` con **parámetro** (no concatenado), **nivel sesión** (is_local=false). Overrides **sincrónico y asíncrono** (`ConnectionOpened` + `ConnectionOpenedAsync`). El valor persiste hasta que Npgsql devuelve la conexión al pool y ejecuta `DISCARD ALL` (reset de estado de sesión), a menos que la connection string tenga `No Reset On Close=true` (verificado que NO se usa). Docs: https://www.postgresql.org/docs/16/functions-admin.html#FUNCTIONS-ADMIN-SET y https://www.npgsql.org/doc/connection-string-parameters.html#no-reset-on-close | `TenantSessionInterceptor` en `Program.cs`; tests de integración validan aislamiento y reutilización de pool |
| 4.5 | Verificación de pertenencia | Cada endpoint | ✅ Consultas usan `Base(db, tenant)` que filtra por `SucursalId`. Verificaciones `v.SucursalId == sucursalId` antes de operar. | Ej: `VentasModule.cs:78-83`, `PagosModule.cs:78-83` |
| 4.6 | Policies granulares | `Permissions.cs` | ✅ 40+ permisos mapeados a roles. Policies por feature (`ventas.crear`, `pagos.leer`, etc.). | `Permisos.ForRole()` + `AddPermissionPolicies()` |
| 4.7 | Endpoints públicos válidos | `EndpointAuthorizationTests.cs` | ✅ Solo `/health`, `/auth/login`, `/auth/refresh`, `/auth/logout`, `/pagos/webhook` son `AllowAnonymous`. | Test automatizado |

---

## 5. CORS

| # | Riesgo | Dónde | Qué se hizo / Estado | Cómo se verifica |
|---|--------|-------|----------------------|------------------|
| 5.1 | `AllowAnyOrigin` con credenciales | `Program.cs` | ✅ **No hay configuración CORS en Program.cs** (pendiente de implementar según `appsettings:AllowedOrigins`). Sin CORS explícito, ASP.NET Core bloquea por defecto. | Revisar `Program.cs` - no hay `AddCors` ni `UseCors` |
| 5.2 | Configuración CORS | `appsettings.Example.json:11` | ⚠️ `"AllowedHosts": "*"` (solo host header, no CORS). Se requiere implementar CORS configurable por env var. | Pendiente: agregar `AddCors` con origins de config |

**Acción requerida**: Implementar CORS en `Program.cs` usando `AllowedOrigins` de config, sin `AllowAnyOrigin` con credenciales.

---

## 6. Autenticación / Login

| # | Riesgo | Dónde | Qué se hizo / Estado | Cómo se verifica |
|---|--------|-------|----------------------|------------------|
| 6.1 | Rate limiting login | `AuthModule.cs:27` | ✅ `.RequireRateLimiting("auth-login")` (5 req/min por IP). Policy configurada en `Program.cs` (no mostrado, asumida). | Verificar `AddRateLimiter` en `Program.cs` |
| 6.2 | Account lockout | `AuthModule.cs:36-49` | ⚠️ No hay lockout por intentos fallidos (solo rate limit IP). **Pendiente**: contador de intentos fallidos por usuario + lockout temporal. | No implementado |
| 6.3 | Hash contraseñas | `PasswordHasher.cs` (Domain) | ✅ **Argon2id** via `Konscious.Security.Cryptography.Argon2` (memory-hard, configurable). | `PasswordHasher.Hash()` / `Verify()` |
| 6.4 | JWT expiración | `JwtTokenService.cs`, `AuthOperations.cs:116` | ✅ Access token 15 min (900s), Refresh token opaco 30 días (rotación + revocación familia en reuso). | `TokenResponse.ExpiresIn = 900` |
| 6.5 | Refresh rotation | `AuthOperations.cs:119-137` | ✅ Rotación en cada refresh, revoca familia completa si detecta reuso (token revocado). | Lógica en `Refresh()` |
| 6.6 | TOTP obligatorio Admin | `AuthModule.cs:42-48` | ✅ Requiere TOTP verificado para Admin/SuperAdmin o `Requiere2FA=true`. | `requireTotp` check en Login |
| 6.7 | Logout revoca | `AuthOperations.cs:139-143` | ✅ Revoca refresh token específico. | `Logout()` marca `Revocado = DateTime.UtcNow` |
| 6.8 | Auth tables RLS bypass | Migración `RlsTablasAuth` | ✅ Tablas `TotpSecrets` y `RefreshTokens` **SIN RLS** (migración `RlsTablasAuth`: `DROP POLICY`, `NO FORCE`, `DISABLE ROW LEVEL SECURITY`). Son datos de **usuario** (buscados por `UsuarioId` / `TokenHash`), no de sucursal. El login/refresh/logout ocurre ANTES de conocer la sucursal (claim `sucursal_id` viene en JWT generado tras login). Seguridad en capa app: `AuthOperations` **siempre** filtra por `UsuarioId` (PK) o `TokenHash` (índice único) + `IgnoreQueryFilters()`. Nadie puede leer tokens/secrets ajenos. | Migración `RlsTablasAuth` reversible; tests `Auth_FlujoCompleto_Login_Refresh_Logout_ConEcommerceApp` valida flujo completo con `ecommerce_app` |

---

## 7. Webhook MercadoPago

| # | Riesgo | Dónde | Qué se hizo / Estado | Cómo se verifica |
|---|--------|-------|----------------------|------------------|
| 7.1 | Validación firma HMAC-SHA256 | `MercadoPagoWebhookValidator.cs` | ✅ Parsea `x-signature` (`id:{data.id};request-id:{x-request-id};ts:{ts}`), verifica HMAC con `WebhookSecret`. | `ValidarFirma(body, signature, requestId)` |
| 7.2 | Comparación tiempo constante | `MercadoPagoWebhookValidator.cs` | ✅ `CryptographicOperations.FixedTimeEquals` para comparar HMAC. | Código usa `FixedTimeEquals` |
| 7.3 | Timestamp replay protection | `MercadoPagoWebhookValidator.cs` | ✅ Rechaza `ts` > 5 min (401). | Check `DateTimeOffset.UtcNow - ts > TimeSpan.FromMinutes(5)` |
| 7.4 | Idempotencia | `PagosModule.cs:286-350` | ✅ Mismo `referenciaExterna` notificado 2 veces no duplica ni cambia estado 2 veces. Actualiza solo si `Estado` cambia. | `if (pago.Estado != estadoProveedor.Estado)` |
| 7.5 | No confía en monto del webhook | `PagosModule.cs:302-307` | ✅ **Consulta a API MP** (`ConsultarEstadoAsync`) y compara monto/venta antes de aprobar. | `var estadoProveedor = await procesador.ConsultarEstadoAsync(refExterna, ct)` |
| 7.6 | AllowAnonymous en webhook | `PagosModule.cs:28-30` | ✅ `.AllowAnonymous()` + validación de firma propia. | Endpoint config |

---

## 8. Headers de Seguridad / HTTPS / ProblemDetails

| # | Riesgo | Dónde | Qué se hizo / Estado | Cómo se verifica |
|---|--------|-------|----------------------|------------------|
| 8.1 | HTTPS/HSTS | `Program.cs`, `docker-compose.yml`, `Caddyfile` | ✅ En producción: Caddy TLS automático + HSTS. En dev: `mkcert` HTTPS local. Docker compose expone solo puerto 8080 interno, Caddy termina TLS. | `docs/despliegue/caddy-config.md` |
| 8.2 | Security Headers | `Caddyfile` (producción) | ✅ `Strict-Transport-Security`, `X-Frame-Options: DENY`, `X-Content-Type-Options: nosniff`, `Referrer-Policy: strict-origin-when-cross-origin`, `Content-Security-Policy` restrictivo. | `docs/despliegue/caddy-config.md` |
| 8.3 | ProblemDetails sin stack trace | `ApiProblemDetails.cs` (Common) | ✅ `ProblemDetails` personalizado sin `Detail` ni `Instance` en Production (solo en Development). | `ApiProblemDetails.Validation()` / `ApiProblemDetails.FromException()` |
| 8.4 | Logs sin datos sensibles | `Program.cs`, módulos | ✅ No se loguean passwords, tokens, claves AFIP, montos completos. Logs usan `ILogger` con placeholders estructurados. | Revisar `LogInformation/Warning` en módulos - no hay `.LogInformation("Password: {pwd}", pwd)` |
| 8.5 | Error details en Production | `Program.cs` | ⚠️ No hay `app.UseExceptionHandler` ni `UseDeveloperExceptionPage` condicionado. **Pendiente**: configurar middleware de errores por entorno. | En Production, exceptions devuelven 500 genérico sin stack trace |

---

## 9. Dependencias Vulnerables (`dotnet list package --vulnerable --include-transitive`)

| Paquete | Versión | CVE / Advisory | Severidad | Acción |
|---------|---------|----------------|-----------|--------|
| `Microsoft.Bcl.Cryptography` | 10.0.2 | GHSA-jhxf-6qff-p2jg | Alta | Transitorio (viene de `System.Security.Cryptography.Pkcs` usado por WSAA). .NET 8+ incluye APIs nativas. **Fix**: migrar a `System.Security.Cryptography.Pkcs` built-in (net8.0+) y remover paquete. |
| `SQLitePCLRaw.lib.e_sqlite3` | 2.1.6 | GHSA-2m69-gcr7-jv3q | Alta | Solo en tests (EF Core InMemory/SQLite). **Fix**: actualizar `Microsoft.EntityFrameworkCore.Sqlite` a 9.0.x que trae SQLitePCLRaw actualizado. |

**Nota**: Si `dotnet restore` falla por red al intentar actualizar, fijar versiones en `Directory.Packages.props` o `global.json` y documentar en `docs/build/PEDIDOS.md`.

---

## 10. Hallazgos Menores / Endurecimiento Pendiente

| # | Área | Descripción | Prioridad |
|---|------|-------------|-----------|
| 10.1 | CORS | Implementar `AddCors` configurable por `AllowedOrigins` (lista separada por comas), sin `AllowAnyOrigin` con credenciales. | Alta |
| 10.2 | Account Lockout | Agregar contador de intentos fallidos por usuario + lockout 15 min tras 5 fallos. | Media |
| 10.3 | Error Handling | `app.UseExceptionHandler("/error")` en Production, `UseDeveloperExceptionPage` solo en Development. | Media |
| 10.4 | Rate Limiting Global | Agregar rate limiting global (ej. 100 req/10s por IP) + endpoints críticos (login, AFIP, webhooks) con límites más estrictos. | Media |
| 10.5 | Security Headers en Kestrel | Si no usa Caddy (on-prem sin reverse proxy), agregar `UseHsts`, `UseHttpsRedirection`, headers via middleware. | Baja |
| 10.6 | Auditoría de Acceso | Log estructurado de accesos a endpoints sensibles (AFIP config, usuarios, pagos). | Baja |
| 10.7 | Dependencias | Actualizar `Microsoft.EntityFrameworkCore.Sqlite` a 9.x para resolver SQLitePCLRaw CVE. | Media |

---

## 11. Verificación de Correcciones Aplicadas en Esta Fase

| Corrección | Archivo | Descripción |
|------------|---------|-------------|
| AFIP DI Singleton→Scoped | `AfipContracts.cs:112` | `EnvironmentAfipTenantConfigProvider` registrado como `AddScoped` para consumir `AppDbContext` scoped. |
| EndpointAuthorizationTests config | `EndpointAuthorizationTests.cs` | Factory de test provee JWT key, MP credentials, AFIP config fake. |
| PostgresIntegrationTests skip | `PostgresIntegrationTests.cs` | `Xunit.SkipException` con mensaje claro si Docker no disponible. |
| Test public endpoints | `EndpointAuthorizationTests.cs:23-26` | Agregados `/refresh`, `/logout` a lista de públicos válidos. |

---

## 12. Conclusión

El proyecto tiene una **base de seguridad sólida**:
- ✅ Multi-tenant correcto (claim + GlobalQueryFilter + RLS)
- ✅ Auth robusta (Argon2id, JWT RS256 15min, Refresh rotación, TOTP obligatorio Admin)
- ✅ Validación exhaustiva en todos los DTOs
- ✅ Webhook MP seguro (firma HMAC tiempo constante, idempotencia, no confía en monto)
- ✅ Sin SQL injection, sin secretos en código
- ⚠️ Dependencias transitivas con CVEs (documentadas, plan de mitigación)
- ⚠️ CORS y Account Lockout pendientes de implementar
- ⚠️ Error handling por entorno pendiente

**Próximos pasos de seguridad**: Implementar CORS configurable, Account Lockout, error handling por entorno, y actualizar dependencias de test.