# Atributos de calidad (ISO/IEC 25010) y Tech Radar — Ecommerce Enlatado

Definidos desde la spec (sección 1.4) y el ADR-001. Cada atributo tiene escenario medible: si no se puede medir, no es un requisito, es un deseo.

## Escenarios de calidad

| Característica ISO 25010 | Escenario | Medida objetivo | Decisión que lo sostiene |
|---|---|---|---|
| Eficiencia de desempeño | Vendedor registra una venta POS con 5 ítems y pago mixto | <200 ms p95 local, <500 ms p95 cloud | EF Core con índices compuestos, paginación, sin chat en el hot path |
| Eficiencia de desempeño | Listado de 10.000 productos en tablet gama baja | Primera pantalla <2 s, bundle JS <50 KB gzip aprox. | Vanilla JS + Vite, lazy load de 3D/video con IntersectionObserver |
| Fiabilidad | ARCA no responde al facturar (timeout 30 s) | La venta queda confirmada; factura pendiente con reintento exponencial y aviso | Puerto ARCA en Infrastructure + Polly (circuit breaker) |
| Fiabilidad | Caída de proceso durante un arqueo | Sin ventas duplicadas ni stock negativo | Transacciones PostgreSQL e idempotencia en facturación y webhooks |
| Seguridad | Usuario de sucursal A pide GET /productos con id de la sucursal B | 0 filas ajenas por API y por SQL directo | Global Query Filter + RLS con SET LOCAL por request |
| Seguridad | Login robado de un Admin | Bloqueado sin TOTP; access token vence en 15 min | Argon2id, JWT RS256 con rotación de refresh hash, TOTP RFC 6238 |
| Seguridad | Ataque de inyección en búsqueda del POS | Sin ejecución de SQL: todo parametrizado | EF Core LINQ / FromSqlInterpolated, nunca concatenación |
| Mantenibilidad | Tomás cambia el cálculo de vuelto sin tocar HTTP ni BD | Test unitario en Application/Domain sin levantar la API | Monolito en capas, Result<T>, handlers finitos en Minimal APIs |
| Mantenibilidad | Se agrega un campo a Producto | Compila el refactor o avisa la migración faltante | EF Core Code-First, una migración por feature |
| Portabilidad | Mismo producto pasa de SaaS a la PC del cliente | Funciona con docker compose sin cambiar código | Docker multi-stage non-root, PostgreSQL estándar, secretos por entorno |
| Usabilidad | Cajero con guantes opera el POS | Targets táctiles >=48-60 px, teclado numérico propio, funciona con teclado físico | Componente POSKeyboard accesible, PWA mobile-first |
| Compatibilidad | Cliente abre la PWA en Chrome Android y Safari iOS | Instalable, video/3D con fallback a imagen | Estándares web, poster y preload metadata en media |
| Adecuación funcional | Cierre de caja con diferencia de efectivo | Muestra diferencia y motivo, queda auditado | ArqueoCaja + audit log append-only |

## Trade-offs centrales (resumen)

- Rendimiento vs aislamiento: RLS + SET LOCAL cuesta una llamada extra por transacción y complica el pooling, a cambio de aislamiento real entre sucursales en base compartida barata.
- Flexibilidad vs integridad: JSONB absorbe talles/colores/specs por rubro sin migración por cliente, pero lo que reporta dinero se mantiene tipado e indexado.
- Costo vs robustez hoy: EC2/RDS t3.micro alcanza para el MVP gratis, con techo conocido de CPU/memoria; la salida es agrandar instancia o mover la API, no reescribir.
- Velocidad de desarrollo vs deuda frontend: Vanilla evita lock-in y bundle pesado, pero routing/estado/accesibilidad van a mano con tests propios.

## Tech Radar

Adopt:
- ASP.NET Core Minimal APIs + OpenAPI nativo
- EF Core Code-First con migraciones
- PostgreSQL 16 (RLS, JSONB)
- Vanilla JS ES Modules + Vite + PWA
- Docker + Caddy, GitHub Actions, GHCR

Trial (probar en un módulo, no en todo):
- Native AOT de .NET (verificar que EF Core, ARCA SOAP y reflexión no lo rompan antes de adoptarlo)
- pgvector para búsqueda semántica de productos (v2)
- Web Push con VAPID (RFC 8292) para alertas de stock bajo

Assess:
- Extraer Reportes a un proceso separado si las consultas analíticas compiten con el POS
- Offline-first con cola local y resolución de conflictos (post-MVP explícito en la spec)
- MediatR para domain events, solo si los eventos propios no alcanzan

Hold (evitar en v1):
- Microservicios y orquestadores Kubernetes
- Frameworks frontend con runtime pesado para el POS
- SQL concatenado, autenticación propia sin estándar (JWT/TOTP ya elegidos), secretos en el repo

## Riesgos de arquitectura abiertos

- RISK-ARCH-001: contexto de tenant mal seteado con pooling → fuga entre sucursales o datos invisibles. Test cross-tenant obligatorio.
- RISK-ARCH-002: versión .NET duplicada en spec (8 en el contexto de la tarea, 11 en la spec maestra) → fijar una sola antes del scaffolding.
- RISK-ARCH-003: techo de la t3.micro con EF Core + reportes → medir memoria en el primer deploy y paginar/agregar en SQL.
- RISK-ARCH-004: ARCA (ex AFIP) como dependencia externa sin SLA → la venta nunca espera a ARCA; reintento y estado pendiente visibles.

## Para validar comprensión (modo profesor)

1. Si mañana se apaga RLS en PostgreSQL pero queda el Global Query Filter de EF, ¿qué queda protegido y qué se pierde?
2. ¿Por qué el tenant se lee del claim del JWT y no de un header X-Sucursal-Id que mande el frontend?
