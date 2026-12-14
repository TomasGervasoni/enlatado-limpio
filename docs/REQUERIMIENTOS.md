> **⚠️ DEPRECADO / NO USAR — Ver `ECOMMERCE-ENLATADO-SPEC.md`**
>
> Este documento describe una **tienda online de aprendizaje** (MVC + Razor + SQL Server), distinta al proyecto principal.
>
> **Proyecto activo:** `ECOMMERCE-ENLATADO-SPEC.md` → PWA + Minimal APIs + PostgreSQL + ARCA + multi-tenant.
>
> ---
>
> **Versión:** 0.1 (borrador para validar)
> **Fecha:** 2026-12-11
> **Estado:** **Archivado** — Solo queda como referencia de cómo se escribe un doc de requerimientos. No guía el desarrollo actual.

# Documento de Requerimientos — Ecommerce (ASP.NET Core)

> **Versión:** 0.1 (borrador para validar)
> **Fecha:** 2026-12-11
> **Estado:** Borrador. Todo lo marcado como **Supuesto** lo tenés que confirmar o corregir vos.

---

## 0. Cómo leer este documento

Este documento es el "plano" del proyecto **antes** de escribir código. Sirve para:

1. Ponerte de acuerdo con vos mismo sobre **qué** vas a construir (no **cómo** todavía).
2. Tener una lista ordenada para avanzar de a poco, aprendiendo un tema por vez.
3. Mostrar en tu portfolio que sabés planificar, no solo programar.

Si algún término no te suena (RF, RNF, MoSCoW, MVP, criterio de aceptación), saltá primero al **Glosario** (sección 13).

### Estado actual del proyecto (lo que vi)

Revisé la carpeta `EcommercewebYnetcore` y hoy tiene **un solo archivo**: `claude.md` (las instrucciones de "modo profesor").

- No hay solución .NET (`.sln`) ni proyectos (`.csproj`).
- No hay HTML, CSS, JS ni scripts SQL.
- **No es todavía un repositorio git.**

O sea: arrancamos de cero. Todo lo que sigue es una **propuesta**, no una descripción de algo que ya exista.

---

## 1. Visión y objetivo

### Visión
Una tienda online simple pero completa, donde un visitante puede ver productos, armar un carrito, registrarse, comprar (con pago **simulado**) y seguir sus pedidos; y un administrador puede gestionar productos, stock y pedidos.

### Objetivos
| # | Objetivo | Cómo sé que lo cumplí |
|---|----------|------------------------|
| O1 | **Aprender** HTML, CSS, JS, C# (ASP.NET Core) y SQL de punta a punta | Puedo explicar cada parte del proyecto sin mirar ayuda |
| O2 | Tener una **pieza de portfolio** presentable | Deploy accesible por link + README claro + código ordenado |
| O3 | Aplicar **buenas prácticas de seguridad** básicas | Checklist de la sección 10 cumplido |
| O4 | Practicar trabajo **incremental** | Cada fase del roadmap termina con algo que funciona |

### Lo que este proyecto NO busca
- No es una tienda para vender de verdad (al menos no en esta etapa).
- No busca competir con Shopify / Tiendanube: busca que **entiendas** cómo funciona algo así por dentro.

> **Supuesto S-01:** el proyecto es solo para aprender y mostrar; no va a procesar pagos ni datos reales de clientes.

---

## 2. Alcance

### 2.1 Entra en el MVP (primera versión usable)
- Catálogo de productos con categorías.
- Detalle de producto.
- Búsqueda por texto y filtro por categoría y rango de precio.
- Carrito de compras.
- Registro, login y logout de clientes.
- Checkout con **pago simulado** (sin pasarela real).
- Historial de pedidos del cliente.
- Panel admin: ABM (alta/baja/modificación) de productos y categorías, ver y cambiar estado de pedidos.
- Diseño responsive (celular, tablet, escritorio).

### 2.2 Queda para después (post-MVP)
- Integración con pasarela real en **modo sandbox/pruebas** (ej. Mercado Pago o Stripe).
- Reseñas y puntuaciones de productos.
- Lista de deseos (wishlist).
- Cupones de descuento.
- Envío de emails (confirmación de pedido, recuperar contraseña).
- Recuperar contraseña.
- Paginación avanzada / ordenamiento múltiple.
- Imágenes múltiples por producto.
- Dashboard admin con métricas (ventas por mes, productos más vendidos).
- Tests automatizados más completos y CI (GitHub Actions).

### 2.3 Explícitamente afuera
- Pagos reales con plata real.
- Facturación electrónica (ARCA u otros organismos).
- Multi-vendedor (marketplace).
- Multi-idioma y multi-moneda.
- App móvil nativa.
- Cálculo de envío real con integración a correos.
- Login con redes sociales (Google, Facebook) — se puede sumar mucho después.

> **Supuesto S-02:** la tienda vende productos **físicos** de **una sola tienda** (no marketplace).

---

## 3. Actores / roles

| Rol | Quién es | Qué puede hacer (resumen) |
|-----|----------|---------------------------|
| **Visitante** | Cualquiera que entra sin loguearse | Ver catálogo, buscar, filtrar, ver detalle, agregar al carrito, registrarse |
| **Cliente** | Usuario registrado y logueado | Todo lo del visitante + checkout, ver sus pedidos, editar su perfil |
| **Admin** | Dueño/a de la tienda | Gestionar productos, categorías, stock y pedidos. **No** compra con esta cuenta |
| **Sistema** (actor técnico) | La propia app | Descuenta stock, calcula totales, guarda pedidos |

> **Supuesto S-03:** hay un solo nivel de admin (no hay "vendedor", "soporte", etc.). El primer admin se crea con un *seed* (datos iniciales) cuya contraseña **no** va en el código (ver sección 10).

---

## 4. Requerimientos funcionales (RF)

**Prioridad MoSCoW:** **M** = Must (sí o sí), **S** = Should (debería), **C** = Could (estaría bueno), **W** = Won't (no por ahora).

### 4.1 Catálogo

| ID | Requerimiento | Prioridad | Criterios de aceptación |
|----|---------------|-----------|-------------------------|
| RF-01 | Listar productos activos | M | - Se ven nombre, precio, imagen y categoría.<br>- Productos inactivos o eliminados **no** aparecen.<br>- Si no hay productos, se muestra un mensaje "No hay productos". |
| RF-02 | Ver detalle de producto | M | - Muestra nombre, descripción, precio, stock disponible e imagen.<br>- Si el ID no existe, devuelve página 404 amigable. |
| RF-03 | Navegar por categoría | M | - Al elegir una categoría, solo se ven productos de esa categoría. |
| RF-04 | Paginación del listado | S | - Máximo N productos por página (ej. 12).<br>- Se puede ir a la página siguiente/anterior. |
| RF-05 | Indicar "sin stock" | S | - Si stock = 0, se muestra "Sin stock" y el botón de agregar al carrito está deshabilitado. |

### 4.2 Búsqueda y filtros

| ID | Requerimiento | Prioridad | Criterios de aceptación |
|----|---------------|-----------|-------------------------|
| RF-06 | Buscar por texto | M | - Busca en nombre (y opcionalmente descripción).<br>- No distingue mayúsculas/minúsculas.<br>- Búsqueda vacía muestra todo el catálogo.<br>- Caracteres raros (`'`, `"`, `;`, `--`) **no rompen** nada (ver SQL injection). |
| RF-07 | Filtrar por rango de precio | S | - Se ingresa mínimo y/o máximo.<br>- Si mínimo > máximo, se muestra un error de validación. |
| RF-08 | Ordenar resultados | S | - Por precio (asc/desc) y por más nuevos. |
| RF-09 | Combinar búsqueda + filtros | C | - Texto + categoría + precio funcionan juntos y quedan en la URL (se puede compartir el link). |

### 4.3 Carrito

| ID | Requerimiento | Prioridad | Criterios de aceptación |
|----|---------------|-----------|-------------------------|
| RF-10 | Agregar producto al carrito | M | - Se puede elegir cantidad.<br>- No se puede agregar más que el stock disponible.<br>- Se ve un aviso de "Agregado". |
| RF-11 | Ver carrito | M | - Lista de ítems con cantidad, precio unitario, subtotal por ítem y total.<br>- El total lo calcula el **servidor**, no se confía en el que manda el navegador. |
| RF-12 | Modificar cantidad / quitar ítem | M | - Cantidad mínima 1; cantidad 0 = quitar.<br>- El total se actualiza. |
| RF-13 | Carrito de visitante | S | - Un visitante puede armar carrito sin loguearse (ej. guardado en el navegador o en sesión). |
| RF-14 | Unir carrito al loguearse | C | - Si el visitante tenía carrito y se loguea, los ítems pasan a su cuenta. |
| RF-15 | Contador de ítems en el header | S | - El ícono del carrito muestra la cantidad de ítems. |

### 4.4 Registro / login / perfil

| ID | Requerimiento | Prioridad | Criterios de aceptación |
|----|---------------|-----------|-------------------------|
| RF-16 | Registrarse | M | - Email único y válido, contraseña con reglas mínimas (largo ≥ 8, etc.).<br>- La contraseña se guarda **hasheada**, nunca en texto plano.<br>- Si el email ya existe, mensaje claro (sin revelar datos de más). |
| RF-17 | Iniciar sesión | M | - Con email + contraseña.<br>- Si falla, mensaje genérico "Email o contraseña incorrectos" (no decir cuál de los dos). |
| RF-18 | Cerrar sesión | M | - Al cerrar sesión ya no se puede entrar a páginas de cliente. |
| RF-19 | Ver / editar perfil | S | - Nombre, teléfono, dirección de envío. |
| RF-20 | Bloqueo por intentos fallidos | S | - Después de X intentos fallidos, la cuenta se bloquea unos minutos. |
| RF-21 | Recuperar contraseña por email | C | - Link con token que vence. (Post-MVP, necesita servicio de email.) |

### 4.5 Checkout

| ID | Requerimiento | Prioridad | Criterios de aceptación |
|----|---------------|-----------|-------------------------|
| RF-22 | Iniciar checkout | M | - Solo clientes logueados. Si no está logueado, se lo manda a login y después vuelve al checkout.<br>- Carrito vacío no puede hacer checkout. |
| RF-23 | Cargar datos de envío | M | - Nombre, dirección, ciudad, código postal, teléfono. Todos validados en servidor. |
| RF-24 | Revisar resumen antes de confirmar | M | - Muestra ítems, subtotal, costo de envío y total final. |
| RF-25 | Pago simulado | M | - Botón "Pagar" que simula aprobado/rechazado (ej. con un número de tarjeta de prueba ficticio).<br>- **No** se guarda ningún dato de tarjeta. |
| RF-26 | Confirmar pedido | M | - Se crea el pedido con estado "Pagado" (o "Pendiente" si se rechazó).<br>- Se descuenta stock.<br>- Si en el medio otro compró y no hay stock, se avisa y no se crea el pedido.<br>- Se vacía el carrito.<br>- Se muestra página de confirmación con número de pedido. |
| RF-27 | Precios congelados en el pedido | M | - El pedido guarda el precio **al momento de comprar**; si después el admin cambia el precio, el pedido viejo no cambia. |
| RF-28 | Costo de envío | S | - Tarifa fija (o gratis desde cierto monto). |
| RF-29 | Pasarela sandbox real | W (por ahora) | - Post-MVP: Mercado Pago / Stripe en modo test. |

### 4.6 Pedidos (cliente)

| ID | Requerimiento | Prioridad | Criterios de aceptación |
|----|---------------|-----------|-------------------------|
| RF-30 | Ver "Mis pedidos" | M | - Lista con número, fecha, total y estado. |
| RF-31 | Ver detalle de un pedido | M | - Ítems, cantidades, precios, dirección.<br>- Un cliente **no puede** ver pedidos de otro aunque cambie el ID en la URL. |
| RF-32 | Cancelar pedido | C | - Solo si está en "Pendiente" o "Pagado" (no enviado). Devuelve stock. |

### 4.7 Panel de administración

| ID | Requerimiento | Prioridad | Criterios de aceptación |
|----|---------------|-----------|-------------------------|
| RF-33 | Acceso restringido | M | - Solo usuarios con rol Admin. Un cliente que escribe la URL del panel recibe 403 o se lo redirige. |
| RF-34 | ABM de productos | M | - Crear, editar, desactivar productos.<br>- Validaciones: nombre obligatorio, precio > 0, stock ≥ 0. |
| RF-35 | ABM de categorías | M | - No se puede borrar una categoría con productos asociados (o se pide reasignar). |
| RF-36 | Subir imagen de producto | S | - Solo tipos permitidos (jpg, png, webp) y tamaño máximo (ej. 2 MB).<br>- El nombre del archivo lo genera el servidor. |
| RF-37 | Gestionar stock | M | - Editar stock de un producto. |
| RF-38 | Listar pedidos | M | - Filtrar por estado y fecha. |
| RF-39 | Cambiar estado de pedido | M | - Flujo: Pendiente → Pagado → Enviado → Entregado, o → Cancelado.<br>- No se puede saltar a un estado inválido (ej. Entregado → Pendiente). |
| RF-40 | Dashboard con métricas | C | - Ventas totales, cantidad de pedidos, top productos. |
| RF-41 | Borrado lógico de productos | S | - "Eliminar" un producto lo marca como inactivo, no lo borra de la base (para no romper pedidos viejos). |

### 4.8 Extras (post-MVP)

| ID | Requerimiento | Prioridad | Criterios de aceptación |
|----|---------------|-----------|-------------------------|
| RF-42 | Reseñas de productos | C | - Solo clientes que compraron el producto. 1 a 5 estrellas + comentario. |
| RF-43 | Wishlist | C | - Agregar/quitar favoritos. |
| RF-44 | Cupones de descuento | C | - Código, porcentaje o monto fijo, fecha de vencimiento. |
| RF-45 | Email de confirmación | C | - Al confirmar pedido se envía email (en desarrollo, a un buzón de prueba). |

---

## 5. Requerimientos no funcionales (RNF)

| ID | Categoría | Requerimiento | Cómo se verifica |
|----|-----------|---------------|------------------|
| RNF-01 | Seguridad | Toda la app funciona por **HTTPS** (redirige HTTP → HTTPS). | Abrir `http://` redirige a `https://`. |
| RNF-02 | Seguridad | Contraseñas hasheadas con algoritmo estándar (lo resuelve ASP.NET Core Identity). | En la base no hay contraseñas legibles. |
| RNF-03 | Seguridad | Cero cadenas de conexión, claves ni contraseñas en archivos versionados en git. | Revisar el repo: solo hay placeholders. |
| RNF-04 | Seguridad | Toda entrada del usuario se valida **en el servidor** (además del navegador). | Mandar datos inválidos salteando el form (ej. con DevTools) y ver que se rechazan. |
| RNF-05 | Seguridad | Formularios protegidos contra CSRF (anti-forgery token). | Un POST sin token es rechazado. |
| RNF-06 | Seguridad | Autorización por rol en todo el panel admin y por dueño en pedidos. | Tests manuales cambiando IDs en URL. |
| RNF-07 | Rendimiento | El listado del catálogo carga en < 2 s con ~500 productos en entorno local. | Medir con DevTools → pestaña Network. |
| RNF-08 | Rendimiento | Imágenes optimizadas (tamaño razonable, `loading="lazy"`). | Lighthouse ≥ 80 en Performance. |
| RNF-09 | Rendimiento | Consultas a la base paginadas (nunca traer "todos" los productos). | Revisar consultas. |
| RNF-10 | Usabilidad / Responsive | Usable en pantallas desde 360 px de ancho. | Probar con el modo dispositivo de DevTools. |
| RNF-11 | Usabilidad | Mensajes de error claros y en español. | Revisión manual. |
| RNF-12 | Accesibilidad | HTML semántico (`header`, `nav`, `main`, `button` reales), `alt` en imágenes, `label` en todos los inputs, contraste suficiente, navegable con teclado. | Lighthouse Accessibility ≥ 90 + navegar solo con Tab. |
| RNF-13 | Mantenibilidad | Código separado en capas (presentación / lógica / datos) y nombres claros. | Revisión de estructura. |
| RNF-14 | Mantenibilidad | Cambios de base de datos mediante **migraciones** versionadas. | Carpeta de migraciones en el repo. |
| RNF-15 | Mantenibilidad | Tests unitarios para la lógica crítica (cálculo de totales, stock, transiciones de estado). | `dotnet test` en verde. |
| RNF-16 | Observabilidad | Logs de errores (sin datos sensibles: nada de contraseñas ni tarjetas). | Revisar logs. |
| RNF-17 | Portabilidad | El proyecto se levanta en otra máquina siguiendo el README. | Probarlo en una carpeta limpia. |

---

## 6. Historias de usuario (funcionalidades clave)

Formato: **Como** [rol], **quiero** [algo], **para** [beneficio].
Criterios en formato **Dado / Cuando / Entonces**.

### HU-01 — Explorar el catálogo (RF-01, RF-03, RF-06)
**Como** visitante, **quiero** ver y buscar productos por nombre o categoría, **para** encontrar rápido lo que me interesa.
- **Dado** que hay productos cargados, **cuando** entro a la home, **entonces** veo el listado con nombre, precio e imagen.
- **Dado** que escribo "remera" en el buscador, **cuando** busco, **entonces** solo veo productos que contienen "remera".
- **Dado** que escribo `' OR 1=1 --`, **cuando** busco, **entonces** no aparece nada raro ni un error del servidor (solo "sin resultados").

### HU-02 — Armar el carrito (RF-10, RF-11, RF-12)
**Como** visitante, **quiero** agregar productos al carrito y cambiar cantidades, **para** decidir qué compro antes de pagar.
- **Dado** un producto con stock 3, **cuando** intento agregar 5, **entonces** el sistema no me deja y me avisa.
- **Dado** que tengo 2 ítems, **cuando** pongo cantidad 0 en uno, **entonces** se quita y el total se recalcula.

### HU-03 — Registrarme e iniciar sesión (RF-16, RF-17)
**Como** visitante, **quiero** crear una cuenta, **para** poder comprar y ver mis pedidos.
- **Dado** un email ya registrado, **cuando** intento registrarme con él, **entonces** veo un error y no se crea otra cuenta.
- **Dado** que pongo mal la contraseña, **cuando** intento loguearme, **entonces** veo "Email o contraseña incorrectos".

### HU-04 — Comprar (RF-22 a RF-27)
**Como** cliente, **quiero** confirmar mi carrito, cargar mi dirección y pagar, **para** recibir mis productos.
- **Dado** un carrito con productos, **cuando** confirmo y el pago simulado es aprobado, **entonces** se crea un pedido "Pagado", se descuenta stock, se vacía el carrito y veo el número de pedido.
- **Dado** que otro cliente compró el último ítem mientras yo estaba en el checkout, **cuando** confirmo, **entonces** el sistema me avisa que no hay stock y no se crea el pedido.

### HU-05 — Seguir mis pedidos (RF-30, RF-31)
**Como** cliente, **quiero** ver mis pedidos y su estado, **para** saber cuándo me llegan.
- **Dado** que soy el cliente A, **cuando** cambio en la URL el ID por un pedido del cliente B, **entonces** recibo 404/403 y no veo nada de B.

### HU-06 — Gestionar productos (RF-33, RF-34, RF-36)
**Como** admin, **quiero** crear y editar productos con su imagen, precio y stock, **para** mantener el catálogo al día.
- **Dado** que cargo precio -10, **cuando** guardo, **entonces** veo un error de validación.
- **Dado** que subo un archivo `.exe` como imagen, **cuando** guardo, **entonces** se rechaza.

### HU-07 — Gestionar pedidos (RF-38, RF-39)
**Como** admin, **quiero** ver los pedidos y cambiarles el estado, **para** organizar los envíos.
- **Dado** un pedido "Pagado", **cuando** lo paso a "Enviado", **entonces** el cliente ve el nuevo estado en "Mis pedidos".
- **Dado** un pedido "Entregado", **cuando** intento pasarlo a "Pendiente", **entonces** el sistema no lo permite.

---

## 7. Modelo de datos preliminar (alto nivel)

> Esto **no** es el SQL final. Es para entender qué "cosas" guarda el sistema y cómo se relacionan.

### Entidades

| Entidad | Para qué sirve | Campos principales (orientativos) |
|---------|----------------|-----------------------------------|
| **Usuario** | Clientes y admins | Id, Email, Nombre, HashContraseña*, Rol(es), FechaAlta |
| **Direccion** | Direcciones de envío del cliente | Id, UsuarioId, Calle, Ciudad, CódigoPostal, Teléfono |
| **Categoria** | Agrupa productos | Id, Nombre, Activa |
| **Producto** | Lo que se vende | Id, CategoriaId, Nombre, Descripción, Precio, Stock, ImagenUrl, Activo, FechaAlta |
| **Carrito** | Carrito de un cliente | Id, UsuarioId, FechaActualización |
| **ItemCarrito** | Cada renglón del carrito | Id, CarritoId, ProductoId, Cantidad |
| **Pedido** | Una compra confirmada | Id, UsuarioId, Fecha, Estado, Subtotal, CostoEnvío, Total, datos de envío (copiados) |
| **ItemPedido** | Cada renglón del pedido | Id, PedidoId, ProductoId, NombreProducto (copia), PrecioUnitario (copia), Cantidad |
| **Pago** | Resultado del pago (simulado) | Id, PedidoId, Estado (Aprobado/Rechazado), Fecha, ReferenciaExterna |

\* Si usás ASP.NET Core Identity, las tablas de usuarios y roles las crea Identity (`AspNetUsers`, `AspNetRoles`, etc.); no hay que diseñarlas a mano.

### Relaciones
```
Categoria 1 ──── N Producto
Usuario   1 ──── N Direccion
Usuario   1 ──── 1 Carrito ──── N ItemCarrito N ──── 1 Producto
Usuario   1 ──── N Pedido  ──── N ItemPedido  N ──── 1 Producto
Pedido    1 ──── 1..N Pago
```

### Decisiones de diseño a tener en cuenta
- **¿Por qué `ItemPedido` copia nombre y precio?** Porque si mañana el admin cambia el precio, el pedido de ayer tiene que seguir mostrando lo que el cliente pagó (RF-27).
- **Plata:** usar tipo `decimal` en C# y `DECIMAL(18,2)` en SQL. **Nunca** `float`/`double` para dinero (tienen errores de redondeo).
- **Borrado lógico** (`Activo = false`) para productos, así no se rompen pedidos viejos (RF-41).
- **Concurrencia de stock:** dos personas comprando el último ítem al mismo tiempo. Se resuelve con transacciones y/o control de concurrencia (ver link de EF Core abajo).
- **Estado del pedido** como `enum` en C#.

Docs útiles:
- Relaciones en EF Core: https://learn.microsoft.com/es-es/ef/core/modeling/relationships
- Control de concurrencia en EF Core: https://learn.microsoft.com/es-es/ef/core/saving/concurrency
- Transacciones en EF Core: https://learn.microsoft.com/es-es/ef/core/saving/transactions
- Tipo `decimal` en C#: https://learn.microsoft.com/es-es/dotnet/csharp/language-reference/builtin-types/floating-point-numeric-types

> **Supuesto S-04:** productos **sin variantes** (sin talle/color) en el MVP. Si vendés ropa, vas a necesitar una entidad `VarianteProducto` más adelante.

---

## 8. Arquitectura y stack sugerido

### 8.1 Stack propuesto (por defecto)

| Capa | Tecnología | Por qué |
|------|-----------|---------|
| Backend | **ASP.NET Core 11** (última versión) con C# | Es lo que querés aprender |
| Vistas | **ASP.NET Core MVC** (o Razor Pages) con Razor | Un solo proyecto, menos piezas móviles al principio |
| Front | HTML + CSS + **JavaScript vanilla** (sin frameworks) | Aprendés las bases de verdad |
| Acceso a datos | **Entity Framework Core** | ORM oficial de Microsoft, migraciones, protege de SQL injection por defecto |
| Base de datos | **SQL Server LocalDB / Express** (desarrollo) | Gratis, viene con Visual Studio, se integra bien |
| Autenticación | **ASP.NET Core Identity** | Hash de contraseñas, bloqueo, roles: todo resuelto y probado |
| Tests | **xUnit** | El más común en .NET |
| Control de versiones | **git** + GitHub | Portfolio |

> **Supuesto S-05:** vas a usar SQL Server. Si preferís PostgreSQL o SQLite, el modelo no cambia; cambia el proveedor de EF Core.

### 8.2 Decisiones a tomar (con pros y contras)

#### D-01: MVC (todo junto) vs API + front separado

| Opción | Pros | Contras |
|--------|------|---------|
| **A. MVC / Razor Pages** (recomendado para arrancar) | Un solo proyecto; auth con cookies simple; CSRF resuelto por el framework; menos conceptos a la vez | Front y back acoplados; menos "moderno" a la vista |
| **B. Web API + front separado (HTML/JS con `fetch`)** | Aprendés REST, JSON, `fetch`; separación clara; se parece a muchos trabajos reales | Tenés que manejar **CORS**, tokens/cookies cross-site, dos proyectos; más superficie de error de seguridad |
| **C. Híbrido**: MVC para las páginas + algunos endpoints API para el carrito con JS | Lo mejor de los dos de a poco | Hay que ser ordenado para no mezclar |

**Recomendación:** arrancar con **A**, y en una fase posterior sumar endpoints API para el carrito (opción **C**). Así aprendés `fetch` sin pelearte con CORS desde el día 1.

- MVC: https://learn.microsoft.com/es-es/aspnet/core/mvc/overview
- Razor Pages: https://learn.microsoft.com/es-es/aspnet/core/razor-pages/
- Web API: https://learn.microsoft.com/es-es/aspnet/core/web-api/
- Fetch API (MDN): https://developer.mozilla.org/es/docs/Web/API/Fetch_API

#### D-02: EF Core vs SQL "a mano" (ADO.NET / Dapper)

| Opción | Pros | Contras |
|--------|------|---------|
| **EF Core** (recomendado) | Migraciones, LINQ, consultas parametrizadas por defecto | Esconde el SQL; si no mirás lo que genera, aprendés menos SQL |
| **ADO.NET / Dapper** | Escribís SQL real, aprendés mucho SQL | Más código; si concatenás strings → SQL injection |

**Recomendación:** EF Core, **pero** activá el log de las consultas que genera y leelas para aprender SQL. Podés escribir 1 o 2 consultas a mano (ej. reportes del dashboard) con parámetros, como ejercicio.

- EF Core: https://learn.microsoft.com/es-es/ef/core/
- Migraciones: https://learn.microsoft.com/es-es/ef/core/managing-schemas/migrations/
- SQL crudo seguro en EF Core: https://learn.microsoft.com/es-es/ef/core/querying/sql-queries

#### D-03: ASP.NET Core Identity vs auth propia

| Opción | Pros | Contras |
|--------|------|---------|
| **Identity** (recomendado) | Hash seguro, bloqueo por intentos, roles, probado por miles | Genera muchas tablas/páginas; al principio parece "magia" |
| **Auth hecha a mano** | Entendés todo | Altísimo riesgo de errores de seguridad. **No recomendado** |

**Recomendación:** Identity. Para entenderlo, leé qué tablas crea y qué hace cada una.
- Identity: https://learn.microsoft.com/es-es/aspnet/core/security/authentication/identity
- Autorización por roles: https://learn.microsoft.com/es-es/aspnet/core/security/authorization/roles

#### D-04: Pago simulado vs pasarela real (sandbox)

| Opción | Pros | Contras |
|--------|------|---------|
| **Simulado** (recomendado para MVP) | Cero riesgo, cero cuentas externas, te enfocás en el flujo | No aprendés integración real |
| **Sandbox de Mercado Pago / Stripe** | Muy valorado en portfolio; aprendés webhooks | Más complejo; manejo de claves secretas; hay que validar notificaciones |
| **Real** | — | **Fuera de alcance**: implicancias legales y de seguridad (PCI DSS) |

**Recomendación:** simulado en el MVP, sandbox en una fase posterior. **Nunca** guardar datos de tarjeta en tu base.
- Mercado Pago Developers: https://www.mercadopago.com.ar/developers/es
- Stripe – datos de prueba: https://docs.stripe.com/testing

#### D-05: Carrito en el navegador vs en la base

| Opción | Pros | Contras |
|--------|------|---------|
| `localStorage` (JS) | Rápido, sin login; practicás JS | El usuario puede manipularlo → el servidor **siempre** tiene que recalcular precios |
| Sesión / base de datos | Fuente de verdad en el servidor; persiste entre dispositivos | Más código de backend |

**Recomendación:** visitante → `localStorage` o sesión; cliente logueado → base de datos.
- localStorage (MDN): https://developer.mozilla.org/es/docs/Web/API/Window/localStorage
- Sesión en ASP.NET Core: https://learn.microsoft.com/es-es/aspnet/core/fundamentals/app-state

#### D-06: Dónde guardar imágenes

| Opción | Pros | Contras |
|--------|------|---------|
| Carpeta `wwwroot/uploads` | Simple | No escala; hay que validar bien los archivos |
| Servicio externo (Azure Blob, Cloudinary) | Escala, CDN | Otra cuenta, otra clave secreta |

**Recomendación:** carpeta local en MVP, validando tipo y tamaño.
- Subida de archivos segura: https://learn.microsoft.com/es-es/aspnet/core/mvc/models/file-uploads

#### D-07: Estructura de la solución

| Opción | Pros | Contras |
|--------|------|---------|
| Un solo proyecto con carpetas (`Models`, `Data`, `Services`, `Controllers`) | Simple, ideal para aprender | Se puede desordenar si crece |
| Varios proyectos (Web / Dominio / Datos) | Separación fuerte, "arquitectura limpia" | Overkill para empezar |

**Recomendación:** un proyecto con carpetas + un proyecto de tests. Separar más adelante si lo necesitás.

#### D-08: Hosting para el portfolio (para más adelante)
Opciones: Azure App Service (tiene plan gratuito/limitado), u otros proveedores. Se decide en la fase de deploy.
- Publicar en Azure App Service: https://learn.microsoft.com/es-es/azure/app-service/quickstart-dotnetcore

---

## 9. Restricciones

- Herramientas: Windows 11 (lo que vi en tu entorno). **Supuesto S-06:** usás Visual Studio o VS Code con el SDK de .NET instalado.
- Presupuesto: $0 (todo con herramientas gratuitas). **Supuesto S-07.**
- Tiempo: sin fecha límite fija; se prioriza aprender. **Supuesto S-08.**

---

## 10. Seguridad (leé esta sección con calma)

Para cada riesgo: **qué es**, **por qué importa** y **qué hacemos**.

### 10.1 SQL Injection
- **Qué es:** si armás una consulta pegando texto del usuario (`"... WHERE Nombre = '" + busqueda + "'"`), alguien puede escribir SQL en el buscador y ejecutarlo en tu base.
- **Por qué importa:** pueden leer todos los usuarios, borrar tablas, etc. Es uno de los ataques más comunes de la historia.
- **Qué hacemos:** usar EF Core/LINQ (parametriza solo) y, si escribís SQL a mano, **siempre parámetros**. Nunca concatenar.
- Leer: https://learn.microsoft.com/es-es/ef/core/querying/sql-queries · https://owasp.org/www-community/attacks/SQL_Injection

### 10.2 Validación de datos del usuario
- **Qué es:** todo lo que viene del navegador (formularios, URL, JSON, cookies) puede ser manipulado. La validación en HTML/JS es para la **comodidad** del usuario; la del servidor es la que **protege**.
- **Por qué importa:** alguien puede mandar precio = 0, cantidad = -5 o un ID de producto inexistente salteando tu formulario.
- **Qué hacemos:** Data Annotations / validación de modelo en el servidor; el servidor recalcula precios y totales; nunca confiar en un precio que venga del cliente.
- Leer: https://learn.microsoft.com/es-es/aspnet/core/mvc/models/validation · https://developer.mozilla.org/es/docs/Learn/Forms/Form_validation

### 10.3 Contraseñas y claves fuera de git
- **Qué es:** cadenas de conexión, claves de API (Mercado Pago, Stripe, email) y la contraseña del admin inicial son **secretos**.
- **Por qué importa:** si los subís a GitHub (aunque sea un segundo, aunque después los borres), quedan en el historial y hay bots que escanean repos buscando claves.
- **Qué hacemos:**
  - En desarrollo: **User Secrets** (`dotnet user-secrets`).
  - En producción: variables de entorno o el gestor de secretos del hosting.
  - `appsettings.json` solo con valores de ejemplo/placeholder.
  - Crear un `.gitignore` **antes** del primer commit.
  - Si alguna vez se filtra una clave: **rotarla** (generar una nueva), no solo borrarla del repo.
- Leer: https://learn.microsoft.com/es-es/aspnet/core/security/app-secrets · https://git-scm.com/docs/gitignore

### 10.4 Autenticación y autorización
- **Qué es:** *autenticación* = ¿quién sos? (login). *Autorización* = ¿qué podés hacer? (roles, permisos).
- **Por qué importa:** el error clásico es esconder el botón "Admin" pero dejar la URL abierta, o mostrar el pedido `/pedidos/15` a cualquiera que cambie el número (esto se llama **IDOR**).
- **Qué hacemos:** `[Authorize]` y `[Authorize(Roles = "Admin")]` en el servidor; en cada consulta de pedido filtrar también por el usuario logueado; bloqueo por intentos fallidos.
- Leer: https://learn.microsoft.com/es-es/aspnet/core/security/authorization/introduction

### 10.5 CSRF (falsificación de peticiones)
- **Qué es:** otra página web hace que tu navegador (ya logueado en la tienda) mande un formulario sin que te des cuenta.
- **Por qué importa:** podrían cambiar datos o hacer acciones en tu nombre.
- **Qué hacemos:** anti-forgery tokens (MVC/Razor los traen; hay que validarlos en los POST).
- Leer: https://learn.microsoft.com/es-es/aspnet/core/security/anti-request-forgery

### 10.6 XSS (inyección de scripts)
- **Qué es:** un usuario guarda `<script>...</script>` en un campo (ej. una reseña) y se ejecuta en el navegador de otros.
- **Por qué importa:** pueden robar sesiones o modificar la página.
- **Qué hacemos:** Razor codifica el HTML por defecto (no usar `Html.Raw` con datos del usuario); en JS usar `textContent` en vez de `innerHTML` con datos externos.
- Leer: https://learn.microsoft.com/es-es/aspnet/core/security/cross-site-scripting · https://developer.mozilla.org/es/docs/Web/API/Node/textContent

### 10.7 CORS
- **Qué es:** regla del navegador que decide si una página de un dominio puede llamar a una API de otro dominio.
- **Por qué importa:** si separás front y API (D-01 opción B) y configurás CORS con "permitir todo" (`AllowAnyOrigin`), cualquier sitio puede usar tu API desde el navegador de tus usuarios.
- **Qué hacemos:** con MVC (opción A) casi no lo necesitás. Si hacés API separada: permitir **solo** el origen de tu front.
- Leer: https://learn.microsoft.com/es-es/aspnet/core/security/cors · https://developer.mozilla.org/es/docs/Web/HTTP/CORS

### 10.8 Pagos
- **Qué es:** manejar datos de tarjetas está regulado por **PCI DSS**.
- **Por qué importa:** guardar números de tarjeta te hace responsable de su seguridad (y en un proyecto de práctica es un riesgo enorme sin beneficio).
- **Qué hacemos:** nunca guardar ni loguear datos de tarjeta. Con pasarela real, la tarjeta la carga el usuario en el formulario de la pasarela, no en el tuyo. Verificar el estado del pago del lado del servidor (no confiar en que el navegador diga "pagado"). Validar los webhooks.

### 10.9 Subida de archivos
- **Qué es:** el admin sube imágenes.
- **Por qué importa:** un archivo malicioso o enorme puede comprometer el servidor o llenarlo.
- **Qué hacemos:** lista blanca de extensiones, tamaño máximo, nombre generado por el servidor, no ejecutar nada de esa carpeta.
- Leer: https://learn.microsoft.com/es-es/aspnet/core/mvc/models/file-uploads

### 10.10 HTTPS y otros básicos
- HTTPS siempre (RNF-01): https://learn.microsoft.com/es-es/aspnet/core/security/enforcing-ssl
- No mostrar errores detallados (stack traces) en producción.
- No loguear contraseñas, tokens ni datos de tarjeta.
- Lista de referencia de riesgos web: **OWASP Top 10** — https://owasp.org/Top10/

---

## 11. Roadmap (fases para aprender de a poco)

Cada fase termina con algo que **funciona** y que podés mostrar. No pases a la siguiente sin entender la anterior.

| Fase | Objetivo | Qué construís | Qué aprendés | RF cubiertos |
|------|----------|---------------|--------------|--------------|
| **0. Preparación** | Tener el entorno listo | Instalar SDK de .NET, editor, SQL Server LocalDB; `git init`; `.gitignore`; README inicial | Terminal, git, estructura de un proyecto .NET | — |
| **1. Maqueta estática** | Ver la tienda "de mentira" | HTML + CSS de home, listado, detalle y carrito con datos fijos; responsive | HTML semántico, CSS (Flexbox/Grid), media queries, accesibilidad básica | (visual de RF-01/02) |
| **2. Catálogo dinámico** | Productos desde la base | Proyecto MVC, entidades Producto y Categoria, EF Core, migraciones, seed de datos | C#, MVC, EF Core, SQL básico (SELECT/JOIN) | RF-01, 02, 03 |
| **3. Búsqueda y filtros** | Encontrar productos | Buscador, filtro por categoría/precio, orden, paginación | LINQ, query strings, SQL injection (y por qué EF te protege) | RF-04 a 09 |
| **4. Carrito** | Armar la compra | Carrito con JS + `localStorage`, contador en header | JavaScript, DOM, eventos, `fetch` | RF-10 a 13, 15 |
| **5. Usuarios** | Registro y login | Identity, roles Cliente/Admin, perfil, admin inicial con secreto fuera del código | Autenticación vs autorización, hashing, User Secrets | RF-16 a 20 |
| **6. Checkout y pedidos** | Comprar de verdad (simulado) | Checkout, pago simulado, crear pedido, descontar stock, "Mis pedidos" | Transacciones, concurrencia, validación en servidor, IDOR | RF-22 a 28, 30, 31 |
| **7. Panel admin** | Gestionar la tienda | ABM productos/categorías, imágenes, estados de pedido | Autorización por rol, subida de archivos, máquinas de estado simples | RF-33 a 39, 41 |
| **8. Calidad** | Que sea confiable | Tests xUnit de lógica crítica, logs, manejo de errores, revisar checklist de seguridad, Lighthouse | Testing, logging, accesibilidad | RNF |
| **9. Deploy + portfolio** | Mostrarlo | Publicar en un hosting, README con capturas, link en tu CV | Configuración por entorno, variables de entorno, HTTPS | RNF-01, 03, 17 |
| **10. Extras** | Sumar valor | Pasarela sandbox, emails, reseñas, cupones, dashboard | Integraciones externas, webhooks | RF-21, 29, 32, 40, 42–45 |

Docs para las primeras fases:
- Tutorial MVC con EF Core: https://learn.microsoft.com/es-es/aspnet/core/data/ef-mvc/intro
- Flexbox (MDN): https://developer.mozilla.org/es/docs/Learn/CSS/CSS_layout/Flexbox
- Grid (MDN): https://developer.mozilla.org/es/docs/Web/CSS/CSS_grid_layout
- Media queries (MDN): https://developer.mozilla.org/es/docs/Web/CSS/CSS_media_queries/Using_media_queries
- Accesibilidad (MDN): https://developer.mozilla.org/es/docs/Web/Accessibility
- Tests unitarios en .NET: https://learn.microsoft.com/es-es/dotnet/core/testing/unit-testing-with-dotnet-test
- SQL Server Express LocalDB: https://learn.microsoft.com/es-es/sql/database-engine/configure-windows/sql-server-express-localdb

---

## 12. Supuestos (resumen para validar)

| ID | Supuesto | ¿Lo confirmás? |
|----|----------|----------------|
| S-01 | Proyecto de aprendizaje/portfolio, sin pagos ni clientes reales | ☐ |
| S-02 | Productos físicos de una sola tienda | ☐ |
| S-03 | Un solo rol de admin, creado por seed con contraseña fuera del código | ☐ |
| S-04 | Productos sin variantes (talle/color) en el MVP | ☐ |
| S-05 | Base de datos SQL Server (LocalDB/Express) | ☐ |
| S-06 | Visual Studio o VS Code + SDK de .NET en Windows | ☐ |
| S-07 | Presupuesto $0 | ☐ |
| S-08 | Sin fecha límite; prioridad = aprender | ☐ |

---

## 13. Glosario (para principiantes)

| Término | Qué significa | Ejemplo en este proyecto |
|---------|---------------|--------------------------|
| **Requerimiento** | Algo que el sistema tiene que hacer o cumplir. | "El cliente puede ver sus pedidos." |
| **RF (Requerimiento Funcional)** | **Qué hace** el sistema: una función que el usuario puede usar. | RF-10: agregar al carrito. |
| **RNF (Requerimiento No Funcional)** | **Cómo de bien** lo hace: seguridad, velocidad, accesibilidad, etc. No es una "función" sino una cualidad. | RNF-07: el catálogo carga en menos de 2 s. |
| **MoSCoW** | Forma de priorizar: **M**ust (sí o sí), **S**hould (debería), **C**ould (estaría bueno), **W**on't (esta vez no). Ayuda a no querer hacer todo a la vez. | Login = Must; reseñas = Could. |
| **MVP** (Producto Mínimo Viable) | La versión más chica que ya sirve de punta a punta. No es "a medias": es "lo justo, pero completo". | Ver productos → carrito → comprar → ver pedido. |
| **Criterio de aceptación** | Condición concreta y verificable para decir "esto está terminado". Si no se puede probar, no es un buen criterio. | "Si stock = 0, el botón está deshabilitado." |
| **Historia de usuario** | Requerimiento contado desde la persona que lo usa: *Como [rol] quiero [algo] para [beneficio]*. | HU-04: comprar. |
| **Dado / Cuando / Entonces** | Forma de escribir criterios de aceptación como escenarios: situación inicial / acción / resultado esperado. | Ver sección 6. |
| **Actor / rol** | Quién interactúa con el sistema. | Visitante, Cliente, Admin. |
| **Alcance** | Qué entra y qué no en el proyecto. Sirve para no agrandarlo sin fin. | Sección 2. |
| **Supuesto** | Algo que asumimos como cierto sin haberlo confirmado. Hay que validarlo. | S-04: sin talles. |
| **Trazabilidad** | Poder seguir un requerimiento desde que se pide hasta el código y el test. Por eso los IDs. | RF-26 → test "descuenta stock". |
| **Seed** | Datos iniciales que se cargan solos en la base (ej. categorías, admin). | Admin inicial. |
| **ABM / CRUD** | Alta, Baja, Modificación (en inglés Create, Read, Update, Delete). | ABM de productos. |

---

## 14. Preguntas abiertas (decisiones tuyas)

Para cada una te dejo mi **recomendación por defecto**. Si no tenés preferencia, podés aceptarla.

| # | Pregunta | Recomendación por defecto |
|---|----------|---------------------------|
| P-01 | ¿Qué vas a vender? (rubro de la tienda) | Algo **sin variantes** (libros, accesorios, artículos de cocina). Evitá ropa al principio por los talles/colores. |
| P-02 | ¿Público objetivo? | Consumidor final en Argentina (B2C). Sirve para decidir idioma, moneda y formato de direcciones. |
| P-03 | ¿Moneda? | Una sola: **ARS**, guardada como `decimal`. Sin conversión de monedas. |
| P-04 | ¿Medios de pago? | **Pago simulado** en el MVP; Mercado Pago **sandbox** en la fase 10. |
| P-05 | ¿Envíos? | **Tarifa fija** + envío gratis desde cierto monto. Opción "retiro en local" como Could. Sin integración con correos. |
| P-06 | ¿MVC o API + front separado? | **MVC** (o Razor Pages) para arrancar; endpoints API para el carrito más adelante. |
| P-07 | ¿Qué base de datos? | **SQL Server LocalDB** en desarrollo. |
| P-08 | ¿El visitante puede comprar sin registrarse (guest checkout)? | **No** en el MVP: se pide registro para comprar. Simplifica pedidos y seguridad. |
| P-09 | ¿Productos con variantes (talle/color)? | **No** en el MVP. |
| P-10 | ¿Cuántas imágenes por producto? | **Una** en el MVP; varias en post-MVP. |
| P-11 | ¿Idioma de la interfaz? | Español únicamente. |
| P-12 | ¿Idioma del código (nombres de clases/variables)? | **Inglés** para el código (`Product`, `Order`) y español para la interfaz. Es lo más habitual en la industria y queda mejor en portfolio. (Este documento usa nombres en español solo para que se entienda.) |
| P-13 | ¿Precios con o sin impuestos? | Precios **finales con IVA incluido** y sin desglose (no hay facturación). |
| P-14 | ¿Dónde publicarlo? | Decidir en la fase 9; Azure App Service es la opción más integrada con .NET. |
| P-15 | ¿Cuánto tiempo por semana le vas a dedicar? | Definirlo te ayuda a estimar cada fase. Sin recomendación: depende de vos. |

---

## 15. Chequeo rápido (para ver si se entendió)

1. "El catálogo tiene que cargar en menos de 2 segundos": ¿es un **RF** o un **RNF**? ¿Por qué?
2. Si un cliente cambia en la URL `/pedidos/15` por `/pedidos/16` y ve el pedido de otra persona, ¿qué tipo de falla de seguridad es y en qué lado (navegador o servidor) se tiene que resolver?
