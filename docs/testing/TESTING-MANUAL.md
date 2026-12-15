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
3. `Terminal` → `New Terminal` (o `Ctrl + ñ` / `Ctrl + \``).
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
- Claves VAPID para Web Push (fase 7)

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
   → Generando MercadoPago Access Token (sandbox dummy): .../secrets/mercadopago_access_token.txt
     ✓ Creado
   → Generando MercadoPago Webhook Secret (HMAC-SHA256): .../secrets/mercadopago_webhook_secret.txt
     ✓ Creado
   → Generando Clave privada VAPID (ECDSA P-256, base64url): .../secrets/vapid_private_key.txt
     ✓ Creado
   → Generando Clave pública VAPID: .../secrets/vapid_public_key.txt
     ✓ Creada

   === Secrets generados ===
   total 40
   -rw------- 1 usuario 197121  44 dic 13 10:00 arca_cert_password.txt
   -rw------- 1 usuario 197121  45 dic 13 10:00 arca_cert.pfx
   -rw------- 1 usuario 197121 451 dic 13 10:00 db_app_password.txt
   -rw------- 1 usuario 197121  44 dic 13 10:00 db_password.txt
   -rw------- 1 usuario 197121 1675 dic 13 10:00 jwt_private_key.pem
   -rw-r--r-- 1 usuario 197121  451 dic 13 10:00 jwt_public_key.pem
   -rw------- 1 usuario 197121  44 dic 13 10:00 mercadopago_access_token.txt
   -rw------- 1 usuario 197121  44 dic 13 10:00 mercadopago_webhook_secret.txt
   -rw------- 1 usuario 197121  88 dic 13 10:00 vapid_private_key.txt
   -rw-r--r-- 1 usuario 197121  88 dic 13 10:00 vapid_public_key.txt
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
- `scripts/seed-dev.sh` → Crea sucursal 2 + usuario vendedor en sucursal 2 (para probar aislamiento) + productos de ejemplo (ropa, mercado, balanza con EAN-13/PLU válidos).

### 4.1 Crear el admin (sucursal 1)

1. **En Git Bash** (o PowerShell con `sh -c`), ejecutá:
   ```bash
   sh scripts/crear-admin.sh
   ```
   **Explicación**:
   - El script verifica que `api` esté healthy.
   - Genera `secrets/admin_password.txt` si no existe.
   - Corre `docker compose run --rm api crear-admin` (contenedor efímero, se borra solo al terminar).

2. **Qué deberías ver**:
   ```
   === Crear Admin - Configuración ===
     Email:           admin@demo.local
     Sucursal ID:     1
     Nombre completo: Administrador
     Password file:   .../secrets/admin_password.txt

   === Verificando servicios Docker ===
   ✓ Servicio api está healthy

   === Ejecutando crear-admin en contenedor api (run --rm) ===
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

   === ÉXITO ===
   Usuario admin creado/verificado:
     Email: admin@demo.local
     Contraseña guardada en: .../secrets/admin_password.txt (secret Docker: admin_password)

   IMPORTANTE: La contraseña NO se muestra por seguridad.
   Para verla: cat .../secrets/admin_password.txt
   ```

3. **Guardá la contraseña** (la vas a necesitar para login):
   ```bash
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
   > **OJO**: El header `Authorization: Bearer ` va **vacío** (el login anterior no dio token). El endpoint `/2fa/verify` usa la sesión interna del primer login. **En la práctica real**, el flow 2FA setup se hace **logueado** (con token del usuario común). Para Admin primer login, el endpoint `/2fa/verify` **requiere autorización** (ver `AuthModule.cs` línea 30: `RequireAuthorization()`). Por eso en el manual.http usamos el flujo completo con variables.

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

### 4.3 Crear datos de desarrollo (sucursal 2 + vendedor + productos)

Para probar aislamiento y funcionalidades de fase 7 (scan, etiquetas, balanza, pedidos online), necesitamos datos de ejemplo.

1. **En Git Bash**, ejecutá:
   ```bash
   sh scripts/seed-dev.sh
   ```
   **Qué hace**:
   - Verifica que `api` y `postgres` estén healthy.
   - Genera `secrets/seed_vendedor2_password.txt` si no existe.
   - Crea **sucursal 2** vía SQL directo (idempotente).
   - Crea **productos de ejemplo** en ambas sucursales:
     - **Ropa**: Camisa (6 variantes talle/color, stock 2-15), Pantalón (6 variantes, stock 1-10) — EAN-13 válidos con prefijo interno 29
     - **Mercado**: Leche 1L (stock 25/50), Pan Lactal (stock 15/30) — EAN-13 válidos
     - **Balanza**: Manzanas Rojas (PLU 1234, stock 50/100 kg) — Código balanza EAN-13 válido 2001234015004
   - Crea **usuario vendedor** en sucursal 2 vía CLI `crear-usuario` (rol `Vendedor`, sin 2FA).

2. **Qué deberías ver al final**:
   ```
   === SEED DEV COMPLETADO ===
   Sucursal 2: Sucursal Norte (Dev) (PuntoVenta: 2)
   Vendedor:   vendedor2@demo.local (Sucursal 2, Rol: Vendedor)
   Password:   guardada en .../secrets/seed_vendedor2_password.txt

   Para probar aislamiento:
     1. Login vendedor sucursal 2:
        curl -X POST http://localhost:8080/api/v1/auth/login \
          -H 'Content-Type: application/json' \
          -d '{"email":"vendedor2@demo.local","password":"<password_del_archivo>"}'
     2. Con ese token, GET /api/v1/productos → debería ver SOLO productos de sucursal 2
     3. Login admin (sucursal 1) → GET /api/v1/productos → ve productos de sucursal 1
   ```

3. **Guardá la contraseña del vendedor**:
   ```bash
   cat secrets/seed_vendedor2_password.txt
   ```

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

### 5.4 Flujo sugerido (clic por clic)

1. **Health**: Clic "Send Request" en `GET {{baseUrl}}/../health` (línea ~30). → `200 OK` + `Healthy`.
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
    - **Importante**: La venta en efectivo **requiere arqueo abierto** (ver `CajaModule.cs` líneas 127-174).
11. **Listar ventas**: Clic Send en `GET {{baseUrl}}/ventas`. → Ves tu venta.
12. **Estado pagos**: Clic Send en `GET {{baseUrl}}/pagos/1/estado` (cambia ID). → Ves totales.
13. **Reportes**: Clic Send en `GET {{baseUrl}}/reportes/ventas-diarias?desde=...&hasta=...`. → Datos.
14. **Logout**: Clic Send en `POST {{baseUrl}}/auth/logout` con `@refreshToken`. → `204 No Content`.
15. **Aislamiento**: Hacé login vendedor (request 19), actualizá `@token`, y probá request 20.

---

## 6. Prueba de aislamiento entre sucursales

### Qué prueba

- Usuario de **sucursal 1** (admin) ve productos de sucursal 1.
- Usuario de **sucursal 2** (vendedor) ve productos de sucursal 2.
- Cada uno ve solo sus datos (RLS de PostgreSQL + query filter EF Core — **ya funciona correctamente desde fase 6k**).

### Paso a paso

1. **Login admin** (ya lo hiciste en paso 5). Verificá que `@token` tenga el token del admin.
2. **Listar productos como admin**:
   - Clic Send en `GET {{baseUrl}}/productos` (request 8).
   - Deberías ver los productos de sucursal 1: Camisa, Pantalón, Leche, Pan, Manzanas (5 productos base + variantes).
3. **Login vendedor sucursal 2**:
   - Clic Send en request 19 (`POST {{baseUrl}}/auth/login` con `@vendedorEmail` `@vendedorPass`).
   - Copiá el `accessToken` de la respuesta → pegá en `@token = ` al principio del archivo.
4. **Listar productos como vendedor**:
   - Clic Send en request 20 (`GET {{baseUrl}}/productos`).
   - **DEBE VER SOLO productos de sucursal 2**: Camisa (variantes con stock 5,8,3,6,4,2), Pantalón (4,5,2,3,4,1), Leche 25, Pan 15, Manzanas 50kg.
   - **NO ve** los productos de sucursal 1.
5. **Volver a admin y verificar**:
   - Login admin de nuevo (request 4, con 2FA), actualizá `@token`.
   - Clic Send en `GET {{baseUrl}}/productos`.
   - Ves productos de sucursal 1, **NO** los de sucursal 2.

> **Esto prueba RLS real**: El rol `ecommerce_app` **NO es superusuario**, **NO bypass RLS**, **NO es owner** de las tablas. El aislamiento funciona a nivel de BD + query filter EF Core (arreglado en fase 6k).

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
| **Generar QR** | ✅ Responde 503 / 501 (no implementado en dummy) | ❌ QR real escaneable |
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
| `Ecommerce.Tests` (unitarios) | DTOs, validadores, strategies, webhooks, auth, ARCA fake | ~70 |
| `EndpointAuthorizationTests` | Todos los endpoints no públicos tienen `RequireAuthorization` | 1 |
| `PostgresIntegrationTests` | RLS real, login/refresh/logout, venta descuenta stock, compra recepción parcial, factura ARCA fake | 6 |
| `CliCommandTests` | CLI crear-admin/crear-usuario (idempotente, hash verificable) | 2 |
| `ArcaTests` | Auditoría ARCA contra docs oficiales (fake client) | 8 |
| `PagosValidationTests` | Webhook firma, idempotencia, strategy selection | 15 |
| `StockIntegrationTests` | 6 reglas de negocio de stock con PostgreSQL real (fase 7a) | 9 |

**Total: ~156 tests** (cuando Docker está prendido).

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
   Passed!  - Failed: 0, Passed: 156, Skipped: 8, Total: 164, Duration: 1 m 45 s
   ```
   - **Passed: 156** = todos pasaron (incluye 6 tests de integración con Docker + 9 stock).
   - **Failed: 0** = ningún error.
   - **Skipped: 8** = tests de integración que requieren Docker y se saltan si no está (o ya corrieron).

3. **Si Docker NO está prendido**:
   - Verás `Skipped: 14` (los `PostgresIntegrationTests` + `StockIntegrationTests` se saltan solos con `Xunit.Skip.If(!DockerDisponible)`).
   - `Passed: ~140` (unitarios + auth + ARCA + CLI).
   - **No es error**, es esperado.

### Cómo leer el resultado detallado

Cada test muestra:
```
[PASS] Ecommerce.Tests.Auth.AuthSecurityTests.Login_ConClaveIncorrecta_Rechaza
[PASS] Ecommerce.Tests.Integracion.PostgresIntegrationTests.RLS_AislamientoSucursales_UsuarioSucursal1NoVeSucursal2
[PASS] Ecommerce.Tests.Integracion.StockIntegrationTests.Venta_DescuentaStock_CreaMovimiento
...
```

- **PASS** = ok.
- **FAIL** = falló (mira el mensaje de error, usualmente `Expected X but was Y`).
- **SKIP** = saltado (razón: "Docker no disponible" o similar).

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
| 1 | `docker compose up` → `port 8080 already in use` | Otro proceso usa puerto 8080 (otro Docker, IIS, etc.) | `netstat -ano | findstr :8080` → matá el PID (`taskkill /PID <pid> /F`) o cambias puerto en `docker-compose.yml` (`"127.0.0.1:8081:8080"`). |
| 2 | `postgres` no healthy → `pg_isready` falla | Password incorrecto / secret no montado | `docker compose logs postgres` → ¿`db_password.txt` existe en `secrets/`? ¿Coincide con `POSTGRES_PASSWORD_FILE`? |
| 3 | `migrator` exited (1) → `psql: error: connection to server failed` | Postgres no estaba listo / migración falló | `docker compose logs migrator` → ¿Espera `pg_isready`? ¿Existe `docs/build/migracion.sql`? |
| 4 | `api` no healthy → `wget /health` falla | App no arranca / connection string mal | `docker compose logs api` → ¿`ConnectionStrings__Ecommerce` armada por entrypoint? ¿`db_app_password.txt` existe? |
| 5 | `crear-admin.sh` → `api no está healthy` | Docker no arrancó bien | `docker compose ps` → verificá que api diga healthy. Si no, `docker compose logs api`. |
| 6 | Login → `401 Credenciales inválidas` | Email/contraseña mal / usuario no existe / 2FA requerido | ¿Usás `@adminEmail` y `@adminPass` exactos? ¿Hiciste `crear-admin.sh`? ¿Si es Admin, mandaste `totpCode`? |
| 7 | Login → `requires2FA: true` pero no tenés app | Primer login de Admin/SuperAdmin | Instalá Google Authenticator, escaneá QR o ingresá `manualEntryKey`. |
| 8 | `POST /ventas` → `409 No hay arqueo abierto` | Intentás vender en efectivo sin abrir arqueo | Abrí arqueo: `POST /cajas/{id}/arqueo` con `efectivoInicial`. Ver `CajaModule.cs` líneas 127-174. |
| 9 | `GET /productos` → array vacío (esperabas datos) | Filtrado por sucursal (RLS) / usuario en sucursal sin productos | ¿Estás logueado como usuario de esa sucursal? ¿El token tiene claim `sucursal_id` correcto? |
| 10 | `dotnet test` → `Failed: 6` (PostgresIntegrationTests) | Docker no está corriendo | Encendé Docker Desktop → `docker compose up -d` → reintentá test. |
| 11 | `psql` → `password authentication failed` | Password superusuario mal | Usá `cat secrets/db_password.txt` y pegá **exacto** (sin espacios extra). |
| 12 | `REST Client` → `Send Request` no aparece | Extensión no instalada / archivo no es `.http` | Instalá "REST Client" (Huachao Mao). Archivo debe terminar en `.http`. |
| 13 | `docker compose exec` → `the input device is not a TTY` | PowerShell sin `-T` para stdin | Usá `docker compose exec -T postgres psql ...` (flag `-T` desactiva TTY). |
| 14 | `seed-dev.sh` → timeout / no termina | `docker compose run --rm` lento en Windows | Verificá que `api` esté healthy antes. El script usa `run --rm` que termina solo. |
| 15 | Webhook MP → `401 Unauthorized` | Firma HMAC inválida / secret no coincide | Verificá `mercadopago_webhook_secret.txt` en secrets y que el body JSON sea exacto. |

---

## Checklist final (marcá a medida que vas)

- [ ] 0. Docker Desktop "Engine running", VS Code abierto en carpeta correcta, terminal lista.
- [ ] 1. `sh scripts/dev-secrets.sh` → secrets generados, `git status` limpio.
- [ ] 2. `docker compose up -d --build` → 3 contenedores healthy (postgres, migrator exited 0, api).
- [ ] 3. `http://localhost:8080/health` → `200 OK` + `Healthy` (texto plano).
- [ ] 4. `sh scripts/crear-admin.sh` → admin creado, password guardada, 2FA explicado.
- [ ] 4b. Login admin → `requires2FA: true` → configurar app → `/2fa/verify` → login con 2FA → token JWT.
- [ ] 4c. `sh scripts/seed-dev.sh` → sucursal 2 + vendedor + productos de ejemplo creados.
- [ ] 5. REST Client instalado, `manual.http` abierto, variables `@token`/`@refreshToken` actualizadas.
- [ ] 5b. Flujo completo: producto, caja, arqueo, venta, reportes, logout → todo 200/201.
- [ ] 6. Login vendedor sucursal 2 → ve SOLO productos sucursal 2. Login admin → ve SOLO sucursal 1.
- [ ] 7. `docker compose exec postgres psql ...` → 4 SELECTs → `ecommerce_app` no superusuario, no bypass RLS.
- [ ] 8. Entendido: MP/ARCA necesitan credenciales reales para probar de verdad (links oficiales anotados).
- [ ] 9. `dotnet test Ecommerce.sln` → 156 passed (o ~140 passed + 14 skipped si Docker apagado).
- [ ] 10. `docker compose down` (datos guardados) / `docker compose down -v` (reset total).
- [ ] **NUEVO Fase 7**: Probá endpoints de fase 7 (ver `manual.http` actualizado):
  - [ ] Scan códigos: `GET /api/v1/scan/2901000000015` (EAN variante) → 200
  - [ ] Scan balanza: `GET /api/v1/scan/2001234015004` → 200 con `cantidadKg=1.5`
  - [ ] Etiquetas: `GET /api/v1/etiquetas?varianteIds=1,2&copias=2` → 200
  - [ ] Pedido online: `POST /api/v1/pedidos/checkout` → reserva 15 min
  - [ ] Cambio talle: `POST /api/v1/cambios-talle` → devuelve stock
  - [ ] Conteo físico: `POST /api/v1/productos/ajuste-stock` con motivo
  - [ ] Push: `GET /api/v1/notificaciones/vapid-public-key` → 200
  - [ ] Reportes nuevos: `/reportes/mas-vendidos`, `/reportes/stock-valorizado`, `/reportes/sin-movimiento`

---

**¡Listo!** Si llegaste acá y todo está en verde, el stack funciona de punta a punta. 🎉

> **Próximos pasos de aprendizaje**: Leé `docs/build/LOG.md` para ver la historia de cada fase, `docs/seguridad/revision.md` para checklist de seguridad, y `spec/openapi.yaml` para la especificación completa de la API.