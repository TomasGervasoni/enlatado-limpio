# Registro de licencias de dependencias

Este documento registra las licencias de todas las dependencias externas usadas en el proyecto. Solo se permiten licencias permisivas (MIT, Apache-2.0, BSD).

## Backend (.NET - src/Api, src/Data, src/Domain)

| Paquete | Versión | Licencia | Proyecto |
|---------|---------|----------|----------|
| Microsoft.AspNetCore.App | 11.0.x | MIT | Api |
| Microsoft.EntityFrameworkCore | 11.0.x | MIT | Data |
| Microsoft.EntityFrameworkCore.Relational | 11.0.x | MIT | Data |
| Npgsql.EntityFrameworkCore.PostgreSQL | 11.0.x | MIT | Data |
| Npgsql | 9.0.x | MIT | Data |
| Microsoft.AspNetCore.Authentication.JwtBearer | 11.0.x | MIT | Api |
| System.IdentityModel.Tokens.Jwt | 8.0.x | MIT | Api |
| Microsoft.Extensions.Configuration | 11.0.x | MIT | Api, Tests |
| Microsoft.Extensions.Configuration.Memory | 11.0.x | MIT | Tests |
| Microsoft.Extensions.Hosting | 11.0.x | MIT | Api |
| Microsoft.AspNetCore.Http.Abstractions | 11.0.x | MIT | Api |
| Microsoft.AspNetCore.Http.Json | 11.0.x | MIT | Api |
| System.Security.Cryptography.Pkcs | 9.0.x | MIT | Api (built-in .NET 11) |
| System.Text.Json | 9.0.x | MIT | Api |
| Argon2 | 1.3.x | MIT | Api (hash de contraseñas) |
| Otp.NET | 1.3.x | MIT | Api (TOTP) |
| MiniExcel | 1.35.0 | MIT | Api (importación Excel) |
| Lib.Net.Http.WebPush | 3.0.1 | MIT | Api (Web Push VAPID - p7e) |
| Testcontainers | 4.0.x | MIT | Tests (solo tests) |
| xunit | 2.9.x | Apache-2.0 | Tests |
| xunit.runner.visualstudio | 2.9.x | Apache-2.0 | Tests |
| Microsoft.NET.Test.Sdk | 17.0.x | MIT | Tests |
| FluentAssertions | 7.0.x | Apache-2.0 | Tests |
| Microsoft.EntityFrameworkCore.Sqlite | 9.0.x | MIT | Tests |
| Npgsql.EntityFrameworkCore.PostgreSQL | 11.0.x | MIT | Tests (integración) |

### Dependencias con vulnerabilidades conocidas (transitivas)

| Paquete | Versión | Licencia | Vulnerabilidad | Estado |
|---------|---------|----------|----------------|--------|
| Microsoft.Bcl.Cryptography | 10.0.2 | MIT | GHSA-jhxf-6qff-p2jg (High) | Transitiva de System.Security.Cryptography.Pkcs (built-in en .NET 11). Pendiente migración a built-in. |
| SQLitePCLRaw.lib.e_sqlite3 | 2.1.6 | MIT | GHSA-2m69-gcr7-jv3q (High) | Solo en tests (Microsoft.EntityFrameworkCore.Sqlite). Pendiente actualizar EF Core Sqlite a 9.x. |

## Frontend (src/Web)

| Paquete | Versión | Licencia |
|---------|---------|----------|
| vite | 6.x | MIT |
| vitest | 2.x | MIT |
| jsdom | 25.x | MIT |
| @types/node | 22.x | MIT |
| jsbarcode | 3.11.x | MIT |
| @zxing/browser | 0.1.x | Apache-2.0 |
| xlsx | 0.18.x | Apache-2.0 |

## Infraestructura / Docker

| Herramienta | Licencia |
|-------------|----------|
| Docker | Apache-2.0 |
| PostgreSQL 16 | PostgreSQL License (permisiva) |
| Caddy | Apache-2.0 |

## Política

- **NO se permiten** dependencias con licencias copyleft (GPL, LGPL, AGPL) ni licencias comerciales/duales (ej. QuestPDF, EPPlus comercial).
- Todas las dependencias nuevas deben verificarse con `dotnet list package --include-transitive` y documentarse aquí.
- Las vulnerabilidades transitivas conocidas se documentan arriba y se priorizan para actualización.

## Verificación

Ejecutar en CI:
```bash
dotnet list package --include-transitive --vulnerable
dotnet list package --include-transitive --outdated
```