# ENLATADO.md — Documento técnico para otro asistente de IA

> **Versión**: 1.0 | **Fecha**: 2026-12-14 | **Proyecto**: Ecommerce Enlatado (ASP.NET Core 11 + PostgreSQL 16 + Vanilla JS)
> **Estado**: Verificado contra código real (no copia de especificación). Solo nombres de variables de secretos, nunca valores.

---

## 1. Qué es y sus módulos

**Ecommerce Enlatado** es un sistema de gestión comercial "enlatado" (producto, no consultoría) para locales físicos de Argentina: kioscos, almacenes, indumentaria con variantes talle/color, ferretería. Arquitectura **multi-tenant por sucursal** con Row-Level Security nativo en PostgreSQL.

### Módulos (apps frontend + API backend)

| Módulo | Descripción | Frontend (SPA) | API Endpoints |
|--------|-------------|----------------|---------------|
| **Catálogo web / Tienda** | Catálogo público, carrito, checkout con MercadoPago | `/tienda/` (pwa) | `/api/v1/pedidos/catalogo*`, `/api/v1/pedidos/checkout`, `/api/v1/pedidos/{id}/preferencia-mp` |
| **Caja (POS)** | Ventas táctiles, arqueo, movimientos, cambio de talle, escaneo códigos | `/caja/` (pwa) | `/api/v1/ventas`, `/api/v1/cajas`, `/api/v1/scan/{codigo}`, `/api/v1/cambios-talle` |
| **App del Dueño** | Panel admin: productos, variantes, importación CSV/Excel, ingreso mercadería, conteo físico, alertas, reportes, avisos push | `/dueno/` (pwa) | `/api/v1/productos*`, `/api/v1/compras*`, `/api/v1/reportes*`, `/api/v1/notificaciones*`, `/api/v1/etiquetas` |
| **API (Minimal APIs)** | Backend único: Auth, Stock, Pagos, ARCA, Web Push, Códigos de barras | — | `/api/v1/auth*`, `/api/v1/pagos/webhook`, `/api/v1/arca*`, `/api/v1/stock*` (internos) |

---

## 2. Stack exacto

### .NET / SDK
- **SDK**: .NET 11.0 (proyecto `Api.csproj`: `<TargetFramework>net11.0</TargetFramework>`)
- **Domain**: net8.0 (`Domain.csproj`: `<TargetFramework>net8.0</TargetFramework>`)
- **Data**: net8.0 (`Data.csproj`: `<TargetFramework>net8.0</TargetFramework>`)
- **Sin `global.json`** — usa SDK instalado en la máquina/contenedor.

### Backend
- **ASP.NET Core 11 Minimal APIs** (`MapGroup`, `RequireAuthorization`, `WithOpenApi`)
- **EF Core 8.0.11** + **Npgsql.EntityFrameworkCore.PostgreSQL 8.0.11** + **Npgsql 8.0.6** (paquetes en `Data.csproj`)
- **PostgreSQL 16** (imagen `postgres:16-alpine` en docker-compose)
- **DbContext**: `AppDbContext` en `src/Data/AppDbContext.cs`
- **RLS (Row-Level Security)**: Nativo en PostgreSQL + **Global Query Filters** en EF Core (método `OnModelCreating`, líneas 311-327 `AppDbContext.cs`)
- **Rol BD**: `ecommerce_app` — `NOSUPERUSER`, `NOBYPASSRLS`, `NOCREATEDB`, `NOCREATEROLE`, `LOGIN` (creado en `init-sql/01-roles.sh`)
- **Interceptor de sesión**: `TenantSessionInterceptor` en `Program.cs` líneas 176-202 — ejecuta `SET LOCAL app.current_sucursal = {sucursalId}` al abrir conexión; el claim `sucursal_id` del JWT lo setea `HttpTenantContext` (singleton que lee `IHttpContextAccessor`)

### Frontend (package.json)
```json
{
  "name": "ecommerce-web",
  "version": "1.0.0",
  "type": "module",
  "scripts": {
    "dev": "vite",
    "build": "vite build",
    "preview": "vite preview",
    "test": "vitest run",
    "test:watch": "vitest"
  },
  "dependencies": {
    "jsbarcode": "^3.11.6",
    "@zxing/browser": "^0.1.4",
    "xlsx": "^0.18.5"
  },
  "devDependencies": {
    "vite": "^6.0.0",
    "vitest": "^2.0.0",
    "jsdom": "^25.0.0",
    "@types/node": "^22.0.0"
  },
  "engines": { "node": ">=22.0.0" }
}
```

### Paquetes NuGet clave (Api.csproj)
- `Konscious.Security.Cryptography.Argon2` 1.3.1 (hash contraseñas)
- `Lib.Net.Http.WebPush` 3.0.1 (Web Push VAPID)
- `Microsoft.AspNetCore.Authentication.JwtBearer` 11.0.1
- `MiniExcel` 1.35.0 (importación Excel)
- `Otp.NET` 1.4.1 (TOTP 2FA)

---

## 3. Árbol de carpetas (2-3 niveles)

```
EcommercewebYnetcore/
├── src/
│   ├── Api/                    # Proyecto ASP.NET Core 11 (Minimal APIs)
│   │   ├── Features/           # Módulos por funcionalidad (patrón vertical slice)
│   │   │   ├── Auth/           # Login, refresh, 2FA, change-password
│   │   │   ├── Productos/      # CRUD productos, variantes, ajuste stock, códigos
│   │   │   ├── Caja/           # Cajas, arqueos, movimientos
│   │   │   ├── Ventas/         # Ventas POS, facturación ARCA
│   │   │   ├── Pedidos/        # Checkout online, catálogo público, reservas stock
│   │   │   ├── Compras/        # Proveedores, órdenes de compra, recepción
│   │   │   ├── Clientes/       # Clientes, cuenta corriente
│   │   │   ├── Reportes/       # Ventas diarias, stock valorizado, sin movimiento, stock bajo
│   │   │   ├── Pagos/          # Webhook MercadoPago, procesadores
│   │   │   ├── Arca/           # WSFEv1: emitir, consultar, último autorizado, alícuotas
│   │   │   └── Notificaciones/ # Web Push VAPID, suscripciones
│   │   ├── Services/
│   │   │   ├── Stock/          # StockService (ÚNICA vía de stock), ReservaExpirationService
│   │   │   ├── Pagos/          # MercadoPagoProcesador, MercadoPagoWebhookValidator, Factory
│   │   │   ├── Notificaciones/ # WebPushSender, NotificationService, Queue, BackgroundService
│   │   │   ├── Barcodes/       # BarcodeService (asignar/validar EAN-13, balanza)
│   │   │   └── Arca/           # WsfeV1Client, ArcaBillingService
│   │   ├── Security/           # Permissions.cs, PasswordHasher (Argon2id), JwtTokenService (RS256), TenantMiddleware
│   │   ├── Common/             # Result.cs, ITenantContext, IEndpointModule, BasicValidation, ApiProblemDetails
│   │   ├── Cli/                # CrearAdminCommand, CrearUsuarioCommand
│   │   ├── Program.cs          # Composition root, middleware, static files, SPA fallback, healthchecks
│   │   └── Api.csproj
│   ├── Data/                   # EF Core + PostgreSQL
│   │   ├── Migrations/         # 18 migraciones (InitialCreate → WebPushNotificaciones_p7e)
│   │   ├── AppDbContext.cs     # DbContext, RLS query filters, TenantSessionInterceptor, auditoría
│   │   ├── ICurrentSucursal.cs # Interfaz para obtener SucursalId actual
│   │   ├── AppDbContextFactory.cs
│   │   └── Data.csproj
│   ├── Domain/                 # Entidades puras, sin dependencias externas
│   │   ├── Entities/           # Producto, Variante, Operaciones (Usuario, Venta, Pago, Stock, Reservas, Conteo, CambioTalle, Pedido, SuscripcionPush, etc.)
│   │   └── Services/           # ScaleBarcodeParser, InternalBarcodeGenerator, BarcodeValidator (lógica pura códigos)
│   │   └── Domain.csproj
│   └── Web/                    # Frontend Vanilla JS + Vite (3 SPAs)
│       ├── shared/             # theme.css, marca.json, apply-brand.js, auth.js, api.js
│       ├── tienda/             # SPA catálogo público (index.html, main.js, router.js, pages/, cart.js, etc.)
│       ├── caja/               # SPA POS (index.html, main.js, venta.js, cambio-talle.js)
│       ├── dueno/              # SPA admin (index.html, main.js, router.js, screens/: inicio, productos, importar, ingreso-mercaderia, escanear, conteo-fisico, avisos, reportes)
│       ├── public/             # Assets estáticos por app (manifest, sw.js, logo.svg, icon.svg)
│       ├── package.json
│       ├── vite.config.js
│       └── vitest.config.js
├── tests/
│   └── Ecommerce.Tests/        # xUnit + FluentAssertions (unitarios + integración con Testcontainers)
├── docs/
│   ├── build/                  # LOG.md, PEDIDOS.md, LICENCIAS.md, ESTADO.md, migracion.sql, migracion-idempotent.sql
│   ├── testing/                # TESTING-MANUAL.md, manual.http
│   ├── despliegue/             # on-prem-guide.md, caddy-config.md, backup-restore.md, aws-setup.md
│   ├── seguridad/              # revision.md
│   ├── arquitectura/           # c4-context.mmd, c4-container.mmd, adr-001.md, quality-attributes.md
│   ├── afip/                   # configuracion-segura.md
│   ├── learning/               # RUTA.md, progress.md, changelog.md
│   └── REQUERIMIENTOS.md
├── scripts/                    # dev-secrets.sh, crear-admin.sh, seed-dev.sh, empaquetar.py, orchestrator.py, check_ef_contains.py
├── init-sql/                   # 01-roles.sh (crea rol ecommerce_app con NOBYPASSRLS)
├── secrets/                    # (gitignored) db_password.txt, db_app_password.txt, jwt_private_key.pem, jwt_public_key.pem, arca_cert.pfx, arca_cert_password.txt, vapid_private_key.txt, vapid_public_key.txt, admin_password.txt, mercadopago_*.txt
├── docker-compose.yml          # postgres + migrator + api (secrets montados en /run/secrets/)
├── docker-compose.override.yml # dev: usa imagen local
├── Dockerfile                  # Multi-stage: frontend-build (node:22) → build (dotnet sdk:11) → final (aspnet:11-alpine, non-root)
├── Ecommerce.sln
├── ECOMMERCE-ENLATADO-SPEC.md  # Spec maestra (puede tener cosas no implementadas)
├── CLAUDE.md                   # Instrucciones modo profesor
└── README.md                   # (se actualiza en esta tarea)
```

### Qué hace cada proyecto/carpeta
- **Domain**: Entidades POCO, enums, lógica pura de códigos de barras. Cero dependencias.
- **Data**: `AppDbContext`, migraciones, configuración EF Core, RLS query filters, interceptor de sesión, auditoría automática (`Creado`/`Actualizado`).
- **Api**: Minimal APIs organizadas en `Features/<Modulo>/<Modulo>Module.cs` (patrón `IEndpointModule`), servicios de dominio (`StockService`, `BarcodeService`, `MercadoPagoProcesador`, `WebPushSender`, `ArcaBillingService`), seguridad (JWT RS256, Argon2id, TOTP, policies), CLI commands, middlewares (CSP, static files, tenant).
- **Web**: 3 SPAs Vanilla JS + Vite (hash routing), PWA (service worker, manifest), sistema de temas vía `marca.json` + `theme.css` + `apply-brand.js`.

---

## 4. Modelo de datos: entidades principales y relaciones

### Diagrama ER (Mermaid)

```mermaid
erDiagram
    EMPRESA ||--o{ SUCURSAL : tiene
    EMPRESA ||--o{ USUARIO : emplea
    SUCURSAL ||--o{ USUARIO : asigna
    SUCURSAL ||--o{ PRODUCTO : stock
    SUCURSAL ||--o{ VENTA : registra
    SUCURSAL ||--o{ CAJA : opera
    SUCURSAL ||--o{ CLIENTE : atiende
    SUCURSAL ||--o{ PROVEEDOR : compra
    SUCURSAL ||--o{ COMPRA : recibe
    SUCURSAL ||--o{ MOVIMIENTO_STOCK : registra
    SUCURSAL ||--o{ RESERVA_STOCK : reserva
    SUCURSAL ||--o{ PEDIDO : pedido_online
    SUCURSAL ||--o{ CONTEO_FISICO : conteo
    SUCURSAL ||--o{ CAMBIO_TALLE : cambio
    SUCURSAL ||--o{ SUSCRIPCION_PUSH : push
    SUCURSAL ||--o{ ALERTA : alerta
    SUCURSAL ||--o{ BARCODE_SEQUENCE : secuencia
    PRODUCTO ||--o{ VARIANTE : tiene
    PRODUCTO ||--o{ VENTA_DETALLE : incluye
    PRODUCTO ||--o{ COMPRA_DETALLE : incluye
    VARIANTE ||--o{ VENTA_DETALLE : incluye
    VARIANTE ||--o{ COMPRA_DETALLE : incluye
    VARIANTE ||--o{ MOVIMIENTO_STOCK : afecta
    VARIANTE ||--o{ RESERVA_STOCK : reserva
    VARIANTE ||--o{ CONTEO_FISICO_ITEM : cuenta
    VARIANTE ||--o{ CAMBIO_TALLE : devuelta_vendida
    VENTA ||--o{ VENTA_DETALLE : compone
    VENTA ||--o{ PAGO : paga
    VENTA ||--o{ FACTURA_ARCA : factura
    VENTA ||--o{ PEDIDO : origina
    CAJA ||--o{ MOVIMIENTO_CAJA : registra
    CAJA ||--o{ ARQUEO_CAJA : arquea
    CLIENTE ||--o{ CUENTA_CORRIENTE_MOVIMIENTO : tiene
    CLIENTE ||--o{ VENTA : compra
    CLIENTE ||--o{ PEDIDO : pide
    USUARIO ||--o{ REFRESH_TOKEN : genera
    USUARIO ||--o{ TOTP_SECRET : configura
    USUARIO ||--o{ VENTA : vende
    USUARIO ||--o{ CAMBIO_TALLE : procesa
    USUARIO ||--o{ CONTEO_FISICO : cuenta
    PEDIDO ||--o{ RESERVA_STOCK : tiene
```

### Entidades principales (reales del código)

| Entidad | Archivo | Campos clave | Reglas de negocio |
|---------|---------|--------------|-------------------|
| **Empresa** | `Empresa.cs` | Id, RazonSocial, Cuit (único), Plan (Perpetua/SaaS), Activa | Multi-tenant raíz |
| **Sucursal** | `Sucursal.cs` | Id, EmpresaId, Nombre, PuntoVentaArca (único por empresa), CuitArca, CondicionIva, AmbienteArca, CertificadoArcaSecretRef, ClavePrivadaArcaSecretRef | Punto de venta ARCA por sucursal; config fiscal en BD |
| **Usuario** | `Operaciones.cs` | Id, EmpresaId, SucursalId (nullable = SuperAdmin/Admin empresa), Email (único global), PasswordHash (Argon2id), Rol (SuperAdmin/Admin/Vendedor/Cajero/Contador), Requiere2FA, TotpSecret (1:1) | Email único global (migración `EmailUnicoGlobal`); 2FA obligatorio para Admin/SuperAdmin |
| **Producto** | `Producto.cs` | Id, SucursalId, Codigo (SKU único por sucursal), Nombre, PrecioLista, PrecioCosto, AlicuotaIva (default 21%), StockActual (decimal 18,3), StockMinimo, Unidad (Unidad/Kilogramo/Metro/Litro/Pack/Caja), TieneVariantes, Atributos (jsonb), Activo | **REGLA STOCK (p7a)**: Si `TieneVariantes=false` → stock en `Producto.StockActual`. Si `true` → `Producto.StockActual=0` y stock vive en `Variante.StockActual`. NO se edita a mano: solo vía `StockService`. |
| **Variante** | `Variante.cs` | Id, ProductoId, Sku (único por producto), Nombre (ej: "Talle 42 / Rojo"), Talle, Color, Atributos (jsonb extras), PrecioExtra, StockActual (decimal), StockMinimo, Activa, CodigoBarras (nullable, índice filtrado WHERE NOT NULL) | Unicidad (ProductoId, Talle, Color). Sin SucursalId propio (hereda de Producto). Código de barras único POR SUCURSAL se impone en `BarcodeService.AsignarCodigoAVarianteAsync` (no en índice global). |
| **Venta** | `Operaciones.cs` | Id, SucursalId, ClienteId (nullable), UsuarioId (nullable = venta online), CajaId, Fecha, Subtotal, Descuento, Total, Estado (Pendiente/Confirmada/Cancelada/Devuelta), FacturaArca (1:1) | UsuarioId nullable para ventas online sin vendedor asignado |
| **VentaDetalle** | `Operaciones.cs` | Id, SucursalId, VentaId, ProductoId, VarianteId (nullable), Cantidad (decimal), PrecioUnitario, CostoUnitario, AlicuotaIva, Descuento, Subtotal | Snapshot precios al momento |
| **Pago** | `Operaciones.cs` | Id, SucursalId, VentaId (nullable = pagos tardíos sin stock), Medio (Efectivo/MercadoPago/Toque/Transferencia/TarjetaDebito/TarjetaCredito/Cheque/CuentaCorriente), Monto, ReferenciaExterna, Estado (Pendiente/Aprobado/Rechazado/Devuelto), Metadatos (jsonb) | VentaId nullable para pagos ADevolver |
| **FacturaArca** | `Operaciones.cs` | Id, SucursalId, VentaId (1:1), Cae, VencimientoCae, PuntoVenta, NumeroComprobante, Tipo (FacturaA=1/B=6/C=11/NC...), Estado (Pendiente/Autorizada/Rechazada), XmlRequest, XmlResponse, PdfUrl | WSFEv1: Factura A/B/C, NC A/B/C |
| **Caja** | `Operaciones.cs` | Id, SucursalId, Nombre, Activa | Una arqueo abierto por sucursal a la vez |
| **ArqueoCaja** | `Operaciones.cs` | Id, SucursalId, CajaId, UsuarioId, Apertura, Cierre, EfectivoInicial, EfectivoFinal, EfectivoSistema (calculado), Diferencia, Estado (Abierto/Cerrado/ConDiferencia) | Validación: no se puede abrir si ya hay uno abierto en la sucursal |
| **MovimientoCaja** | `Operaciones.cs` | Id, SucursalId, CajaId, UsuarioId, Tipo (Entrada/Salida/Ajuste/Cierre), Descripcion, MedioPago (nullable), Monto, Fecha | Solo en arqueo abierto |
| **Cliente** | `Operaciones.cs` | Id, SucursalId, Documento, Nombre, Email, Telefono, Direccion, FechaNacimiento, SaldoCuentaCorriente, PuntosFidelidad, Activo | Cuenta corriente simple |
| **Proveedor** | `Operaciones.cs` | Id, SucursalId, Nombre, Cuit, Email, Telefono, Direccion, Activo | |
| **Compra** | `Operaciones.cs` | Id, SucursalId, ProveedorId, Fecha, Total, Estado (Pendiente/Recibida/Facturada/Cancelada) | |
| **CompraDetalle** | `Operaciones.cs` | Id, SucursalId, CompraId, ProductoId, VarianteId, Cantidad, CantidadSolicitada, CantidadRecibida, PrecioUnitario, Subtotal | Recepción parcial: `CantidadSolicitada` vs `CantidadRecibida` |

### Stock nuevo (Fase 7)

| Entidad | Archivo | Descripción |
|---------|---------|-------------|
| **MovimientoStock** | `Operaciones.cs` líneas 237-261 | **Única vía de modificación de stock** (p7a). Tipo: `Venta`, `Ingreso`, `Ajuste`, `Devolucion`, `Cambio`, `ReservaOnline`, `LiberacionReserva`, `ConteoFisico`. Campos: `Cantidad` (+/-), `StockResultante`, `UsuarioId` (nullable = sistema), `Motivo` (obligatorio para Ajuste/ConteoFisico), `Referencia` ("Venta:123", "Compra:456", "Reserva:789"). CHECK constraint `StockResultante >= 0` en BD. |
| **ReservaStock** | `Operaciones.cs` líneas 292-312 | Reserva para pedidos online (p7c). **Opción A**: reserva DESCUENTA `StockActual` vía movimiento `ReservaOnline`. `Estado`: `Activa` (descuenta stock, vence en `VenceUtc`), `Confirmada` (pago OK → movimiento pasa a `Venta`), `Liberada` (vencida/cancelada → movimiento `LiberacionReserva` restaura stock), `Vencida` (BackgroundService la marca). `ReferenciaPago` = payment_id MP para idempotencia. |
| **Alerta** | `Operaciones.cs` líneas 264-276 | Stock negativo, discrepancia, stock bajo mínimo, pago tardío sin stock. `Tipo`, `Mensaje`, `Leida`. |
| **SuscripcionPush** | `Operaciones.cs` líneas 530-548 | Web Push VAPID (p7e). `Endpoint`, `P256dh`, `Auth` (claves base64url). Una por usuario/sucursal. |
| **ConteoFisico** | `Operaciones.cs` líneas 328-350 | Sesión de conteo por sucursal. `Estado`: `Abierta`/`Cerrada`/`Cancelada`. `StockSnapshotJson` (snapshot stock sistema al cerrar). |
| **ConteoFisicoItem** | `Operaciones.cs` líneas 354-371 | Item escaneado. `CantidadContada` (se acumula), `StockSistema` (al momento del escaneo), `Diferencia` computed. Índice único (ConteoFisicoId, ProductoId, VarianteId). |
| **CambioTalle** | `Operaciones.cs` líneas 399-434 | Devolución variante A + venta variante B atómico. `VarianteDevueltaId`, `VarianteVendidaId`, cantidades, precios, `DiferenciaPrecio`, referencias a dos `MovimientoStock` (Devolucion + Venta). |
| **Pedido** | `Operaciones.cs` líneas 449-466 | Pedido online. `Estado`: `Pendiente` (reservas activas), `Confirmado` (venta creada), `Cancelado`, `Devuelto`, `ADevolver` (pago tardío sin stock). `ItemsJson` (serializado), `ReservaStockIds` (lista IDs). |
| **BarcodeSequence** | `Entidad propia` | Secuencias por sucursal para códigos internos (prefijo 2 dígitos + número). `Prefijo` (único por sucursal), `UltimoNumero`. |

---

## 5. Cómo se arma un local nuevo

### Dónde se cambian marca, logo, colores
1. **`src/Web/shared/marca.json`** — Configuración completa: nombre, nombreCorto, logo (svg/alt), colores (primario, secundario, fondo, texto, éxito, advertencia, error), fuente, espaciado, radio, sombra, transicion, breakpoints.
2. **`src/Web/shared/assets/logo.svg`** — Reemplazar por el logo del cliente (SVG recomendado).
3. **`src/Web/shared/theme.css`** — **NO tocar**. Las variables CSS (`--color-primario`, etc.) se sobrescriben en runtime por `apply-brand.js` leyendo `marca.json`.
4. **`src/Web/public/shared/assets/icon.svg`** — Favicon / PWA icon opcional.

> El script `shared/apply-brand.js` se auto-ejecuta al importar en cada entry point (`main.js` de tienda/caja/dueno). Fetch `marca.json`, mapea claves JSON → variables CSS (`BRAND_TO_CSS_MAP`), setea en `document.documentElement.style.setProperty`, actualiza `<title>`, logo `<img data-brand-logo>`, dispara evento `brand:applied`.

### Productos (importación/seed)
- **Importación CSV/Excel**: Endpoint `POST /api/v1/productos/importar` (simular o aplicar). DTO `ImportacionFila` (Producto, Talle, Color, CodigoBarras, Precio, Costo, StockInicial, StockMinimo). Crea producto + variantes + movimiento `Ingreso` de stock inicial.
- **Seed desarrollo**: `scripts/seed-dev.sh` crea sucursal 2 + vendedor + productos demo (ropa con 6 variantes talle/color, mercado, balanza con PLU). EAN-13 válidos con prefijo interno 29.

### Instalación por comercio con varias sucursales
**SÍ**: Arquitectura multi-tenant por sucursal con:
- **Email único global** (tabla `Usuarios`, índice único `Email`, migración `EmailUnicoGlobal`). Un usuario pertenece a UNA empresa y OPCIONALMENTE a una sucursal (Admin empresa tiene `SucursalId=null`).
- **RLS por sucursal**: Todas las tablas `ITenantEntity` tienen `SucursalId` + query filter global en `AppDbContext` + RLS nativo en PostgreSQL (rol `ecommerce_app` con `NOBYPASSRLS`).
- **Punto de venta ARCA por sucursal** (`Sucursal.PuntoVentaArca` único por empresa).
- **Stock aislado**: `Producto.SucursalId`, `Variante` hereda vía `ProductoId`.

### Pasos exactos para un local nuevo
1. Clonar repo / recibir tarball on-prem.
2. `cp .env.example .env` y completar variables (ver sección 11).
3. `./scripts/dev-secrets.sh` (dev) o generar secrets manuales (prod, sección 11).
4. `docker compose up -d --build` → levanta postgres, migrator (aplica `migracion-idempotent.sql`), api.
5. `docker compose exec api dotnet Api.dll crear-admin` (lee password desde `/run/secrets/admin_password`).
6. Login admin → configurar 2FA (obligatorio).
7. En app Dueño (`/dueno/`): crear sucursales, usuarios, productos (importar CSV/Excel o crear manual).
8. Configurar ARCA (certificado .pfx en secrets, `Sucursal.CondicionIva`, `CuitArca`, `AmbienteArca`).
9. Configurar MercadoPago (secrets `mp_access_token`, `mp_webhook_secret`, `MercadoPago__WebhookBaseUrl`).
10. Configurar VAPID (claves en secrets, `Vapid__Subject`).
11. Probar venta en Caja, pedido online, webhook MP, facturación ARCA.

---

## 6. Pantallas de cada app con su archivo, y organización CSS

### App Tienda (`/tienda/`) — Catálogo público + checkout
| Pantalla | Archivo | Descripción |
|----------|---------|-------------|
| Catálogo | `src/Web/tienda/pages/catalogo.js` | Lista productos con variantes, stock, botón "Agregar" |
| Producto | `src/Web/tienda/pages/producto.js` | Detalle con galería, selector variantes, cantidad |
| Carrito | `src/Web/tienda/pages/carrito.js` | localStorage, resumen, botón "Pagar" |
| Checkout | `src/Web/tienda/pages/checkout.js` | Formulario datos cliente, crea pedido + preferencia MP |
| Resultado | `src/Web/tienda/pages/resultado.js` | Éxito/fallo/pendiente con botón volver al catálogo |
| Entry point | `src/Web/tienda/main.js` | Router hash-based, monta páginas en `#app-root`, carga marca |
| Router | `src/Web/tienda/router.js` | `handleRoute(path)` → render page |
| Estilos | `src/Web/tienda/tienda.css` | Componentes tienda (cards, badges, botones, toast) |

### App Caja (`/caja/`) — POS táctil
| Pantalla | Archivo | Descripción |
|----------|---------|-------------|
| Venta | `src/Web/caja/venta.js` | Teclado numérico, escaneo cámara/@zxing, lista items, totales, pagos |
| Cambio de talle | `src/Web/caja/cambio-talle.js` | Seleccionar variante devuelta + variante nueva, muestra diferencia precio |
| Entry point | `src/Web/caja/main.js` | Login → arqueo abierto → monta venta |
| Estilos | `src/Web/caja/caja.css` | POS: botones grandes, teclado, lista items, modal pagos |

### App Dueño (`/dueno/`) — Panel admin
| Pantalla | Archivo | Descripción |
|----------|---------|-------------|
| Inicio | `src/Web/dueno/screens/inicio.js` | Dashboard: ventas hoy, stock bajo, alertas, accesos rápidos |
| Productos | `src/Web/dueno/screens/productos.js` | CRUD productos/variantes, tabla paginada, modal crear/editar |
| Importar | `src/Web/dueno/screens/importar.js` | Drag-drop CSV/Excel, simulación (preview), aplicar |
| Ingreso mercadería | `src/Web/dueno/screens/ingreso-mercaderia.js` | Recepción compras pendientes, actualiza stock |
| Escanear | `src/Web/dueno/screens/escanear.js` | Escáner cámara para códigos, busca producto/variante/balanza |
| Conteo físico | `src/Web/dueno/screens/conteo-fisico.js` | Abrir sesión, escanear items, ver diferencias, aplicar ajustes |
| Avisos | `src/Web/dueno/screens/avisos.js` | Lista alertas stock, marcar leídas, suscripciones push |
| Reportes | `src/Web/dueno/screens/reportes.js` | Ventas diarias, stock valorizado, sin movimiento, stock bajo, exportar Excel |
| Entry point | `src/Web/dueno/main.js` | Auth guard, router, header con usuario/sucursal |
| Router | `src/Web/dueno/router.js` | Hash routing + guards por permisos |
| Estilos | `src/Web/dueno/dueno.css` | Admin: tablas, formularios, modales, badges, sidebar |

### Organización CSS (variables, temas)
- **`src/Web/shared/theme.css`** — **Única fuente de verdad** del sistema de diseño. Define TODAS las variables CSS en `:root` (colores, tipografía, espaciado, radios, sombras, transiciones, breakpoints, z-index).
- **Tema oscuro**: Se activa con `[data-theme="dark"]` en `<html>` o `<body>` (preferencia usuario o toggle). Overrides en `@media (prefers-color-scheme: dark)` para fallback automático.
- **`src/Web/shared/apply-brand.js`** — Lee `marca.json` al cargar, mapea claves → variables CSS (`BRAND_TO_CSS_MAP`), setea en `:root`. **NO editar theme.css para personalizar un local**; editar `marca.json` y `logo.svg`.
- **CSS por app**: `tienda.css`, `caja.css`, `dueno.css` — Solo componentes específicos de cada app. Usan variables del tema (`var(--color-primario)`, `var(--espacio-md)`, etc.).
- **Reset mínimo**: `box-sizing: border-box`, `margin:0`, `padding:0`, `font-family: var(--fuente-familia)`, `focus-visible` para accesibilidad.
- **Utilidades**: `.container`, `.visually-hidden`, `.skip-link`, `.page-enter` (fade-in), scrollbar sutil, `::selection`.

---

## 7. Avisos al dueño: Web Push con VAPID

### Qué es
Notificaciones push nativas del navegador (RFC 8292) **sin servicio externo** (no Firebase, no OneSignal). El backend firma JWTs con clave privada VAPID (ECDSA P-256) y los envía directamente al push service del navegador (FCM, Mozilla Push, etc.).

### Qué los dispara
1. **Stock mínimo cruzado** (`StockService.VerificarYNotificarStockMinimoAsync`) — UNA vez por cruce (caché en memoria `_stockMinimoNotificado` por instancia; en multi-instancia puede duplicar, aceptable).
2. **Pago tardío sin stock** (`ReservaExpirationService` + `StockService`) — Pedido online con pago aprobado que llega después de vencer la reserva y no hay stock → estado `ADevolver` + alerta.
3. **Alertas manuales** (futuro: desde app Dueño).

### Dónde está el código
| Componente | Archivo | Qué hace |
|------------|---------|----------|
| **Entidad** | `src/Domain/Entities/Operaciones.cs` líneas 530-548 | `SuscripcionPush` (Endpoint, P256dh, Auth, UsuarioId, SucursalId) |
| **Config VAPID** | `src/Api/Services/Notificaciones/VapidOptions.cs` | `Subject`, `PublicKeyBase64Url`, `PrivateKeyBytes` (desde `Vapid__PrivateKeyFile`/`PublicKeyFile`) |
| **Sender** | `src/Api/Services/Notificaciones/WebPushSender.cs` | Wrapper `Lib.Net.Http.WebPush.PushServiceClient`. `SendAsync(PushSubscriptionData, payload)` → `PushSendResult` (Success/SubscriptionExpired/TemporaryFailure). Maneja 404/410 → suscripción expirada. |
| **Servicio cola** | `src/Api/Services/Notificaciones/NotificationQueue.cs` | `EnqueueStockMinimoAsync`, `EnqueuePedidoADevolverAsync` → guarda en `Queue<NotificationJob>` |
| **BackgroundService** | `src/Api/Services/Notificaciones/NotificationBackgroundService.cs` | Procesa cola cada 30s, reintenta con backoff exponencial (max 3), borra suscripciones expiradas. |
| **Registro** | `src/Api/Features/Notificaciones/NotificacionesModule.cs` | `POST /suscribir` (guarda suscripción), `GET /vapid-public-key` (devuelve clave pública para cliente), `DELETE /suscribir/{endpoint}` |
| **Frontend** | `src/Web/shared/auth.js` + `src/Web/dueno/screens/avisos.js` | `registerPushSubscription()` llama `/api/v1/notificaciones/suscribir` con claves del navigator.pushManager. |

### Claves VAPID (generación)
```bash
# Privada (base64url, 32 bytes)
openssl ecparam -genkey -name prime256v1 -noout | openssl ec -outform DER | tail -c +8 | head -c 32 | base64 | tr "+/" "-_" | tr -d "=\n"
# Pública (derivada, 65 bytes uncompressed point 0x04+X+Y)
# script dev-secrets.sh lo hace con python/cryptography
```
Se guardan en `secrets/vapid_private_key.txt` y `secrets/vapid_public_key.txt` (montadas como Docker secrets).

---

## 8. Pagos: MercadoPago (Checkout Pro y QR), webhook, verificación, idempotencia

### Procesadores implementados
- **`MercadoPagoProcesador`** (`src/Api/Services/Pagos/MercadoPagoProcesador.cs`) — Implementa `IProcesadorPago`. Soporta:
  - **Checkout Pro** (redirect web): `CrearPreferenciaAsync` → `PreferenciaRequest` con `back_urls` (success/failure/pending) y `notification_url`. Devuelve `init_point` / `sandbox_init_point`.
  - **QR Presencial** (in-store): `CrearOrdenQrAsync` → `QrOrdenRequest` con `external_pos_id` (`pos-{SucursalId}`), `expiration_date`, `total_amount`. Devuelve `qr_data` + `qr_image_base64` (placeholder, en prod usar QRCoder).
- **Factory**: `ProcesadorPagoFactory` resuelve por `MedioPago` enum.
- **Otros procesadores stub**: `EfectivoProcesador`, `TransferenciaProcesador`, `ToqueProcesador` (devuelven 501/pending).

### Webhook (`POST /api/v1/pagos/webhook`)
- **Endpoint**: `PagosModule.MapWebhook` (en `Features/Pagos/PagosModule.cs`).
- **Validación firma HMAC-SHA256**: `MercadoPagoWebhookValidator.ValidarFirma(dataId, x-signature, x-request-id)`.
  - Header `x-signature`: `"ts=1704908010,v1=618c8534..."` (ts en seg o ms, v1 = hex HMAC).
  - Header `x-request-id`: ID del request HTTP.
  - `data.id` viene en **query string** `?data.id=123&type=payment` (si alfanumérico, MP lo firma en minúsculas).
  - **Manifest firmado**: `"id:{dataId};request-id:{x-request-id};ts:{ts};"`.
  - Ventana ±5 min (`MaxTimestampAge`).
  - Comparación **constant-time** (`CryptographicOperations.FixedTimeEquals`).
- **Idempotencia**: `pg_advisory_xact_lock` por `payment_id` en transacción del webhook. Segunda notificación del mismo payment_id → HTTP 200 **sin duplicar** venta/pago/movimiento/stock.
- **Flujo**:
  1. Validar firma → 401 si inválida.
  2. `pg_advisory_xact_lock(payment_id)` → serializa webhooks concurrentes del mismo pago.
  3. Consultar pago a API MP (`GET /v1/payments/{id}`) — **nunca confiar en body del webhook**.
  4. Mapear estado MP → `EstadoPago` (`approved`→`Aprobado`, `rejected`→`Rechazado`, `pending`→`Pendiente`, `refunded`/`chargeback`→`Devuelto`).
  5. Si `Aprobado` y venta pendiente: `StockService.ConfirmarReservaAsync` (reserva→venta), crear `Venta` + `Pago` + `FacturaArca` (si corresponde).
  6. Si `Rechazado`/`Cancelado`: `StockService.LiberarReservaAsync` (restaura stock).

### Consulta a API MP
- `MercadoPagoClient.ConsultarPagoAsync(paymentId)` → `GET /v1/payments/{id}` (doc oficial).
- `MercadoPagoClient.ConsultarPagoPorReferenciaAsync(externalReference)` → `GET /v1/payments/search?external_reference={ref}`.

### Configuración (variables/secrets)
| Variable | Origen | Descripción |
|----------|--------|-------------|
| `MercadoPago__AccessToken` | Secret `mercadopago_access_token.txt` | Access token MP (producción/sandbox) |
| `MercadoPago__WebhookSecret` | Secret `mercadopago_webhook_secret.txt` | Para validar HMAC webhook |
| `MercadoPago__WebhookBaseUrl` | Config/env | URL base pública del webhook (ej: `https://api.midominio.com/api/v1/pagos/webhook`) |

---

## 9. Stock y códigos de barras: todo lo de la fase 7

### Reglas de stock (p7a)
1. **Todo producto vendible tiene al menos una variante "única"**.
   - `TieneVariantes=false` → producto ES su única variante; stock en `Producto.StockActual`.
   - `TieneVariantes=true` → stock útil en `Variante.StockActual`; `Producto.StockActual=0` (no se usa para venta).
2. **NO se permite editar StockActual a mano**: solo cambia vía `StockService.AplicarAsync()` (movimiento `Venta`, `Ingreso`, `Ajuste`, `Devolucion`, `Cambio`, `ReservaOnline`, `LiberacionReserva`, `ConteoFisico`).
3. **Concurrencia**: `ExecuteUpdateAsync` con `WHERE StockActual >= requerido` (atómico, previene race conditions). CHECK constraint `StockActual >= 0` en BD como red final.
4. **MovimientoStock** registra: `Cantidad` (+/-), `StockResultante`, `UsuarioId` (nullable=sistema), `Motivo` (obligatorio Ajuste/ConteoFisico), `Referencia` tipada.
5. **Alertas**: Stock negativo, discrepancia suma movimientos vs real, stock ≤ mínimo (una vez por cruce, caché en memoria).

### Reservas online (p7c) — Opción A
- **Crear reserva** (checkout): `StockService.CrearReservaAsync` → `AplicarAsync(tipo=ReservaOnline, cantidad NEGATIVA)` + `ReservaStock(Estado=Activa, VenceUtc=now+MinutosReserva)`.
- **Confirmar** (webhook MP aprobado): `ConfirmarReservaAsync` → UPDATE atómico `ReservaStock Estado=Activa→Confirmada` + movimiento `ReservaOnline→Venta` (reclasifica, **no descuenta dos veces**).
- **Liberar** (vencida/cancelada/rechazado): `LiberarReservaAsync` → `AplicarAsync(tipo=LiberacionReserva, cantidad POSITIVA)` + `ReservaStock Estado=Activa→Liberada`.
- **BackgroundService**: `ReservaExpirationService` (cada 1 min) → `LiberarReservasVencidasAsync` con `UPDATE ... WHERE Estado='Activa' AND VenceUtc < now RETURNING Id` (atómico multi-instancia).

### Códigos de barras (p7b)
| Tipo | Formato | Validación | Generación |
|------|---------|------------|------------|
| **EAN-13 (fábrica)** | 13 dígitos GS1 | `BarcodeValidator.ValidarEan13(codigo)` → dígito verificador | `AsignarCodigoAVarianteAsync(codigoBarras?)` — valida formato, unicidad por sucursal (consulta `Variante.CodigoBarras` + `Producto.Atributos->>'codigoBarras'`), asigna. |
| **EAN-13 interno (prefijo 2x)** | Prefijo 2 dígitos (20-29) + 10 seq + DV | `BarcodeValidator.ValidarEan13` + prefijo en rango | `BarcodeSequence` por sucursal (`Prefijo` único). `GenerarCodigoInternoAsync(tipoProducto)` → siguiente número de secuencia. |
| **Balanza (PLU + peso)** | EAN-13: `2` + `PPPPP` (PLU 5 díg) + `WWWWW` (peso g *1000) + DV | `ScaleBarcodeParser.Parse(codigo)` → `{ EsBalanza: true, Plu, CantidadKg }` | `InternalBarcodeGenerator.GenerarCodigoBalanza(plu, cantidadKg)` |

- **Escaneo unificado**: `GET /api/v1/scan/{codigo}` → `BarcodeService.EscanearAsync`:
  1. ¿Es código balanza? (prefijo 2 + PLU válido) → devuelve `{ tipo: 'balanza', productoId, varianteId, cantidadKg }`.
  2. Buscar en `Variante.CodigoBarras` (índice filtrado) + `Producto.Atributos->>'codigoBarras'` (SQL raw jsonb `->>`).
  3. 404 si no encontrado en sucursal actual.

### Etiquetas (p7j)
- `GET /api/v1/etiquetas?varianteIds=1,2,3&copias=2` → genera HTML con `JsBarcode` (EAN-13) para impresión térmica. Frontend Dueño (`escanear.js`/`importar.js`) lo usa.

### Conteo físico (p7d)
1. `POST /api/v1/conteos` → abre `ConteoFisico(Estado=Abierta)`, snapshot stock sistema en `StockSnapshotJson`.
2. `POST /api/v1/conteos/{id}/items` → escanea código → `ConteoFisicoItem` (acumula `CantidadContada`, guarda `StockSistema` al momento).
3. `GET /api/v1/conteos/{id}/diferencias` → compara `CantidadContada` vs `StockSistema` (ajustado por ventas durante conteo).
4. `POST /api/v1/conteos/{id}/cerrar` con ajustes (`ConteoFisicoAjuste`: ProductoId, VarianteId, Diferencia, Motivo obligatorio) → `StockService.AplicarAsync(tipo=ConteoFisico/Ajuste)` + `ConteoFisico.Estado=Cerrada`.

### Cambio de talle (p7d)
- `POST /api/v1/cambios-talle` (`CambioTalleRequest`: VarianteDevueltaId, VarianteVendidaId, Cantidad, Observaciones).
- Atómico: `StockService.AplicarAsync(tipo=Cambio, cantidad=+devuelta)` + `StockService.AplicarAsync(tipo=Cambio, cantidad=-vendida)` + crea `CambioTalle` con refs a dos `MovimientoStock` (Devolucion + Venta). `DiferenciaPrecio` = precioVendida - precioDevuelta.

---

## 10. Seguridad: login, 2FA, roles/permisos, hash, sesiones/tokens, RLS, secretos

### Login + 2FA (TOTP)
- **Endpoint**: `POST /api/v1/auth/login` (`AuthModule.Login`).
- **Flow**:
  1. Buscar usuario por email (ignora query filters: `IgnoreQueryFilters()`).
  2. Verificar `PasswordHasher.Verify(password, hash)` (Argon2id).
  3. Si `Rol=Admin/SuperAdmin` O `Requiere2FA=true` Y `TotpSecret.Verificado!=true` → devuelve `requires2FA=true` + `totpSetup` (secret, qrCodeUrl, manualEntryKey).
  4. Si 2FA habilitado y verificado → exige `totpCode` (6 dígitos) → `OtpNet.Totp.VerifyTotp(code, window)`.
  5. Éxito → `JwtTokenService.Create(user, permissions)` + `AuthOperations.Issue` (refresh token opaco, 30d, rotación + revocación familia).
- **Refresh**: `POST /api/v1/auth/refresh` → rota refresh token (revoca anterior, crea nuevo con mismo `JwtId` family). Detecta token revocado → revoca toda la familia (posible robo).
- **Logout**: `POST /api/v1/auth/logout` → revoca refresh token específico.
- **Cambio password**: `POST /api/v1/auth/change-password` → verifica actual + hash nuevo (Argon2id).

### Hash contraseñas: Argon2id
- `PasswordHasher.Hash(password)` → `argon2id` con `m=65536` (64MB), `t=3`, `p=2`, salt 16 bytes, hash 32 bytes. Formato: `$argon2id$v=19$m=65536,t=3,p=2${salt_b64}${hash_b64}`.
- `Verify` parsea parámetros, deriva y compara `CryptographicOperations.FixedTimeEquals`.

### JWT (Access Token)
- **Alg**: RS256 (RSA 3072 bits dev, 4096 prod). Claves en secrets: `jwt_private_key.pem` (firma), `jwt_public_key.pem` (validación).
- **Claims**: `sub` (userId), `email`, `role`, `sucursal_id`, `empresa_id`, `perm[]` (lista de permisos del rol).
- **Expiración**: 15 min (`Jwt__AccessTokenMinutes`).
- **Validación**: `JwtTokenService.ValidationParameters()` → `ValidateIssuer`, `ValidateAudience`, `ValidateLifetime`, `ClockSkew=30s`, `RoleClaimType=ClaimTypes.Role`.

### Refresh Token
- Opaco (base64url): `{family}.{random48}`.
- Guardado en BD: `RefreshToken.TokenHash` (SHA256), `JwtId` (family), `Expira` (30d), `Revocado`, `ReemplazadoPor`.
- Rotación: cada refresh revoca el anterior y crea uno nuevo con mismo `JwtId`.
- Detección robo: si se usa un token revocado → revoca **toda la familia** (todos los tokens con mismo `JwtId`).

### Roles y Permisos (nombres reales de `Permissions.cs`)
```csharp
public enum Permiso {
    Ventas_Crear, Ventas_Leer, Ventas_Anular, Ventas_Facturar,
    Stock_Crear, Stock_Leer, Stock_Actualizar, Stock_Ajustar, Stock_Eliminar,
    Productos_Crear, Productos_Leer, Productos_Actualizar, Productos_Eliminar,
    Variantes_Crear, Variantes_Leer, Variantes_Actualizar, Variantes_Eliminar,
    Clientes_Crear, Clientes_Leer, Clientes_Actualizar, Clientes_Eliminar,
    Cajas_Abrir, Cajas_Cerrar, Cajas_Arquear, Cajas_Ver,
    Pagos_Crear, Pagos_Leer, Pagos_Reconciliar,
    Facturacion_Emitir, Facturacion_Ver, Facturacion_Anular,
    Compras_Crear, Compras_Leer, Compras_Recibir, Compras_Facturar,
    Proveedores_Crear, Proveedores_Leer, Proveedores_Actualizar,
    Usuarios_Crear, Usuarios_Leer, Usuarios_Actualizar, Usuarios_Eliminar,
    Usuarios_Roles,
    Reportes_Ver, Reportes_Exportar,
    Config_Leer, Config_Escribir, Config_Arca, Config_Integraciones
}
```

**Policies por rol** (`Permisos.ForRole`):
| Rol | Permisos |
|-----|----------|
| SuperAdmin | **Todos** (`Enum.GetNames<Permiso>()`) |
| Admin | Todos **menos** `Config_Integraciones` |
| Vendedor | `Ventas_Crear, Ventas_Leer, Ventas_Anular, Ventas_Facturar, Clientes_Leer, Productos_Leer, Pagos_Crear, Pagos_Leer` |
| Cajero | `Ventas_Crear, Ventas_Leer, Ventas_Anular, Ventas_Facturar, Clientes_Leer, Clientes_Crear, Clientes_Actualizar, Cajas_Abrir, Cajas_Cerrar, Cajas_Arquear, Cajas_Ver, Pagos_Crear, Pagos_Leer, Pagos_Reconciliar, Productos_Leer` |
| Contador | `Reportes_Ver, Reportes_Exportar, Facturacion_Emitir, Facturacion_Ver, Facturacion_Anular, Compras_Leer, Pagos_Leer, Pagos_Reconciliar, Clientes_Leer` |

**Policies nombradas** (usadas en `[RequireAuthorization("policy")]`):
- `ventas.crear`, `ventas.anular`, `productos.ver`, `productos.editar`, `stock.actualizar`, `compras.ver`, `compras.editar`, `reportes.ver`, `clientes.ver`, `clientes.editar`, `caja.operar`, `pagos.crear`, `pagos.leer`, `pagos.reconciliar`, `facturacion.emitir`, `facturacion.ver`, `arca.config`, `superadmin`, `admin`.

### RLS (Row-Level Security)
- **Nivel BD**: Rol `ecommerce_app` creado con `NOBYPASSRLS` (`init-sql/01-roles.sh`). Políticas `CREATE POLICY tenant_isolation ON tabla USING (sucursal_id = current_setting('app.current_sucursal')::int)`.
- **Nivel EF Core**: Global Query Filters en `AppDbContext.OnModelCreating` (líneas 311-327) — expresión lambda parametrizada que se evalúa **por request** (usa `Expression.Property(Expression.Constant(this), nameof(CurrentSucursalId))`, NO constante).
- **Interceptor**: `TenantSessionInterceptor` ejecuta `SET LOCAL app.current_sucursal = {sucursalId}` al abrir conexión (claim `sucursal_id` del JWT via `HttpTenantContext`).
- **Verificación**: `SELECT rolsuper, rolbypassrls FROM pg_roles WHERE rolname='ecommerce_app'` → debe devolver `f | f`.

### Dónde van los secretos (solo nombres de variables)
| Secreto | Archivo en `./secrets/` | Variable de entorno / Docker secret | Uso |
|---------|-------------------------|-------------------------------------|-----|
| DB superusuario (enlatado) | `db_password.txt` | `POSTGRES_PASSWORD_FILE` / secret `db_password` | Migrator, init-sql |
| DB rol app (ecommerce_app) | `db_app_password.txt` | `POSTGRES_PASSWORD_FILE` / secret `db_app_password` | API connection string (entrypoint lo lee y arma `ConnectionStrings__Ecommerce`) |
| JWT Private Key | `jwt_private_key.pem` | `Jwt__PrivateKeyPemFile` / secret `jwt_private_key` | Firmar access tokens |
| JWT Public Key | `jwt_public_key.pem` | `Jwt__PublicKeyPemFile` / secret `jwt_public_key` | Validar access tokens |
| ARCA Certificado | `arca_cert.pfx` | `Arca__Certificado__Path` / secret `arca_cert` | WSAA/WSFEv1 |
| ARCA Cert Password | `arca_cert_password.txt` | `Arca__Certificado__PasswordFile` / secret `arca_cert_password` | Abrir .pfx |
| Admin password (seed) | `admin_password.txt` | `ADMIN_PASSWORD_FILE` / secret `admin_password` | CLI `crear-admin` |
| VAPID Private | `vapid_private_key.txt` | `Vapid__PrivateKeyFile` / secret `vapid_private_key` | Firmar JWT Web Push |
| VAPID Public | `vapid_public_key.txt` | `Vapid__PublicKeyFile` / secret `vapid_public_key` | Cliente frontend suscripción |
| MP Access Token | `mercadopago_access_token.txt` | `MercadoPago__AccessToken` (env) / secret opcional | API MP |
| MP Webhook Secret | `mercadopago_webhook_secret.txt` | `MercadoPago__WebhookSecret` (env) / secret `mercadopago_webhook_secret` | Validar firma webhook |

> **NUNCA** commitear `secrets/` (está en `.gitignore`). En prod: generar con `openssl rand -base64 32` (passwords) y `openssl genrsa 4096` (JWT).

---

## 11. Cómo se corre en la PC, tests, publicación, variables de entorno

### Desarrollo local (PC)
```bash
# 1. Prerrequisitos: Docker Desktop, .NET 11 SDK, Node.js 22+
# 2. Generar secrets (una vez)
./scripts/dev-secrets.sh
# 3. Levantar stack
docker compose up -d --build
# 4. Crear admin (lee password desde secret)
docker compose exec api dotnet Api.dll crear-admin
# 5. Seed datos demo (opcional)
./scripts/seed-dev.sh
# 6. Acceder:
#    API: http://localhost:8080/health
#    Tienda: http://localhost:8080/tienda/
#    Caja: http://localhost:8080/caja/
#    Dueño: http://localhost:8080/dueno/
```

### Tests
```bash
# Backend (xUnit + FluentAssertions)
dotnet test Ecommerce.sln
#   156 tests pasan, 8 omitidos (integración notificaciones requieren VAPID real)
#   Integración usan Testcontainers (PostgreSQL real en Docker)

# Frontend (Vitest + jsdom)
npm --prefix src/Web test
#   147 tests pasan
npm --prefix src/Web run build
#   Genera en src/Api/wwwroot/ (servido como static files)
```

### Publicación (Docker)
- **Multi-stage Dockerfile** (raíz): `frontend-build` (node:22) → `build` (dotnet sdk:11) → `final` (aspnet:11-alpine, non-root UID 1000).
- **Imagen final**: `ENTRYPOINT ["/app/docker-entrypoint.sh"]` — lee secrets (`/run/secrets/db_app_password`) y arma `ConnectionStrings__Ecommerce` antes de `dotnet Api.dll`.
- **Healthcheck**: `wget --spider http://localhost:8080/health`.
- **Build**: `docker compose build` o `docker build -t enlatado-api .`.

### On-Prem (guía completa en `docs/despliegue/on-prem-guide.md`)
1. Servidor Linux (Ubuntu 22.04/Debian 12/Rocky 9) + Docker + Docker Compose plugin.
2. Usuario `enlatado` + directorio `/opt/enlatado`.
3. Copiar `docker-compose.yml` (versión on-prem con Caddy), `.env.example` → `.env`, `Caddyfile`, `init-sql/`.
4. Generar secrets manuales en `/opt/enlatado/secrets/` (ver sección 3.5 de la guía).
5. `docker compose up -d --build`.
6. Verificar: `curl -f https://api.tudominio.com/health`, RLS (`select rolsuper, rolbypassrls from pg_roles where rolname='ecommerce_app'` → `f | f`).
7. Crear admin via CLI (lee password desde secret montado).
8. Configurar ARCA, MP, VAPID en secrets + reiniciar API.

### Variables de entorno necesarias (SOLO nombres, de `.env.example` y `docker-compose.yml`)

| Variable | Descripción | Ejemplo |
|----------|-------------|---------|
| `ASPNETCORE_ENVIRONMENT` | Entorno ASP.NET | `Development` / `Production` |
| `APP_VERSION` | Versión para Docker label | `1.0.0-local` |
| `ConnectionStrings__Ecommerce` | **Se arma en entrypoint** leyendo `/run/secrets/db_app_password` | `Host=postgres;Database=enlatado;Username=ecommerce_app;Password=...` |
| `Jwt__Issuer` | Emisor JWT | `enlatado-api` |
| `Jwt__Audience` | Audiencia JWT | `enlatado-clients` |
| `Jwt__AccessTokenMinutes` | Minutos access token | `15` |
| `Jwt__RefreshTokenDays` | Días refresh token | `30` |
| `Jwt__PrivateKeyPemFile` | Ruta private key (secret montado) | `/run/secrets/jwt_private_key` |
| `Jwt__PublicKeyPemFile` | Ruta public key (secret montado) | `/run/secrets/jwt_public_key` |
| `Arca__Ambiente` | `Homologacion` / `Produccion` | `Homologacion` |
| `Arca__CuitEmisor` | CUIT emisor (11 dígitos) | `20000000000` |
| `Arca__Certificado__Path` | Ruta .pfx (secret) | `/run/secrets/arca_cert` |
| `Arca__Certificado__PasswordFile` | Ruta password .pfx (secret) | `/run/secrets/arca_cert_password` |
| `MercadoPago__AccessToken` | Access token MP | `TEST_ACCESS_TOKEN` |
| `MercadoPago__WebhookSecret` | Secret HMAC webhook | `TEST_WEBHOOK_SECRET` |
| `MercadoPago__WebhookBaseUrl` | URL pública webhook | `http://localhost:8080/api/v1/pagos/webhook` |
| `Vapid__Subject` | Contacto VAPID (mailto:) | `mailto:admin@localhost` |
| `Vapid__PrivateKeyFile` | Ruta clave privada VAPID (secret) | `/run/secrets/vapid_private_key` |
| `Vapid__PublicKeyFile` | Ruta clave pública VAPID (secret) | `/run/secrets/vapid_public_key` |
| `Cors__AllowedOrigins` | Orígenes CORS permitidos (prod) | `https://tudominio.com,https://app.tudominio.com` |
| `Logging__LogLevel__Default` | Nivel log default | `Information` |
| `Frontend__BaseUrl` | URL base frontend (para back_urls MP) | `http://localhost:8080` |

---

## 12. Factura electrónica ARCA (ex AFIP): qué hay, qué falta

### Qué hay implementado (WSAA/WSFEv1)
- **WSAA (Autenticación)**: `IWsaaTicketProvider` + `WsaaTicketProvider` (en `Services/Arca/`) — obtiene Ticket (Token+Sign) firmando CMS con certificado .pfx (RSA). Cache en memoria con expiración (Token dura ~12h). **Sin servicio externo**.
- **WSFEv1 (Facturación)**: `WsfeV1Client` (`Services/Arca/WsfeV1Client.cs`) — SOAP client nativo `HttpClient` + `XDocument`. Métodos:
  - `FECompUltimoAutorizado` → próximo número comprobante.
  - `FECAESolicitar` → solicita CAE (Factura A/B/C, NC A/B/C).
  - `FECompConsultar` → consulta estado comprobante.
  - `FEParamGetTiposIva` → alícuotas oficiales.
- **Entidad `FacturaArca`** (`Operaciones.cs`): `Cae`, `VencimientoCae`, `PuntoVenta`, `NumeroComprobante`, `Tipo` (enum `ComprobanteTipo`: FacturaA=1, B=6, C=11, NC A=3, B=8, C=13), `Estado` (Pendiente/Autorizada/Rechazada), `Observaciones`, `XmlRequest`, `XmlResponse`, `PdfUrl`.
- **Config por sucursal** (`Sucursal`): `CuitArca`, `PuntoVentaArca`, `CondicionIva` (string: "RI", "Mono", "Exento", etc.), `AmbienteArca` ("Homologacion"/"Produccion"), `CertificadoArcaSecretRef`, `ClavePrivadaArcaSecretRef` (referencias a secrets).
- **Emisor Monotributista → Factura C** (`ArcaBillingService.ElegirTipo`): usa `Sucursal.CondicionIva`; Mono/Exento → Factura C (11) sin IVA discriminado.
- **Endpoints** (`ArcaModule`):
  - `POST /api/v1/ventas/{id}/facturar` (body: `CondicionIvaReceptor`, `Documento?`) → emite factura.
  - `GET /api/v1/ventas/{id}/factura` → estado factura.
  - `GET /api/v1/arca/ultimo-autorizado?tipo=1` → último número.
  - `GET /api/v1/arca/comprobantes/{tipo}/{numero}` → consulta comprobante.
  - `GET /api/v1/arca/parametros/alicuotas` → alícuotas vigentes.
- **Validación fórmula ARCA**: `ImpTotal = ImpNeto + ImpIVA + ImpTrib + ImpOpEx + ImpTotConc` (tolerancia 0.02).

### Qué falta para producción
| Item | Estado | Detalle |
|------|--------|---------|
| **Certificado ARCA real** | ❌ Falta | `.pfx` emitido por ARCA (ex AFIP) para el CUIT de la empresa. En dev se usa dummy (`scripts/dev-secrets.sh` crea placeholder). |
| **Homologación ARCA** | ❌ Falta | Probar contra `wswhomo.afip.gov.ar` (ambiente homologación) y certificar con ARCA antes de pasar a producción. |
| **PDF factura** | ⚠️ Parcial | `FacturaArca.PdfUrl` existe pero **no hay generador PDF implementado** (pendiente: generar PDF con CAE + QR + datos fiscales, guardar en storage local/S3). |
| **Cola durable de facturación** | ⚠️ Parcial | `FacturaArca` tiene `Estado` y `Observaciones` pero **falta** `FechaSolicitud`, `Intentos`, `ProximaReintent` para reintentos automáticos ante errores transitorios (503, timeout). |
| **Manejo errores específicos** | ⚠️ Parcial | `WsfeV1Client` lanza `HttpRequestException` genérico; falta mapear códigos de error ARCA (ej: 10002 CUIT inexistente, 10003 Punto de venta inválido) para UX clara. |
| **Certificado por sucursal** | ✅ OK | `Sucursal.CertificadoArcaSecretRef` + `ClavePrivadaArcaSecretRef` permiten certificado distinto por sucursal (multi-empresa). |
| **Condición IVA receptor** | ✅ OK | Se pide en request `CondicionIvaReceptor` (enum `CondicionIva`: RI, Mono, Exento, ConsumidorFinal, etc.). |

---

## 13. Qué está terminado, qué falta y errores conocidos

> Fuente verificada: `docs/build/LOG.md` (Fase 7l), `docs/build/PEDIDOS.md`, `docs/build/ESTADO.md`.

### ✅ TERMINADO (Fase 7 completa — E2E verificado en Docker)
- **Stack Docker completo**: postgres 16 + migrator idempotente + api (multi-stage, non-root, healthchecks, CSP headers).
- **Auth**: Login + Argon2id + JWT RS256 (15min) + Refresh Token opaco (30d, rotación) + TOTP 2FA obligatorio Admin/SuperAdmin.
- **RLS multi-tenant**: Rol `ecommerce_app` `NOBYPASSRLS` + query filters EF Core + interceptor sesión (`app.current_sucursal`). Aislamiento verificado entre sucursales.
- **Stock sólido (p7a)**: `StockService` única vía, `ExecuteUpdateAsync` condicional, `MovimientoStock` completo (8 tipos), alertas stock negativo/mínimo/discrepancia.
- **Variantes con Talle/Color/CodigoBarras** (p7a/p7b): columnas explícitas, índices únicos, índice filtrado `CodigoBarras`.
- **Códigos de barras (p7b)**: EAN-13 fábrica + internos (prefijo 29) + balanza (PLU+peso). `BarcodeService` + `BarcodeValidator` + `ScaleBarcodeParser` + `InternalBarcodeGenerator`. Escaneo unificado `/scan/{codigo}`.
- **Reservas online (p7c)**: Opción A (descuenta StockActual). `ReservaStock` con estados, `VenceUtc`, `ReferenciaPago`. `ReservaExpirationService` (BackgroundService cada 1 min) libera vencidas atómicamente multi-instancia.
- **Pedidos online + Webhook MP (p7c/p7j)**: Checkout anónimo → Pedido + Reservas. Webhook valida HMAC-SHA256, consulta API MP por `payment_id`, idempotencia con `pg_advisory_xact_lock`. Confirmar/Liberar reservas.
- **Cambio de talle (p7d)**: Atómico devolución + venta, dos `MovimientoStock` tipo `Cambio`, `DiferenciaPrecio`.
- **Conteo físico (p7d)**: Sesión, items escaneados, snapshot stock, diferencias, ajustes con motivo obligatorio, `MovimientoStock` tipo `ConteoFisico`/`Ajuste`.
- **Importación CSV/Excel (p7d)**: Simular + aplicar, crea productos/variantes + movimiento `Ingreso`.
- **Web Push VAPID (p7e)**: `Lib.Net.Http.WebPush`, suscripciones por usuario/sucursal, cola + BackgroundService reintentos, alertas stock mínimo + pedido ADevolver.
- **Facturación ARCA (WSFEv1)**: WSAA ticket, CAE A/B/C/NC, config por sucursal, monotributista→Factura C.
- **Reportes**: Ventas diarias, stock valorizado, sin movimiento, stock bajo (Admin/Contador: 200; Vendedor: 403).
- **Frontend 3 SPAs PWA**: Tienda (catálogo, carrito, checkout MP), Caja (POS, teclado, escaneo, cambio talle), Dueño (CRUD, importar, ingreso, escanear, conteo, avisos, reportes). Service Workers, manifests, CSP.
- **Tests**: 156 backend (unit + integración Testcontainers) + 147 frontend (Vitest) = **303 verdes**.
- **Verificaciones automáticas**: `dotnet build` 0 errores, `dotnet test` pass, `npm test` pass, `npm run build` pass, `python scripts/check_ef_contains.py` OK.

### ❌ QUÉ FALTA (Pendientes documentados en `PEDIDOS.md` y `LOG.md`)

| Área | Pendiente | Prioridad |
|------|-----------|-----------|
| **CORS configurable** | No implementado (hardcoded en `Program.cs` CSP) | Media |
| **Account lockout** | Por usuario (intentos fallidos) | Media |
| **Error handling por entorno** | ProblemDetails distinto en dev/prod | Media |
| **Rate limiting global + endpoints críticos** | Solo `auth-login` en `AuthModule` | Media |
| **Dependencias transitivas vulnerables** | `Microsoft.Bcl.Cryptography` (GHSA-jhxf-6qff-p2jg), `SQLitePCLRaw.lib.e_sqlite3` (GHSA-2m69-gcr7-jv3q) | Alta (actualizar EF Core Sqlite a 9.x) |
| **Producto: categoría, código barras, PermiteSinStock** | Siguen en `Atributos` JSONB (no campos modelados) | Baja |
| **Tabla de precios por sucursal** | No existe (solo `PrecioLista` filtrado por sucursal) | Baja |
| **Entidad idempotencia** | Header `Idempotency-Key` se ignora; falta infra común (24h TTL) | Media |
| **VentasModule: cajaId explícito** | Elige caja activa automáticamente | Baja |
| **CompraDetalle: vincular recepción/anulación a compra** | Falta `CompraId`/`RecepcionId` o entidad `RecepcionCompra` | Media |
| **Cuenta corriente proveedores** | No existe entidad pagos proveedor | Baja |
| **Compra: observaciones, datos factura proveedor** | Pendiente | Baja |
| **PrecioCosto histórico** | Reportes margen usan costo actual | Baja |
| **Policies `Compras_*` explícitas en roles** | Solo Admin/SuperAdmin por lista completa | Baja |
| **FacturaArca: `FechaSolicitud`, `Intentos`** | Para cola durable | Media |
| **CORS, rate limiting, lockout** | Pendientes desde fase 5 | Media |

### ⚠️ ERRORES CONOCIDOS (no bloquean)
1. **Deserialización `esBalanza`**: `Atributos` JSONB con `esBalanza: true` (boolean) rompe `GET /productos` al mapear a `Dictionary<string,string>`. Afecta listado productos. Endpoints `scan`, `etiquetas`, `catalogo` funcionan bien. (Documentado en `LOG.md` fase 6g, ítem 257).
2. **VAPID en dev**: Claves dummy vacías → endpoint `/vapid-public-key` devuelve 503. En prod requiere claves reales generadas con `openssl ecparam`.
3. **ARCA/MP dummy**: Sin credenciales reales, endpoints devuelven 503/501. Guía incluye links oficiales para configuración real.
4. **RLS sin `FORCE ROW LEVEL SECURITY`**: Migración usa `ENABLE` no `FORCE`; riesgo si owner/superusuario accede. Documentado en `docs/seguridad/revision.md` y `PEDIDOS.md` ítem 20. Rol `ecommerce_app` NO es owner → RLS se aplica actualmente.

---

## 14. Dónde conviene agregar funciones nuevas (y qué NO tocar)

### Patrón para nuevo módulo: `Features/<Modulo>/`
```
src/Api/Features/<Modulo>/
├── <Modulo>Module.cs      # Implementa IEndpointModule, Map(IEndpointRouteBuilder)
├── <Modulo>Request.cs     # DTOs record (request/response)
└── <Modulo>Service.cs     # (opcional) Lógica de dominio pura, inyectable
```
- Registra endpoints con `RequireAuthorization("policy.nombre")`.
- Usa `ITenantContext` para `SucursalId` (nunca leer claim manual).
- Usa `StockService` para **cualquier** modificación de stock.
- Usa `BarcodeService` para códigos de barras.
- Usa `ArcaBillingService` para facturación.
- Usa `NotificationService` para avisos push.

### Qué NO tocar (guardias del sistema)
| Qué | Por qué | Dónde está |
|-----|---------|------------|
| **Migraciones ya aplicadas** | Rompen historial, requieren `dotnet ef migrations remove` + nueva migración correcta | `src/Data/Migrations/` |
| **`StockService` como única vía de stock** | Garantiza atomicidad, auditoría, alertas, concurrencia. NO hacer `ExecuteUpdateAsync` directo sobre `StockActual` en módulos. | `src/Api/Services/Stock/StockService.cs` |
| **Filtros de tenant enraizados en `DbContext`** | Global Query Filters + RLS nativo. NO quitar `IgnoreQueryFilters()` salvo casos puntuales (webhook, background service) y SIEMPRE con `tenant.SucursalId` explícito. | `AppDbContext.OnModelCreating` líneas 311-327 |
| **`TenantSessionInterceptor`** | Setea `app.current_sucursal` en BD por request. NO cambiar a constante o scoped incorrecto. | `Program.cs` líneas 176-202 |
| **`HttpTenantContext` (Singleton)** | Lee `IHttpContextAccessor` ambiente; NO hacerlo Scoped (capturaría primer scope). | `Program.cs` líneas 22-30 |
| **`PasswordHasher` (Argon2id)** | Parámetros fijos (`m=65536,t=3,p=2`). NO cambiar sin migración de hashes existentes. | `src/Api/Security/PasswordHasher.cs` |
| **`JwtTokenService` (RS256 + claves RSA)** | Claves en secrets. NO hardcodear ni usar HS256. | `src/Api/Security/JwtTokenService.cs` |
| **`Permissions.cs` enum + `ForRole`** | Fuente única de verdad para autorización. Agregar permisos nuevos al enum y actualizar `ForRole`. | `src/Api/Security/Permissions.cs` |
| **`BarcodeService.AsignarCodigoAVarianteAsync`** | Único lugar que impone unicidad código de barras POR SUCURSAL. | `src/Api/Services/Barcodes/BarcodeService.cs` |
| **`ReservaStock` idempotencia webhook** | `pg_advisory_xact_lock` por `payment_id` + claim atómico `Estado=Activa→Confirmada/Liberada`. NO duplicar lógica. | `StockService.ConfirmarReservaAsync` / `LiberarReservaAsync` |
| **RLS nativo `NOBYPASSRLS`** | Rol `ecommerce_app` creado en `init-sql/01-roles.sh`. NO dar `BYPASSRLS` ni `SUPERUSER`. | `init-sql/01-roles.sh` |

---

## 15. Licencias de las librerías

> Verificado contra `docs/build/LICENCIAS.md` + `dotnet list package` + `package-lock.json` reales.

### Backend (.NET) — Todas permisivas (MIT / Apache-2.0)
| Paquete | Versión | Licencia | Proyecto |
|---------|---------|----------|----------|
| Microsoft.AspNetCore.App | 11.0.x | MIT | Api |
| Microsoft.EntityFrameworkCore | 8.0.11 | MIT | Data |
| Microsoft.EntityFrameworkCore.Design | 8.0.11 | MIT | Data, Api |
| Npgsql.EntityFrameworkCore.PostgreSQL | 8.0.11 | MIT | Data |
| Npgsql | 8.0.6 | MIT | Data |
| Microsoft.AspNetCore.Authentication.JwtBearer | 11.0.1 | MIT | Api |
| System.IdentityModel.Tokens.Jwt | 8.x | MIT | Api |
| Konscious.Security.Cryptography.Argon2 | 1.3.1 | MIT | Api |
| Lib.Net.Http.WebPush | 3.0.1 | MIT | Api |
| MiniExcel | 1.35.0 | MIT | Api |
| Otp.NET | 1.4.1 | MIT | Api |
| Testcontainers | 4.x | MIT | Tests |
| xunit | 2.9.x | Apache-2.0 | Tests |
| xunit.runner.visualstudio | 2.9.x | Apache-2.0 | Tests |
| Microsoft.NET.Test.Sdk | 17.x | MIT | Tests |
| FluentAssertions | 7.x | Apache-2.0 | Tests |
| Microsoft.EntityFrameworkCore.Sqlite | 9.x | MIT | Tests |

**Dependencias transitivas con vulnerabilidades conocidas** (documentadas en `LICENCIAS.md`):
- `Microsoft.Bcl.Cryptography` 10.0.2 (MIT) — GHSA-jhxf-6qff-p2jg (High). Transitiva de `System.Security.Cryptography.Pkcs` (built-in .NET 11). Pendiente migración a built-in.
- `SQLitePCLRaw.lib.e_sqlite3` 2.1.6 (MIT) — GHSA-2m69-gcr7-jv3q (High). Solo en tests (`Microsoft.EntityFrameworkCore.Sqlite`). Pendiente actualizar EF Core Sqlite a 9.x.

### Frontend (npm) — Todas permisivas
| Paquete | Versión | Licencia |
|---------|---------|----------|
| vite | 6.x | MIT |
| vitest | 2.x | MIT |
| jsdom | 25.x | MIT |
| @types/node | 22.x | MIT |
| jsbarcode | 3.11.x | MIT |
| @zxing/browser | 0.1.x | Apache-2.0 |
| xlsx | 0.18.x | Apache-2.0 |

### Infraestructura
| Herramienta | Licencia |
|-------------|----------|
| Docker | Apache-2.0 |
| PostgreSQL 16 | PostgreSQL License (permisiva) |
| Caddy | Apache-2.0 |

**Política**: NO se permiten dependencias copyleft (GPL, LGPL, AGPL) ni comerciales/duales (QuestPDF, EPPlus comercial). Verificar con `dotnet list package --include-transitive` y `npm ls --prod` antes de agregar.

---

## 16. Lista de lo que va dentro del zip (entrega código fuente para desarrollo/personalización)

> Coordinado con `scripts/empaquetar.py`. Criterio: **todo lo necesario para correr, testear, personalizar y publicar** el ecommerce (código fuente completo, no solo build de producción).

### Contenido del ZIP `enlatado-v1.zip`

| Archivo/Carpeta | Origen | Descripción |
|-----------------|--------|-------------|
| `src/` | Raíz | Código fuente completo: Domain, Data (con Migrations), Api, Web (3 SPAs Vanilla JS + Vite) — **sin** bin/, obj/, node_modules/, wwwroot/ generados |
| `tests/` | Raíz | Tests unitarios e integración (xUnit + Vitest) — **sin** bin/, obj/ |
| `scripts/` | Raíz | Utilidades: `dev-secrets.sh`, `crear-admin.sh`, `seed-dev.sh`, `check_ef_contains.py`, `empaquetar.py` |
| `Dockerfile` | Raíz | Multi-stage: frontend-build → build (SDK) → final (ASP.NET runtime, non-root) |
| `docker-compose.yml` | Raíz | Orquesta postgres + migrator + api (dev + base prod) |
| `docker-compose.override.yml` | Raíz | Override para desarrollo local |
| `docker-entrypoint.sh` | Raíz | Lee secrets y arma connection string antes de iniciar app |
| `init-sql/` | Raíz | `01-roles.sh` (crea rol `ecommerce_app` con `NOBYPASSRLS`) |
| `.dockerignore` | Raíz | Excluye bin, obj, node_modules, secrets, .git, etc. |
| `.gitignore` | Raíz | Excluye bin, obj, node_modules, secrets, .env, logs, dist, etc. |
| `.github/workflows/` | Raíz | CI/CD pipeline (build, test, security scan, docker build, deploy) |
| `Ecommerce.sln` | Raíz | Solución .NET completa |
| `global.json` / `Directory.*.props` | Raíz | Configuración .NET (si existen) |
| `spec/openapi.yaml` | Raíz | Especificación OpenAPI 3.1 de la API |
| `docs/despliegue/` | `docs/` | Guías: on-prem-guide.md, caddy-config.md, backup-restore.md, aws-setup.md |
| `docs/seguridad/revision.md` | `docs/` | Auditoría seguridad (RLS, secrets, JWT, 2FA, CSP, OWASP) |
| `docs/arquitectura/` | `docs/` | C4 context/container, ADR, quality-attributes |
| `docs/testing/` | `docs/` | TESTING-MANUAL.md, manual.http |
| `docs/afip/configuracion-segura.md` | `docs/` | Configuración segura certificado ARCA |
| `docs/REQUERIMIENTOS.md` | `docs/` | Requerimientos funcionales |
| `ENLATADO.md` | Raíz | Documento técnico exhaustivo para otro asistente IA |
| `README.md` | Raíz | Resumen rápido + link a ENLATADO.md |
| `.env.example` | Raíz | **Solo nombres** de variables de entorno (sin valores) |

### Qué NO va en el zip (excluido explícitamente)
- `secrets/` (nunca; cliente genera los suyos en servidor).
- `.git/` (historial git).
- `src/Web/node_modules/`, `src/Api/wwwroot/` (artefactos generados).
- `logs/`, `dist/`, `*.zip`, `*.tar.gz`.
- `docs/learning/`, `docs/build/` (logs de orquestación: ESTADO, BRIEF, LOG, PEDIDOS, PROGRESO, RESUMEN, LICENCIAS, ARCA-AUDITORIA, migracion.sql).
- `ECOMMERCE-ENLATADO-SPEC.md` (documento de planificación personal, puede tener cosas no implementadas).
- `CLAUDE.md`, `RTK.md`, `claude.md` (instrucciones modo profesor).
- `scripts/learn_*.py`, `.agentes/`, `learning_state.json` (ruta de aprendizaje).
- `bin/`, `obj/`, `.vs/`, `.vscode/`, `.idea/`, `*.user`, `*.suo` (artefactos IDE/build).
- `*.env`, `*.env.*` (excepto `.env.example`), `appsettings.*.json` (excepto plantillas), `*.pfx`, `*.pem`, `*.key`, `*.crt` (secrets/certificados).
- `*.db`, `*.sqlite`, `*.dump`, `*.sql.gz` (bases de datos/dumps).
- `fotos/`, imágenes grandes no esenciales.

### `scripts/empaquetar.py` (criterio automático implementado)
```python
# Pseudocriterio del script (ver scripts/empaquetar.py para código real):
INCLUIR_PATTERNS = [
    "src/Domain/**/*.cs", "src/Domain/*.csproj",
    "src/Data/**/*.cs", "src/Data/*.cs", "src/Data/*.csproj", "src/Data/Migrations/**/*.cs",
    "src/Api/**/*.cs", "src/Api/*.csproj", "src/Api/Program.cs", "src/Api/appsettings*.json",
    "src/Web/**/*.js", "src/Web/**/*.css", "src/Web/**/*.html", "src/Web/**/*.json", "src/Web/**/*.svg",
    "src/Web/package.json", "src/Web/package-lock.json", "src/Web/vite.config.js", "src/Web/vitest.config.js", "src/Web/vitest.setup.js",
    "tests/Ecommerce.Tests/**/*.cs", "tests/Ecommerce.Tests/*.csproj", "tests/scripts/**/*.py",
    "scripts/dev-secrets.sh", "scripts/crear-admin.sh", "scripts/seed-dev.sh", "scripts/check_ef_contains.py", "scripts/empaquetar.py",
    "Dockerfile", "docker-compose.yml", "docker-compose.override.yml", "docker-entrypoint.sh", "init-sql/**/*",
    ".dockerignore", ".gitignore", ".github/workflows/**/*",
    "Ecommerce.sln", "global.json", "Directory.Build.props", "Directory.Build.targets", "Directory.Packages.props",
    "spec/openapi.yaml",
    "docs/despliegue/**/*.md", "docs/seguridad/**/*.md", "docs/arquitectura/**/*.md", "docs/arquitectura/**/*.mmd",
    "docs/testing/**/*.md", "docs/afip/**/*.md", "docs/REQUERIMIENTOS.md",
    "ENLATADO.md", "README.md", ".env.example",
]

EXCLUDE_PATTERNS = [
    "**/bin/**", "**/obj/**", "**/node_modules/**", "**/wwwroot/**",
    "**/.vs/**", "**/.vscode/**", "**/.idea/**", "**/*.user", "**/*.suo",
    ".git/**", "secrets/**", "*.env", "*.env.*", "!/.env.example",
    "**/appsettings.Development.json", "**/appsettings.Production.json", "**/appsettings.Local.json",
    "**/*.pfx", "**/*.pem", "**/*.key", "**/*.crt", "**/*.cer",
    "**/*.db", "**/*.sqlite", "**/*.sqlite3", "**/*.dump", "**/*.sql.gz",
    "logs/**", "**/*.log", "dist/**", "*.zip", "*.tar.gz", "*.tgz",
    "docs/learning/**", "learning_state.json", ".agentes/**", "scripts/learn_*.py",
    "CLAUDE.md", "claude.md", "RTK.md", "ECOMMERCE-ENLATADO-SPEC.md",
    "docs/build/ESTADO.md", "docs/build/BRIEF.md", "docs/build/LOG.md", "docs/build/PEDIDOS.md",
    "docs/build/PROGRESO.md", "docs/build/RESUMEN-FINAL.md", "docs/build/LICENCIAS.md",
    "docs/build/migracion.sql", "docs/build/migracion-idempotent.sql", "docs/build/ARCA-AUDITORIA.md",
    "**/*.bak", "**/*~", "**/fotos/**", "**/images/**/*.jpg", "**/images/**/*.jpeg", "**/images/**/*.png", "**/images/**/*.webp", "**/images/**/*.avif",
]

# Escáner de secretos: patrones + excepciones justificadas por archivo:línea
# Verificación post-zip: dotnet build, dotnet test, npm ci/test/build en carpeta temporal
```

---

> **Fin de ENLATADO.md** — Documento vivo. Actualizar tras cada fase completada.
> Para dudas: leer `docs/build/LOG.md` (historial verificado), `docs/build/PEDIDOS.md` (pendientes), `docs/despliegue/on-prem-guide.md` (operación).