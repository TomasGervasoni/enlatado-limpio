# Guía de Testing Manual — Ecommerce Enlatado

> **Para quién**: Principiante que está aprendiendo HTML/CSS/JS/C#/SQL.
> **Objetivo**: Seguir paso a paso, "clic por clic", sin saber nada previo.
> **Entorno**: Windows con Docker Desktop, VS Code, Git Bash / PowerShell.
> **Idioma**: Español rioplatense simple.

---

## Tabla de Contenidos

0. [Requisitos previos](#0-requisitos-previos)
1. [Generar secrets de desarrollo](#1-generar-secrets-de-desarrollo)
2. [Levantar todo con Docker Compose](#2-levantar-todo-con-docker-compose)
3. [Probar /health en el navegador](#3-probar-health-en-el-navegador)
4. [Crear el primer usuario / login](#4-crear-el-primer-usuario--login)
5. [Probar la API con manual.http (REST Client)](#5-probar-la-api-con-manualhttp-rest-client)
6. [Prueba de aislamiento entre sucursales](#6-prueba-de-aislamiento-entre-sucursales)
7. [Ver la base de datos desde PostgreSQL](#7-ver-la-base-de-datos-desde-postgresql)
8. [Pagos MercadoPago y ARCA: qué se puede probar sin credenciales reales](#8-pagos-mercadopago-y-arca-qu%C3%A9-se-puede-probar-sin-credenciales-reales)
9. [Correr los tests automáticos](#9-correr-los-tests-autom%C3%A1ticos)
10. [Apagar todo](#10-apagar-todo)
11. [Tabla: "Si algo falla"](#11-tabla-si-algo-falla)

---

## 0. Requisitos previos

### Qué necesitas instalado

| Herramienta | Versión mínima | Para qué sirve |
|-------------|----------------|----------------|
| **Docker Desktop** | 4.x | Corre contenedores (PostgreSQL + API) |
| **VS Code** | 1.x | Editor de código + terminal integrado |
| **Git** | 2.x | Control de versiones (incluye Git Bash) |
| **.NET SDK** | 11.0 | Para `dotnet test` y comandos CLI |

### Verificá que Docker Desktop esté corriendo

1. Abrí **Docker Desktop** (buscalo en el menú Inicio).
2. Esperá a que diga **"Engine running"** (motor corriendo) en la esquina inferior izquierda.
3. Si dice "Starting..." esperá un poco; si dice "Docker Desktop stopped", clic en **Start**.

> **Por qué importa**: Sin Docker Engine no arrancan los contenedores.

### Dónde abrir la terminal

**Opción A: Terminal integrado en VS Code (recomendado)**
1. Abrí VS Code.
2. `Archivo` → `Abrir carpeta` → Seleccioná `C:\Users\tomas\Desktop\Portfolio\EcommercewebYnetcore`
3. `Terminal` → `New Terminal` (o `Ctrl + ñ` / `Ctrl + ` `).
4. La terminal se abre **dentro de la carpeta del proyecto** (verás `PS C:\Users\tomas\Desktop\Portfolio\EcommercewebYnetcore>`).

**Opción B: Git Bash (para scripts `.sh`)**
1. Click derecho en la carpeta del proyecto → `Open Git Bash here`.
2. Es una terminal tipo Linux; los scripts `.sh` corren nativo.

**Opción C: PowerShell (para comandos `dotnet`, `docker`)**
1. En VS Code, la terminal por defecto es PowerShell.
2. Los comandos `docker compose`, `dotnet` funcionan igual.

> **Qué usar para cada cosa**:
> - Scripts `.sh` (`dev-secrets.sh`, `crear-admin.sh`, `seed-dev.sh`) → **Git Bash** o `sh -c "..."` desde PowerShell.
> - `docker compose`, `dotnet test`, `curl` → **PowerShell** (o Git Bash, ambos andan).
> - Consultas `psql` → **PowerShell** con `docker compose exec`.

### Estar en la carpeta correcta

Todos los comandos de acá abajo asumen que estás en:
```
C:\Users\tomas\Desktop\Portfolio\EcommercewebYnetcore
```

Verificá con:
```powershell
pwd
# Debe mostrar: C:\Users\tomas\Desktop\Portfolio\EcommercewebYnetcore
```

---

## 1. Generar secrets de desarrollo

### Qué son los "secrets"

Son **contraseñas y claves** que la app necesita para arrancar:
- Password de PostgreSQL (superusuario `enlatado`)
- Password del rol de la app (`ecommerce_app` — **NO** superusuario)
- Clave privada/pública RSA para firmar JWT (tokens de login)
- Certificado ARCA dummy (para desarrollo)
- Password de admin (para crear el primer usuario)

**NUNCA** se suben a Git. Están en `.gitignore` (carpeta `secrets/`).

### Paso a paso

1. **Abrí Git Bash** en la carpeta del proyecto (click derecho → `Open Git Bash here`).
2. Ejecutá:
   ```bash
   sh scripts/dev-secrets.sh
   ```
   **Explicación del comando**:
   - `sh` = intérprete de shell (corre scripts `.sh` en Windows).
   - `scripts/dev-secrets.sh` = ruta al script.

3. **Qué deberías ver**:
   ```
   === Generando secrets de desarrollo en .../secrets ===
   → Generando Password superusuario postgres (enlatado): .../secrets/db_password.txt
     ✓ Creado
   → Generando Password rol ecommerce_app (app): .../secrets/db_app_password.txt
     ✓ Creado
   → Generando Clave privada JWT (RSA 2048): .../secrets/jwt_private_key.pem
     ✓ Creado
   → Generando Clave pública JWT: .../secrets/jwt_public_key.pem
     ✓ Creada
   → Generando Certificado ARCA (dummy): .../secrets/arca_cert.pfx
     ✓ Creado
   → Generando Password certificado ARCA (dummy): .../secrets/arca_cert_password.txt
     ✓ Creado

   === Secrets generados ===
   total 40
   -rw------- 1 usuario 197121  44 dic 13 10:00 arca_cert_password.txt
   -rw------- 1 usuario 197121  45 dic 13 10:00 arca_cert.pfx
   -rw------- 1 usuario 197121 451 dic 13 10:00 db_app_password.txt
   -rw------- 1 usuario 197121  44 dic 13 10:00 db_password.txt
   -rw------- 1 usuario 197121 1675 dic 13 10:00 jwt_private_key.pem
   -rw-r--r-- 1 usuario 197121  451 dic 13 10:00 jwt_public_key.pem
   ```

4. **Verificá que NO estén en git**:
   ```bash
   git status
   ```
   **Qué deberías ver**:
   ```
   On branch main
   nothing to commit, working tree clean
   ```
   (La carpeta `secrets/` no aparece porque está en `.gitignore`).

> **Si ves `secrets/` en `git status`**: Algo está mal. Revisá `.gitignore` que tenga `secrets/` y **NO hagas commit**.

### Qué hace el script (por partes)

```bash
mkdir -p "$SECRETS_DIR"     # Crea carpeta secrets/ si no existe
chmod 700 "$SECRETS_DIR"    # Solo tu usuario puede entrar (permiso 700)
openssl rand -base64 32     # Genera 32 bytes aleatorios en base64 (password fuerte)
tr -d '\r\n'                # Saca saltos de línea (password en una sola línea)
chmod 600 "$file"           # Solo tu usuario puede leer/escribir (permiso 600)
openssl genrsa 2048         # Genera clave privada RSA 2048 bits
openssl rsa -pubout         # Extrae la clave pública de la privada
```

---

## 2. Levantar todo con Docker Compose

### Qué va a pasar

Docker Compose va a crear **3 contenedores**:
1. **postgres** — Base de datos PostgreSQL 16 (puerto 5432, solo localhost).
2. **migrator** — One-shot: aplica migraciones SQL y sale.
3. **api** — Tu API ASP.NET Core 11 (puerto 8080, solo localhost).

### Paso a paso

1. **En PowerShell** (terminal de VS Code), ejecutá:
   ```powershell
   docker compose up -d --build
   ```
   **Explicación por partes**:
   - `docker compose` = comando de Docker para multi-contenedores (lee `docker-compose.yml`).
   - `up` = "levantar" (crear y arrancar contenedores).
   - `-d` = **detached** (corre en segundo plano, no te traba la terminal).
   - `--build` = **fuerza rebuild** de la imagen de la API (útil la primera vez o si cambiaste código).

2. **Esperá** (tarda 1-3 minutos la primera vez: baja imagen .NET SDK, compila, publica).

3. **Verificá que estén "healthy"**:

   **Opción A: Docker Desktop (visual)**
   - Abrí Docker Desktop → pestaña **Containers**.
   - Deberías ver 3 filas: `enlatado-postgres`, `enlatado-migrator`, `enlatado-api`.
   - Columna **STATUS**: las tres deben decir `healthy` (o `exited (0)` para migrator, que es one-shot).

   **Opción B: Terminal (PowerShell)**
   ```powershell
   docker compose ps
   ```
   **Qué deberías ver**:
   ```
   NAME                 IMAGE                     STATUS                    PORTS
   enlatado-postgres    postgres:16-alpine        healthy (running)         127.0.0.1:5432->5432/tcp
   enlatado-migrator    postgres:16-alpine        exited (0)                (no ports)
   enlatado-api         enlatado/api:1.0.0-local  healthy (running)         127.0.0.1:8080->8080/tcp
   ```

   > **Nota**: `migrator` dice `exited (0)` = **terminó bien** (código 0 = éxito). No se queda corriendo.

### Si algo no está healthy

| Contenedor | Qué revisar |
|------------|-------------|
| `postgres` | `docker compose logs postgres` → ¿Aparece `database system is ready to accept connections`? |
| `migrator` | `docker compose logs migrator` → ¿Falló algún `psql`? ¿Falta `docs/build/migracion.sql`? |
| `api` | `docker compose logs api` → ¿Error de compilación? ¿Falta secret `db_app_password.txt`? |

> **Tip**: `docker compose logs -f api` sigue los logs en vivo (Ctrl+C para salir).

---

## 3. Probar /health en el navegador

### Qué es

Endpoint público (sin login) que dice si la API está viva.

### Paso a paso

1. Abrí tu navegador (Chrome, Edge, Firefox).
2. En la barra de direcciones pegá:
   ```
   http://localhost:8080/health
   ```
3. **Qué deberías ver** (texto plano):
   ```
   Healthy
   ```
   - `HTTP/1.1 200 OK` + body `Healthy` = todo OK.
   - La API usa `MapHealthChecks("/health")` que por defecto devuelve texto plano.
   - Para JSON detallado, se necesita configurar `ResponseWriter` (no está en esta versión).

### Si ves otra cosa

| Qué ves | Causa típica | Qué revisar |
|---------|--------------|-------------|
| `ERR_CONNECTION_REFUSED` | API no arrancó / puerto 8080 ocupado | `docker compose logs api` |
| `503 Service Unavailable` | Healthcheck de DB falla | `docker compose logs api` → busca "db" |
| `{"status":"Unhealthy"}` | Migraciones no aplicadas | `docker compose logs migrator` |
| Página en blanco / 404 | URL mal escrita | Verificá `http://localhost:8080/health` (con `/health`) |

---

## 4. Crear el primer usuario / login

### Cómo funciona acá

**No hay "registro público"**. El primer admin se crea con un **comando CLI seguro** dentro del contenedor:
- Lee email, sucursal y contraseña desde **variables de entorno + archivo secret**.
- **NUNCA** por argumento de línea de comandos (no queda en historial).
- Hashea con **Argon2id** (igual que el login).
- Rol `Admin` (requiere 2FA obligatorio en primer login).
- Idempotente: si ya existe el email, avisa y sale con código 0.

Tenemos **dos scripts** que usan este comando:
- `scripts/crear-admin.sh` → Crea el admin en sucursal 1.
- `scripts/seed-dev.sh` → Crea sucursal 2 + usuario vendedor en sucursal 2 (para probar aislamiento).

### 4.1 Crear el admin (sucursal 1)

**⚠️ IMPORTANTE**: El script `crear-admin.sh` tiene un bug en Windows con Git Bash: el montaje del secret `admin_password` falla porque `docker compose exec -e` no pasa bien las variables. Usá el **workaround** abajo.

#### Workaround recomendado (PowerShell):

1. **En PowerShell** (terminal de VS Code), ejecutá:
   ```powershell
   $ADMIN_PASS = Get-Content secrets/admin_password.txt -Raw
   docker compose exec api sh -c "ADMIN_EMAIL=admin@demo.local ADMIN_SUCURSAL_ID=1 ADMIN_NOMBRE_COMPLETO=Administrador ADMIN_PASSWORD_FILE=/run/secrets/admin_password DB_APP_PASSWORD=\$(cat /run/secrets/db_app_password | tr -d '\n') ConnectionStrings__Ecommerce=\"Host=postgres;Database=enlatado;Username=ecommerce_app;Password=\${DB_APP_PASSWORD}\" dotnet Api.dll crear-admin"
   ```

   **Explicación**:
   - `docker compose exec api sh -c "..."` = corre todo dentro del contenedor, evitando problemas de escape de Git Bash.
   - Seteamos `ConnectionStrings__Ecommerce` manualmente porque el entrypoint no la exporta al proceso `exec`.
   - `DB_APP_PASSWORD=\$(cat /run/secrets/db_app_password ...)` = lee el secret dentro del contenedor.

2. **Qué deberías ver**:
   ```
   info: CrearAdminCommand[0]
         Ejecutando comando crear-admin...
   Usuario administrador creado exitosamente:
     Email: admin@demo.local
     ID: 1
     Sucursal: Sucursal Centro (Demo) (ID: 1)
     Rol: Admin
     Requiere 2FA: Sí (se configurará en el primer login)
     Contraseña: almacenada en /run/secrets/admin_password (no se muestra por seguridad)

   --- PRIMER LOGIN Y 2FA ---
   Al hacer login por primera vez con este usuario:
   1. POST /api/v1/auth/login con email y contraseña
   2. Como el usuario es Admin y Requiere2FA=true, la respuesta será 200 OK con:
      { accessToken: "", refreshToken: "", expiresIn: 0, requires2FA: true, totpSetup: {...} }
   3. Usar el totpSetup (secret, qrCodeUrl, manualEntryKey) para configurar app autenticadora
   4. POST /api/v1/auth/2fa/verify con el código de 6 dígitos
   5. Luego login normal con email, password y totpCode
   ```

3. **Guardá la contraseña** (la vas a necesitar para login):
   ```powershell
   cat secrets/admin_password.txt
   ```
   Copialá a un lado (es un string base64 de 43 caracteres).

### 4.2 Login del admin (primera vez → 2FA)

Ahora vas a hacer login **con curl** (terminal) para ver el flujo 2FA. Después lo harás con REST Client.

1. **En PowerShell** (terminal de VS Code):
   ```powershell
   $ADMIN_PASS = Get-Content secrets/admin_password.txt -Raw
   curl -X POST http://localhost:8080/api/v1/auth/login `
     -H "Content-Type: application/json" `
     -d "{\"email\":\"admin@demo.local\",\"password\":\"$ADMIN_PASS\"}"
   ```
   **Explicación**:
   - `$ADMIN_PASS = Get-Content ...` = lee el archivo y lo guarda en variable.
   - `curl -X POST` = hace request HTTP POST.
   - `-H "Content-Type: application/json"` = header JSON.
   - `-d "..."` = body JSON (escapamos comillas con `\`).

2. **Qué deberías ver** (respuesta 200 OK con `requires2FA: true`):
   ```json
   {
     "accessToken": "",
     "refreshToken": "",
     "expiresIn": 0,
     "requires2FA": true,
     "totpSetup": {
       "secret": "SDY7MEJUIETMOUV3VALQFMAGKCQSPESS",
       "qrCodeUrl": "otpauth://totp/Ecommerce%20Enlatado:admin%40demo.local?secret=SDY7MEJUIETMOUV3VALQFMAGKCQSPESS&issuer=Ecommerce%20Enlatado&digits=6&period=30",
       "manualEntryKey": "SDY7MEJUIETMOUV3VALQFMAGKCQSPESS"
     }
   }
   ```
   - `accessToken: ""` y `expiresIn: 0` = **aún no tenés token**, hay que activar 2FA.
   - `totpSetup.secret` = el secreto Base32 para poner en Google Authenticator / Authy.
   - `totpSetup.qrCodeUrl` = un `otpauth://...` URI (podés usar un generador de QR online para ver el código).
   - `totpSetup.manualEntryKey` = el secreto con espacios cada 4 chars (para escribir a mano).

3. **Configurá 2FA en tu celular**:
   - Abrí **Google Authenticator** (o Authy, Microsoft Authenticator).
   - `+` → `Escanea un código QR` → apuntá al QR (o `Ingresar clave de configuración` → pegá el `manualEntryKey`).
   - La app te va a mostrar un código de **6 dígitos** que cambia cada 30 segundos.

4. **Verificá el código 2FA** (reemplazá `123456` por el código que te da la app **ahora mismo**):
   ```powershell
   curl -X POST http://localhost:8080/api/v1/auth/2fa/verify `
     -H "Content-Type: application/json" `
     -H "Authorization: Bearer " `
     -d '{"code":"123456"}'
   ```
   > **OJO**: El header `Authorization: Bearer ` va **vacío** (el login anterior no dio token). El endpoint `/2fa/verify` usa la cookie/sesión interna del primer login. **En la práctica real**, el flow 2FA setup se hace **logueado** (con token del usuario común). Para Admin primer login, el endpoint `/2fa/verify` **requiere autorización** (ver `AuthModule.cs` línea 30: `RequireAuthorization()`). **Por eso en el manual.http usamos el flujo completo con variables**.

   **Resultado esperado**:
   ```json
   {"message":"2FA activado correctamente."}
   ```

5. **Ahora sí, login normal con 2FA** (reemplazá `123456` por código actual):
   ```powershell
   curl -X POST http://localhost:8080/api/v1/auth/login `
     -H "Content-Type: application/json" `
     -d "{\"email\":\"admin@demo.local\",\"password\":\"$ADMIN_PASS\",\"totpCode\":\"123456\"}"
   ```

   **Qué deberías ver** (token JWT real):
   ```json
   {
     "accessToken": "eyJhbGciOiJSUzI1NiIsInR5cCI6IkpXVCJ9...",
     "refreshToken": "opq_abcdef123456...",
     "expiresIn": 900,
     "requires2FA": false
   }
   ```
   - `accessToken` = **JWT RS256** (15 min = 900 seg). Guardalo.
   - `refreshToken` = token opaco (30 días). Guardalo **seguro** (no en localStorage).
   - `expiresIn: 900` = segundos de vida del access token.
   - `requires2FA: false` = ya no pide 2FA (el secret ya está verificado).

> **Para los próximos pasos**: Usaremos el archivo `manual.http` con la extensión **REST Client** de VS Code, que maneja variables (`@token`, `@refreshToken`) automáticamente. Es mucho más cómodo que curl.

---

## 5. Probar la API con manual.http (REST Client)

### 5.1 Instalar la extensión REST Client (clic por clic)

1. Abrí **VS Code**.
2. Clic en el ícono **Extensiones** (barra lateral izquierda, 4 cuadrados) o `Ctrl+Shift+X`.
3. En la barra de búsqueda escribí: `REST Client`.
4. Buscá la que dice **REST Client** (autor: **Huachao Mao**, ícono azul con flecha blanca).
5. Clic en **Install** (botón azul).
6. Esperá a que diga **Installed**.
7. **Listo**. Ahora los archivos `.http` tienen botones **"Send Request"** encima de cada request.

### 5.2 Abrir manual.http

1. En VS Code: `Archivo` → `Abrir archivo` → `docs/testing/manual.http`.
2. Verás requests listos con variables `@baseUrl`, `@token`, `@refreshToken`, `@adminEmail`, `@adminPass`, `@vendedorEmail`, `@vendedorPass`.

### 5.3 Cómo usar "Send Request" y variables

- Cada request tiene una línea `###` arriba (título).
- Debajo, `POST http://...` o `GET http://...`.
- **Variables** (definidas al principio con `@nombre = valor`):
  - `@baseUrl = http://localhost:8080/api/v1`
  - `@token = ` → se llena **manualmente** después del login (copiá el `accessToken` de la respuesta).
  - `@refreshToken = ` → igual.
- **Botón "Send Request"**: Aparece **encima** de cada `POST`/`GET`. Clic → se abre panel derecho con respuesta.
- **Capturar token**: En el request de **Login**, la respuesta trae `accessToken` y `refreshToken`. La extensión **no los guarda sola**; vos los copiás y pegás en las variables `@token` y `@refreshToken` al principio del archivo.

> **Tip**: Después de cada login, copiá el `accessToken` de la respuesta y pegalo en la línea `@token = ` al principio del archivo. Hacé lo mismo con `refreshToken`.

### 5.4 Requests incluidos en manual.http

| # | Qué prueba | Endpoint | Qué necesitas antes |
|---|------------|----------|---------------------|
| 1 | **Health** | `GET /health` | Nada |
| 2 | **Login admin** | `POST /auth/login` | `@adminEmail`, `@adminPass` |
| 3 | **Verificar 2FA** (primer login) | `POST /auth/2fa/verify` | `@token` (vacío), código de app |
| 4 | **Login admin con 2FA** | `POST /auth/login` | `@adminEmail`, `@adminPass`, `totpCode` |
| 5 | **Refresh token** | `POST /auth/refresh` | `@refreshToken` |
| 6 | **Me (perfil)** | `GET /auth/me` | `@token` |
| 7 | **Crear producto** | `POST /productos` | `@token` (Admin) |
| 8 | **Listar productos** | `GET /productos` | `@token` |
| 9 | **Crear caja** | `POST /cajas` | `@token` |
| 10 | **Abrir arqueo** | `POST /cajas/1/arqueo` | `@token`, caja creada |
| 11 | **Crear venta (efectivo)** | `POST /ventas` | `@token`, producto, caja, arqueo abierto |
| 12 | **Listar ventas** | `GET /ventas` | `@token` |
| 13 | **Estado pagos venta** | `GET /pagos/{ventaId}/estado` | `@token`, venta creada |
| 14 | **Reportes: ventas diarias** | `GET /reportes/ventas-diarias` | `@token` (Contador/Admin) |
| 15 | **Reportes: stock bajo** | `GET /reportes/stock-bajo` | `@token` |
| 16 | **Logout** | `POST /auth/logout` | `@refreshToken` |
| 17 | **Login vendedor sucursal 2** | `POST /auth/login` | `@vendedorEmail`, `@vendedorPass` (seed-dev.sh) |
| 18 | **Listar productos (vendedor s2)** | `GET /productos` | `@token` (vendedor) → **debe ver 0** |
| 19 | **Crear producto (vendedor s2)** | `POST /productos` | `@token` (vendedor) → **403 Forbidden** (ver nota) |

> **Nota sobre request 19**: El rol `Vendedor` tiene permiso `productos.ver` pero **NO** `productos.editar`. Solo `Admin` puede crear productos. Ver `Permissions.cs`.

### 5.5 Flujo sugerido (clic por clic)

1. **Health**: Clic "Send Request" en `GET {{baseUrl}}/../health` (línea ~20). → `200 OK` + `Healthy`.
2. **Login admin**: Clic "Send Request" en `POST {{baseUrl}}/auth/login` (con `@adminEmail` `@adminPass`).
   - Copiá `accessToken` de la respuesta → pegá en `@token = ` al principio.
   - Copiá `refreshToken` → pegá en `@refreshToken = `.
   - Si `requires2FA: true`: copiá `totpSetup.manualEntryKey` → ponelo en Google Authenticator.
3. **2FA verify**: En request `POST {{baseUrl}}/auth/2fa/verify`, cambiá `"code": "123456"` por tu código actual. Clic Send. → `200 OK`.
4. **Login con 2FA**: En request `POST {{baseUrl}}/auth/login` (el de "Login admin con 2FA"), poné tu código en `"totpCode": "123456"`. Clic Send.
   - **Actualizá `@token` y `@refreshToken`** con los nuevos valores.
5. **Me**: Clic Send en `GET {{baseUrl}}/auth/me`. → Ves tu usuario (ID, email, rol, sucursal).
6. **Crear producto**: Clic Send en `POST {{baseUrl}}/productos`. → `201 Created` con el producto.
7. **Listar productos**: Clic Send en `GET {{baseUrl}}/productos`. → Ves tu producto en la lista.
8. **Crear caja**: Clic Send en `POST {{baseUrl}}/cajas`. → `201 Created`.
9. **Abrir arqueo**: Clic Send en `POST {{baseUrl}}/cajas/1/arqueo` (cambia el ID si tu caja no es 1). → `201 Created`.
10. **Crear venta efectivo**: Clic Send en `POST {{baseUrl}}/ventas` (usa el `productoId` y `cajaId` reales). → `201 Created` con la venta.
    - **Importante**: La venta en efectivo **requiere arqueo abierto** (ver `VentasModule.cs` líneas 50-59).
11. **Listar ventas**: Clic Send en `GET {{baseUrl}}/ventas`. → Ves tu venta.
12. **Estado pagos**: Clic Send en `GET {{baseUrl}}/pagos/1/estado` (cambia ID). → Ves totales.
13. **Reportes**: Clic Send en `GET {{baseUrl}}/reportes/ventas-diarias?desde=...&hasta=...`. → Datos.
14. **Logout**: Clic Send en `POST {{baseUrl}}/auth/logout` con `@refreshToken`. → `204 No Content`.
15. **Aislamiento**: Hacé login vendedor (request 17), actualizá `@token`, y probá request 18.

---

## 6. Prueba de aislamiento entre sucursales

### Qué prueba

- Usuario de **sucursal 1** (admin) ve productos de sucursal 1.
- Usuario de **sucursal 2** (vendedor) ve productos de sucursal 2.
- Cada uno ve solo sus datos (RLS de PostgreSQL + query filter EF Core).

### ⚠️ Limitaciones conocidas (bugs actuales)

1. **RLS policy usa `current_setting(..., true)` (transaction-local) pero el interceptor setea con `false` (session-level)**. Esto hace que el RLS **no filtre correctamente** para el rol `ecommerce_app` vía API. Ver `Program.cs` líneas 75-98 y migración `20261212121155_AddCoreEntities.cs` línea 802.
2. **`AppDbContext` constructor espera `currentSucursalId` pero DI no lo provee en producción** (solo en tests). El query filter EF Core usa `_currentSucursalId = 0` siempre. Ver `AppDbContext.cs` línea 10 y `Program.cs` líneas 34-40.
3. Por estos bugs, **el aislamiento vía API no funciona correctamente** en la versión actual. Funciona si consultás directo con `psql` como rol `ecommerce_app` seteando `SET app.current_sucursal = '2'`.

### Paso a paso (workaround: verificación directa en BD)

1. **Creá sucursal 2 + vendedor** (workaround manual porque `seed-dev.sh` tiene timeout con `docker compose run`):
   ```powershell
   # 1. Crear sucursal 2 vía SQL (idempotente)
   $DB_PASS = Get-Content secrets/db_password.txt -Raw
   docker compose exec -T postgres psql -U enlatado -d enlatado -c "DO \$\$ BEGIN IF NOT EXISTS (SELECT 1 FROM \"Sucursales\" WHERE \"Id\" = 2) THEN INSERT INTO \"Sucursales\" (\"Id\", \"EmpresaId\", \"Nombre\", \"PuntoVentaArca\", \"EsPrincipal\", \"Activa\") VALUES (2, 1, 'Sucursal Norte (Dev)', 2, false, true); END IF; END \$\$;"
   
   # 2. Crear vendedor en sucursal 2
   $VEND_PASS = Get-Content secrets/seed_vendedor2_password.txt -Raw
   docker compose exec api sh -c "echo '$VEND_PASS' > /tmp/vend_pass.txt && DB_APP_PASSWORD=\$(cat /run/secrets/db_app_password | tr -d '\n') ConnectionStrings__Ecommerce=\"Host=postgres;Database=enlatado;Username=ecommerce_app;Password=\${DB_APP_PASSWORD}\" USUARIO_EMAIL=vendedor2@demo.local USUARIO_SUCURSAL_ID=2 USUARIO_ROL=Vendedor USUARIO_NOMBRE_COMPLETO='Vendedor Sucursal 2' USUARIO_REQUIERE_2FA=false USUARIO_ACTIVO=true USUARIO_PASSWORD_FILE=/tmp/vend_pass.txt dotnet Api.dll crear-usuario"
   ```

2. **Insertá un producto en sucursal 2** (directo en BD):
   ```powershell
   docker compose exec -T postgres psql -U enlatado -d enlatado -c "INSERT INTO \"Productos\" (\"SucursalId\", \"Codigo\", \"Nombre\", \"PrecioLista\", \"PrecioCosto\", \"StockActual\", \"StockMinimo\", \"Unidad\", \"TieneVariantes\", \"Atributos\", \"Activo\", \"Creado\") VALUES (2, 'PROD-S2-001', 'Producto Sucursal 2', 2000, 1200, 50, 5, 1, false, '{}', true, NOW()) ON CONFLICT (\"SucursalId\", \"Codigo\") DO NOTHING;"
   ```

3. **Verificá aislamiento con rol `ecommerce_app`** (directo en psql):
   ```powershell
   # Como vendedor (sucursal 2) - DEBE ver el producto
   docker compose exec -T postgres psql -U ecommerce_app -d enlatado -c "SET app.current_sucursal = '2'; SELECT \"Id\", \"SucursalId\", \"Codigo\", \"Nombre\" FROM \"Productos\" ORDER BY \"SucursalId\", \"Id\";"
   
   # Como admin (sucursal 1) - NO DEBE ver el producto de sucursal 2
   docker compose exec -T postgres psql -U ecommerce_app -d enlatado -c "SET app.current_sucursal = '1'; SELECT \"Id\", \"SucursalId\", \"Codigo\", \"Nombre\" FROM \"Productos\" ORDER BY \"SucursalId\", \"Id\";"
   ```

4. **Qué deberías ver**:
   - Con `SET app.current_sucursal = '2'`: ves el producto `PROD-S2-001` (SucursalId=2) + los 5 demo de sucursal 1 **NO**.
   - Con `SET app.current_sucursal = '1'`: ves los 5 demo de sucursal 1, **NO** ves `PROD-S2-001`.

> **Esto prueba RLS real**: El rol `ecommerce_app` **NO es superusuario**, **NO bypass RLS**, **NO es owner** de las tablas. El aislamiento funciona a nivel de BD cuando se setea correctamente `app.current_sucursal`.

---

## 7. Ver la base de datos desde PostgreSQL

### Entrar al contenedor postgres

1. **En PowerShell**:
   ```powershell
   docker compose exec postgres psql -U enlatado -d enlatado
   ```
   **Explicación**:
   - `docker compose exec` = corre comando dentro del contenedor `postgres`.
   - `psql -U enlatado -d enlatado` = cliente PostgreSQL, usuario `enlatado` (superusuario), base `enlatado`.
   - Te pide password → pegá el contenido de `secrets/db_password.txt` (click derecho pega en PowerShell).

2. **Qué ves**: Prompt `enlatado=#` → estás adentro.

### 4 consultas SELECT simples (copiá y pegá una por una)

```sql
-- 1. Ver usuarios (qué roles, qué sucursal)
SELECT "Id", "Email", "NombreCompleto", "Rol", "SucursalId", "Activo", "Requiere2FA" FROM "Usuarios" ORDER BY "Id";
```

```sql
-- 2. Ver sucursales
SELECT "Id", "EmpresaId", "Nombre", "PuntoVentaArca", "EsPrincipal", "Activa" FROM "Sucursales" ORDER BY "Id";
```

```sql
-- 3. Ver productos (con sucursal)
SELECT "Id", "SucursalId", "Codigo", "Nombre", "PrecioLista", "StockActual", "Activo" FROM "Productos" ORDER BY "SucursalId", "Id";
```

```sql
-- 4. Ver que ecommerce_app NO es superusuario ni bypass RLS
SELECT rolname, rolsuper, rolbypassrls, rolcreaterole, rolcreatedb FROM pg_roles WHERE rolname = 'ecommerce_app';
```

### Qué deberías ver en la #4

```
  rolname       | rolsuper | rolbypassrls | rolcreaterole | rolcreatedb
----------------+----------+--------------+---------------+-------------
 ecommerce_app  | f        | f            | f             | f
```
- `f` = **false**.
- `rolsuper = f` → **NO es superusuario**.
- `rolbypassrls = f` → **NO saltea RLS** (respeta aislamiento).
- `rolcreaterole = f` → no puede crear roles.
- `rolcreatedb = f` → no puede crear bases de datos.

### Salir de psql

```sql
\q
```

---

## 8. Pagos MercadoPago y ARCA: qué se puede probar sin credenciales reales

### MercadoPago

| Qué | Se puede probar SIN credenciales reales | Qué NO se puede probar (requiere cuenta real) |
|-----|------------------------------------------|-----------------------------------------------|
| **Crear preferencia Checkout Pro** | ✅ Endpoint responde 503 "Servicio no disponible" (config dummy) | ❌ URL real de pago (`init_point`, `sandbox_init_point`) |
| **Generar QR** | ✅ Responde 503 / 501 (Toque no implementado) | ❌ QR real escaneable |
| **Webhook** | ✅ Endpoint existe, valida firma HMAC (podés mandar JSON fake) | ❌ Notificación real de MP (requiere URL pública + secret real) |
| **Reconciliación** | ✅ Lista pagos pendientes (vacío en dev) | ❌ Consulta real a API MP |
| **Estado por venta** | ✅ Devuelve totales de la venta (sin pagos MP reales) | ❌ Monto confirmado por MP |

**Para probar de verdad** necesitas:
1. Cuenta **MercadoPago Developers** (sandbox): https://www.mercadopago.com.ar/developers/
2. `Access Token` de prueba (empieza con `TEST-` o `APP_USR-` en sandbox).
3. `Webhook Secret` para validar firmas.
4. URL pública para webhook (ngrok, Cloudflare Tunnel, o dominio real).
5. Poner en secrets: `mp_access_token.txt`, `mp_webhook_secret.txt`.
6. Agregar secrets al `docker-compose.yml` y variables de entorno en `api`.

### ARCA (ex AFIP) — Facturación electrónica

| Qué | Se puede probar SIN certificado real | Qué NO se puede probar (requiere homologación) |
|-----|--------------------------------------|------------------------------------------------|
| **Endpoints existen** | ✅ `/arca/parametros`, `/arca/ultimo-autorizado`, `/arca/consultar`, `/arca/tipos-iva` | ❌ |
| **Configuración dummy** | ✅ Responde 503 "Certificado no configurado" | ❌ Conexión real a WSAA/WSFEv1 |
| **Estructura request/response** | ✅ Ver OpenAPI (`spec/openapi.yaml` tag ARCA) | ❌ CAE real, PDF real |

**Para probar de verdad** necesitas:
1. **Certificado de homologación ARCA** (antes AFIP):
   - Trámite en https://www.arca.gob.ar/ (ex https://www.afip.gob.ar/).
   - Requiere CUIT de la empresa, Clave Fiscal nivel 3.
   - Generar CSR, firmar con ARCA, descargar `.pfx` + password.
2. **CUIT emisor real** (11 dígitos).
3. **Punto de venta** habilitado (1-9999).
4. Poner en secrets: `arca_cert.pfx` (el `.pfx` real), `arca_cert_password.txt`.
5. Variables de entorno: `ARCA_AMBIENTE=Homologacion`, `ARCA_CUIT_EMISOR=20123456789`, `ARCA_PUNTO_VENTA_DEFAULT=1`.
6. Reiniciar API: `docker compose restart api`.

> **Links oficiales**:
> - ARCA Desarrolladores: https://www.arca.gob.ar/ws/ (Manual del desarrollador WSAA + WSFEv1)
> - MercadoPago Developers: https://www.mercadopago.com.ar/developers/
> - Documentación AFIP WSFEv1 (vigente): https://www.afip.gob.ar/ws/wsfev1/manual_wsfev1.pdf

---

## 9. Correr los tests automáticos

### Qué tests hay

| Proyecto | Qué prueba | Cuántos |
|----------|------------|---------|
| `Ecommerce.Tests` (unitarios) | DTOs, validadores, strategies, webhooks, auth, ARCA fake | 44 |
| `EndpointAuthorizationTests` | Todos los endpoints no públicos tienen `[RequireAuthorization]` | 1 |
| `PostgresIntegrationTests` | RLS real, login/refresh/logout, venta descuenta stock, compra recepción parcial, factura ARCA fake | 6 |
| `CliCommandTests` | CLI crear-admin/crear-usuario (idempotente, hash verificable) | 2 |
| `ArcaTests` | Auditoría ARCA contra docs oficiales (fake client) | 8 |
| `PagosValidationTests` | Webhook firma, idempotencia, strategy selection | 15 |

**Total: 76 tests** (cuando Docker está prendido; 65 en nuestra ejecución porque algunos tests de CLI/ARCA se corren en el mismo assembly).

### Paso a paso

1. **En PowerShell** (terminal de VS Code), en la raíz del repo:
   ```powershell
   dotnet test Ecommerce.sln
   ```
   **Explicación**:
   - `dotnet test` = corre tests de la solución.
   - `Ecommerce.sln` = archivo de solución (encuentra `tests/Ecommerce.Tests/Ecommerce.Tests.csproj`).

2. **Qué deberías ver** (resumen final):
   ```
   Test run for C:\...\Ecommerce.Tests.dll (.NETCoreApp,Version=v11.0)
   Microsoft (R) Test Execution Command Line Tool Version 17.x.x
   ...
   Passed!  - Failed: 0, Passed: 65, Skipped: 0, Total: 65, Duration: 1 m 45 s
   ```
   - **Passed: 65** = todos pasaron (incluye 6 tests de integración con Docker).
   - **Failed: 0** = ningún error.
   - **Skipped: 0** = ninguno saltado (Docker está prendido, así que tests de integración corren).

3. **Si Docker NO está prendido**:
   - Verás `Skipped: 6` (los `PostgresIntegrationTests` se saltan solos con `Xunit.Skip.If(!DockerDisponible)`).
   - `Passed: ~45` (unitarios + auth + ARCA).
   - **No es error**, es esperado.

### Cómo leer el resultado detallado

Cada test muestra:
```
[PASS] Ecommerce.Tests.Auth.AuthSecurityTests.Login_ConClaveIncorrecta_Rechaza
[PASS] Ecommerce.Tests.Integracion.PostgresIntegrationTests.RLS_AislamientoSucursales_UsuarioSucursal1NoVeSucursal2
...
```

- **PASS** = ok.
- **FAIL** = falló (mira el mensaje de error, usualmente `Expected X but was Y`).
- **SKIP** = saltado (razón: "Docker no disponible" o similar).

> **Si falla alguno**: Leé el mensaje. Común: `CompraAceptaRecepcionParcial` fallaba por bug en `ToDictionaryAsync` (ya fixado en fase 5f). Si volvé a ver fallos, revisá `docs/build/LOG.md` fase 6e/6f.

---

## 10. Apagar todo

### Apagar normal (guarda datos)

```powershell
docker compose down
```
**Qué hace**:
- Para y elimina contenedores (`api`, `postgres`, `migrator`).
- **NO borra el volumen `pgdata`** → tus datos (usuarios, productos, ventas) **quedan guardados**.
- La próxima vez que hagas `docker compose up -d`, todo sigue ahí.

### Apagar Y borrar datos (reset total)

```powershell
docker compose down -v
```
**Qué hace**:
- Igual que arriba **MÁS** elimina el volumen `pgdata`.
- **Pierdes TODO**: usuarios, productos, ventas, caja, todo.
- Úsalo solo si querés empezar de cero limpio.

> **Diferencia clave**:
> | Comando | Contenedores | Volumen `pgdata` (datos) |
> |---------|--------------|---------------------------|
> | `docker compose down` | Se borran | **SE CONSERVA** |
> | `docker compose down -v` | Se borran | **SE BORRA** |

---

## 11. Tabla: "Si algo falla"

| # | Síntoma / Error | Causa típica | Qué revisar / hacer |
|---|-----------------|--------------|---------------------|
| 1 | `docker compose up` → `port 8080 already in use` | Otro proceso usa puerto 8080 (otro Docker, IIS, etc.) | `netstat -ano | findstr :8080` → matá el PID (`taskkill /PID <pid> /F`) o cambía puerto en `docker-compose.yml` (`"127.0.0.1:8081:8080"`). |
| 2 | `postgres` no healthy → `pg_isready` falla | Password incorrecto / secret no montado | `docker compose logs postgres` → ¿`db_password.txt` existe en `secrets/`? ¿Coincide con `POSTGRES_PASSWORD_FILE`? |
| 3 | `migrator` exited (1) → `psql: error: connection to server failed` | Postgres no estaba listo / migración falló | `docker compose logs migrator` → ¿Espera `pg_isready`? ¿Existe `docs/build/migracion.sql`? |
| 4 | `api` no healthy → `wget /health` falla | App no arranca / connection string mal | `docker compose logs api` → ¿`ConnectionStrings__Ecommerce` armada por entrypoint? ¿`db_app_password.txt` existe? |
| 5 | `crear-admin.sh` → `api no está healthy` / `Archivo de contraseña no encontrado` | Bug en script: `docker compose exec -e` no pasa bien variables en Git Bash Windows | Usá el **workaround PowerShell** del paso 4.1 (setear `ConnectionStrings__Ecommerce` manualmente). |
| 6 | Login → `401 Credenciales inválidas` | Email/contraseña mal / usuario no existe / 2FA requerido | ¿Usás `@adminEmail` y `@adminPass` exactos? ¿Hiciste `crear-admin.sh`? ¿Si es Admin, mandaste `totpCode`? |
| 7 | Login → `requires2FA: true` pero no tenés app | Primer login de Admin/SuperAdmin | Instalá Google Authenticator, escaneá QR o ingresá `manualEntryKey`. |
| 8 | `POST /ventas` → `409 No hay arqueo abierto` | Intentás vender en efectivo sin abrir arqueo | Abrí arqueo: `POST /cajas/{id}/arqueo` con `efectivoInicial`. Ver `CajaModule.cs` líneas 127-174. |
| 9 | `GET /productos` → array vacío (esperabas datos) | Filtrado por sucursal (RLS) / bugs de query filter | ¿Estás logueado como usuario de esa sucursal? ¿El token tiene claim `sucursal_id` correcto? Ver bugs conocidos en sección 6. |
| 10 | `dotnet test` → `Failed: 6` (PostgresIntegrationTests) | Docker no está corriendo | Encendé Docker Desktop → `docker compose up -d` → reintentá test. |
| 11 | `psql` → `password authentication failed` | Password superusuario mal | Usá `cat secrets/db_password.txt` y pegá **exacto** (sin espacios extra). |
| 12 | `REST Client` → `Send Request` no aparece | Extensión no instalada / archivo no es `.http` | Instalá "REST Client" (Huachao Mao). Archivo debe terminar en `.http`. |
| 13 | `docker compose exec` → `the input device is not a TTY` | PowerShell sin `-T` para stdin | Usá `docker compose exec -T postgres psql ...` (flag `-T` desactiva TTY). |
| 14 | `seed-dev.sh` → timeout / no termina | `docker compose run --rm` lento en Windows | Usá el **workaround SQL directo** del paso 6. |
| 15 | Aislamiento no funciona vía API | Bug: RLS policy usa `current_setting(..., true)` pero interceptor setea `false` | Verificá directo en BD con `SET app.current_sucursal = 'X'` (paso 6). Fix: cambiar policy a `false` o interceptor a `true`. |

---

## Checklist final (marcá a medida que vas)

- [ ] 0. Docker Desktop "Engine running", VS Code abierto en carpeta correcta, terminal lista.
- [ ] 1. `sh scripts/dev-secrets.sh` → secrets generados, `git status` limpio.
- [ ] 2. `docker compose up -d --build` → 3 contenedores healthy (postgres, migrator exited 0, api).
- [ ] 3. `http://localhost:8080/health` → `200 OK` + `Healthy` (texto plano).
- [ ] 4. Workaround admin → admin creado, password guardada, 2FA explicado.
- [ ] 4b. Login admin → `requires2FA: true` → configurar app → `/2fa/verify` → login con 2FA → token JWT.
- [ ] 5. REST Client instalado, `manual.http` abierto, variables `@token`/`@refreshToken` actualizadas.
- [ ] 5b. Flujo completo: producto, caja, arqueo, venta, reportes, logout → todo 200/201.
- [ ] 6. Workaround seed-dev → sucursal 2 + vendedor creados.
- [ ] 6b. Verificá aislamiento **directo en BD** (paso 6) → RLS OK.
- [ ] 7. `docker compose exec postgres psql ...` → 4 SELECTs → `ecommerce_app` no superusuario, no bypass RLS.
- [ ] 8. Entendido: MP/ARCA necesitan credenciales reales para probar de verdad (links oficiales anotados).
- [ ] 9. `dotnet test Ecommerce.sln` → 65 passed (o ~45 passed + 6 skipped si Docker apagado).
- [ ] 10. `docker compose down` (datos guardados) / `docker compose down -v` (reset total).

---

**¡Listo!** Si llegaste acá y todo está en verde, el stack funciona de punta a punta. 🎉

> **Próximos pasos de aprendizaje**: Leé `docs/build/LOG.md` para ver la historia de cada fase, `docs/seguridad/revision.md` para checklist de seguridad, y `spec/openapi.yaml` para la especificación completa de la API.