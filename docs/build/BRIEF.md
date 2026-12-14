# BRIEF DE CONSTRUCCIÓN (compartido por todos los agentes)

Fuente de verdad: `ECOMMERCE-ENLATADO-SPEC.md` (raíz). Si el brief y el spec chocan, gana el brief (son decisiones ya tomadas).

## Decisiones tomadas
- Solución: `Ecommerce.sln` en la raíz. Proyectos: `src/Domain` (net8.0), `src/Data` (net8.0, EF Core 8 + Npgsql), `src/Api` (net11.0, Minimal APIs), `tests/Ecommerce.Tests` (net11.0, xUnit).
  Motivo: en esta máquina solo hay runtime ASP.NET 11; Domain/Data quedan en net8.0 (compatibles).
- Namespaces: `Ecommerce.Domain`, `Ecommerce.Data`, `Ecommerce.Api`. El código existente de Domain/Data NO se reescribe: se extiende.
- Multi-tenant: `SucursalId` + Global Query Filter (ya existe en `AppDbContext`) + RLS PostgreSQL como 2da capa (script SQL en migración). El Api setea la sucursal desde el claim `sucursal_id`.
- Auth: JWT RS256 15 min, refresh opaco 30 d (hash en BD, rotación), TOTP con Otp.NET (obligatorio Admin/SuperAdmin), hash de contraseñas Argon2id (paquete `Konscious.Security.Cryptography.Argon2`). Claves RSA NUNCA en el repo: se leen de config/variables de entorno; en dev se generan en memoria si faltan.
- Features en `src/Api/Features/<Modulo>/`; cada una expone una clase `IEndpointModule` (`static void Map(IEndpointRouteBuilder app)` vía interfaz) descubierta por reflexión en `Program.cs`. Así los agentes no editan los mismos archivos.
- Errores: `Result<T>` propio en `src/Api/Common/`, respuestas `ProblemDetails`. Validación de TODA entrada de usuario (DTOs con validación explícita), nunca confiar en el cliente.
- Dinero `decimal(18,2)`, cantidades `decimal(18,3)`. Stock se descuenta de forma atómica (transacción + `ExecuteUpdate` con condición `StockActual >= cantidad`).
- Sin SQL concatenado: solo LINQ o parámetros.
- Tests: xUnit. Sin Docker disponible ahora: usar `Microsoft.EntityFrameworkCore.InMemory`/Sqlite solo para lógica pura; tests que necesiten Postgres real se marcan `[Trait("Category","Integration")]` y se saltan sin `TEST_PG_CONNECTION`.
- No se commitea nada (el usuario decide). No se guardan secretos en archivos versionados. Usar `appsettings.Example.json` + variables de entorno.

## Reglas para agentes
1. Tocá SOLO tus carpetas asignadas (abajo). Si necesitás algo fuera, dejalo anotado en `docs/build/PEDIDOS.md` (append) y seguí.
2. Antes de terminar: `dotnet build Ecommerce.sln` debe compilar sin errores (si falla por código de otro agente en otra carpeta, reportalo y no lo toques).
3. Al terminar, agregá al final de `docs/build/LOG.md` (append): qué hiciste, archivos, qué quedó pendiente, qué comando de verificación corriste y su resultado real.
4. Comentarios de código y docs en español rioplatense.
5. No inventes resultados: si algo no pudiste correr, decilo.

## Fases y dueños
| Fase | Alcance | Dueño de carpetas |
|---|---|---|
| 1 | Resto de entidades Domain, DbContext, migración, RLS, solución, esqueleto Api (`Program.cs`, `Common/`) | codex |
| 2a | Auth (`src/Api/Features/Auth/`, `src/Api/Security/`) | codex |
| 2b | Infra: `Dockerfile`, `docker-compose.yml`, `.github/workflows/`, `.env.example`, `docs/despliegue/` | nemotron |
| 2c | OpenAPI: `spec/openapi.yaml` completo a partir del spec §4 | nemotron |
| 3a | POS/Ventas + Stock + Productos (`Features/Ventas`, `Features/Productos`) | codex |
| 3b | Clientes + Cta Cte + Caja/Arqueo (`Features/Clientes`, `Features/Caja`) | nemotron |
| 3c | Compras/Proveedores + Reportes (`Features/Compras`, `Features/Reportes`) | codex |
| 4a | AFIP WSFEv1 (`Features/Afip`, `src/Api/Services/Afip/`) | codex |
| 4b | Pagos MP/QR/Transferencia + webhooks (`Features/Pagos`) | nemotron |
| 5 | Tests (`tests/`) + revisión de seguridad + docs finales | ambos |
