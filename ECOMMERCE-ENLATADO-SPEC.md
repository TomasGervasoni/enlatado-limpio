# ECOMMERCE ENLATADO — ESPECIFICACIÓN MAESTRA
**Versión**: 1.0 | **Estado**: Borrador vivo | **Autor**: Tomás + Orquestador IA
**Stack**: ASP.NET Core 11 Minimal APIs + EF Core + PostgreSQL + Vanilla JS/Stitch UI
**Despliegue**: AWS Free Tier (EC2/RDS) + Vercel (Frontend) + Docker + GitHub Actions

---

## 1. VISIÓN GENERAL & MVP

### 1.1 Propósito
Sistema **enlatado** (producto, no consultoría) para **locales físicos** de Córdoba/Argentina:
- Kioscos / Almacenes / Minimarkets (Opción 1)
- Indumentaria / Calzado con variantes talle/color (Opción 2)
- Ferretería / Corralón (stock por metro, kg, unidad) (Opción 4)

**Diferencial**: UI innovadora inspirada en Shopify (objetos 3D, reels/video, navegación inmersiva) vía **Stitch AI** + código propio.

### 1.2 Modelo de Negocio Dual
| Modalidad | Precio (ARS dic/2024) | Qué incluye |
|-----------|----------------------|-------------|
| **Licencia Perpetua** | $200.000 | Binarios + 1 año updates/soporte + código fuente opcional (+$50k) |
| **SaaS Mensual** | $18.000/sucursal/mes | Hosting + updates + soporte + backups + AFIP incluido |

> El cliente **elige al comprar**. Arquitectura multi-tenant soporta ambas.

### 1.3 Módulos MVP (✅ = en v1.0)
| Módulo | MVP | Notas |
|--------|-----|-------|
| **POS / Ventas** (táctil, búsqueda rápida, teclado numérico) | ✅ | Core revenue |
| **Stock / Inventario** (altas, bajas, ajustes, mínimo, alertas) | ✅ | Multi-unidad (u, kg, m, pack) |
| **Clientes** (ficha, historial, cuenta corriente, fidelización) | ✅ | Puntos simples |
| **Caja / Arqueo** (apertura, cierre, diferencias, medios de pago) | ✅ | Efectivo, MP, QR, Transfer, Tarjeta |
| **Compras / Proveedores** (OC, recepción, factura proveedor) | ✅ | Stock entrada automática |
| **Reportes** (ventas día/mes, stock bajo, top productos, caja) | ✅ | Export Excel/PDF |
| **Multi-sucursal / Multi-usuario** (roles: admin, vendedor, cajero, dueño) | ✅ | Row-level security |
| **Facturación AFIP** (WSFEv1 - CAE, A/B/C, PDF/impresión) | ✅ | **Crítico Argentina** |
| **Pagos integrados** (MercadoPago/Toque, QR, transferencia) | ✅ | Webhooks + reconciliación |
| **PWA instalable** (mobile-first, tablet/celular local) | ✅ | Service Worker + IndexedDB cache |
| **Offline-first** | ❌ v1.0 | Post-MVP: queue local + sync conflict resolution |

### 1.4 No-Funcionales (NFR)
| Atributo | Objetivo | Medición |
|----------|----------|----------|
| **Disponibilidad** | 99.5% (SaaS) / 99% (on-prem) | Uptime monitor |
| **Latencia POS** | <200ms p95 (local) / <500ms (cloud) | APM |
| **Seguridad** | OWASP Top 10 mitigado + AFIP certs seguro | Pentest anual |
| **Escalabilidad** | 50 sucursales x 10 usuarios c/u sin redesign | Load test |
| **Mantenibilidad** | Un dev solo (tú) | Código limpio, tests, docs |
| **Deploy time** | <10 min (CI/CD) | Pipeline duration |

---

## 2. ARQUITECTURA — ADR (Architecture Decision Records)

### ADR-001: Minimal APIs sobre Controllers
**Contexto**: API REST para POS, Stock, Clientes, Facturación.
**Decisión**: **Minimal APIs** (`MapGroup`, `RequireAuthorization`, `WithOpenApi`).
**Razones**:
- Menos boilerplate → un solo dev mantiene más código
- Native AOT ready (.NET 11+) → cold start rápido en AWS Lambda/EC2
- OpenAPI nativo (`AddEndpointsApiExplorer()`)
- Testing simple con `WebApplicationFactory`
**Trade-off**: Menos estructura para equipos grandes (no aplica).

### ADR-002: EF Core Code-First + Migraciones
**Contexto**: Esquema BD versionado, PostgreSQL.
**Decisión**: **Code-First** + `dotnet ef migrations` + `Idempotent` scripts para prod.
**Razones**:
- Esquema en C# = refactor seguro (rename → compile error)
- Migraciones en Git = historia auditable
- `HasData()` para seed data (roles, configs, AFIP params)
**Convención**: Una migración por feature/PR. Nombres: `Add<Producto>`, `Fix<StockIndex>`.

### ADR-003: PostgreSQL en AWS RDS Free Tier / Local Docker
**Contexto**: Datos relacionales + JSONB para flexibilidad + futura pgvector.
**Decisión**: **PostgreSQL 16** (Docker dev, RDS Free Tier prod).
**Razones**:
- Gratis 12 meses (db.t3.micro, 20GB)
- JSONB = atributos dinámicos producto (talles, colores, specs)
- `pgvector` listo para embeddings/búsqueda semántica v2
- SQL estándar, portable

### ADR-004: JWT + Refresh Tokens + TOTP (2FA) + Roles/Claims
**Contexto**: Auth multi-tenant, seguro, estándar.
**Decisión**:
- **Access Token**: JWT 15min, RS256 (clave rota), claims: `sub`, `role`, `sucursal_id`, `perm[]`
- **Refresh Token**: Opaco, 30d, rotación + revocación, guardado en BD (hash)
- **2FA/TOTP**: `Otp.NET`, QR setup, obligatorio para roles `admin`/`dueño`
- **Roles**: `SuperAdmin` (plataforma), `Admin` (empresa), `Vendedor`, `Cajero`, `Contador`
- **Políticas**: `RequireClaim("perm", "ventas.crear")`, `RequireRole("Admin")`

### ADR-005: Multi-Tenant por `SucursalId` (Row-Level Security)
**Contexto**: SaaS (muchas empresas) + On-prem (una empresa, muchas sucursales).
**Decisión**: **Shared schema + `sucursal_id` FK en todas las tablas** + **RLS en PostgreSQL**.
```sql
ALTER TABLE productos ENABLE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON productos
  USING (sucursal_id = current_setting('app.current_sucursal')::int);
```
**Middleware**: Setea `app.current_sucursal` desde JWT claim en cada request.

### ADR-006: Frontend — Vanilla JS + Vite + Stitch AI (No Framework)
**Contexto**: UI innovadora, 3D, video, PWA, bundle chico, control total.
**Decisión**: **Vanilla ES Modules** + **Vite** + **Stitch AI** para componentes base.
- Stitch genera: `Button`, `Card`, `Modal`, `DataTable`, `POSKeyboard`, `ProductCarousel3D`, `ReelPlayer`
- Tú escribes: lógica de negocio, stores (signals/observables), routing (hash/history), SW
- **Sin React/Vue/Svelte** → 0 dependencias runtime, 100% tuyo, aprendes todo

### ADR-007: Despliegue Híbrido Gratis
| Componente | Dev | Prod (SaaS) | Prod (On-Prem Cliente) |
|------------|-----|-------------|------------------------|
| **API** | Docker Compose (local) | AWS EC2 t3.micro (Free Tier) + Docker | Docker en PC local / VPS cliente |
| **BD** | PostgreSQL Docker | AWS RDS Free Tier (12 meses) | PostgreSQL local / Docker |
| **Frontend** | Vite dev server | **Vercel Free** (static + edge) | Vercel / Netlify / Nginx local |
| **AFIP Certs** | Mock/Dev certs | AWS Secrets Manager / Parameter Store | Archivo en volumen Docker (chmod 600) |
| **Logs** | Stdout + Loki local | CloudWatch Logs Free Tier | Loki + Grafana local |

### ADR-008: CI/CD — GitHub Actions (Single Workflow)
**Pipeline**: `build → test → lint → docker → deploy`
```yaml
# .github/workflows/ci-cd.yml
on: [push, pull_request]
jobs:
  build-test:
    runs-on: ubuntu-latest
    steps:
      - uses: actions/checkout@v4
      - uses: actions/setup-dotnet@v4
      - run: dotnet restore
      - run: dotnet build --no-restore -c Release
      - run: dotnet test --no-build -c Release --collect:"XPlat Code Coverage"
      - run: dotnet format --verify-no-changes
  docker:
    needs: build-test
    if: github.ref == 'refs/heads/main'
    runs-on: ubuntu-latest
    steps:
      - uses: docker/build-push-action@v5
        with: { push: true, tags: ghcr.io/${{ github.repository }}/api:latest }
  deploy-aws:
    needs: docker
    runs-on: ubuntu-latest
    steps:
      - uses: aws-actions/configure-aws-credentials@v4
      - run: aws ecs update-service --cluster enlatado --service api --force-new-deployment
  deploy-vercel:
    needs: build-test
    runs-on: ubuntu-latest
    steps:
      - uses: amondnet/vercel-action@v25
        with: { vercel-token: ${{ secrets.VERCEL_TOKEN }} }
```

---

## 3. MODELO DE DATOS — ERD + ENTIDADES EF CORE

### 3.1 Diagrama ER (Mermaid)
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
    PRODUCTO ||--o{ VARIANTE : tiene
    PRODUCTO ||--o{ VENTA_DETALLE : incluye
    PRODUCTO ||--o{ COMPRA_DETALLE : incluye
    VENTA ||--o{ VENTA_DETALLE : compone
    VENTA ||--o{ PAGO : paga
    VENTA ||--o{ FACTURA_AFIP : factura
    CAJA ||--o{ MOVIMIENTO_CAJA : registra
    CLIENTE ||--o{ CUENTA_CORRIENTE : tiene
    USUARIO ||--o{ REFRESH_TOKEN : genera
    USUARIO ||--o{ TOTP_SECRET : configura
```

### 3.2 Entidades Core (C# — `src/Domain/Entities/`)

```csharp
// Domain/Entities/Empresa.cs
public class Empresa
{
    public int Id { get; set; }
    public string RazonSocial { get; set; } = "";
    public string Cuit { get; set; } = "";           // Unique, indexed
    public string? LogoUrl { get; set; }
    public PlanTipo Plan { get; set; } = PlanTipo.SaaS; // Perpetua | SaaS
    public DateTime? PlanExpira { get; set; }
    public bool Activa { get; set; } = true;
    public DateTime Creada { get; set; } = DateTime.UtcNow;
    
    // Nav
    public ICollection<Sucursal> Sucursales { get; set; } = new List<Sucursal>();
    public ICollection<Usuario> Usuarios { get; set; } = new List<Usuario>();
}

// Domain/Entities/Sucursal.cs
public class Sucursal
{
    public int Id { get; set; }
    public int EmpresaId { get; set; }
    public Empresa Empresa { get; set; } = null!;
    public string Nombre { get; set; } = "";
    public string? Direccion { get; set; }
    public string? Telefono { get; set; }
    public string? Email { get; set; }
    public int PuntoVentaAfip { get; set; } = 1;     // 1-9999 para WSFEv1
    public bool EsPrincipal { get; set; }
    public bool Activa { get; set; } = true;
    
    // Nav
    public ICollection<Producto> Productos { get; set; } = new List<Producto>();
    public ICollection<Venta> Ventas { get; set; } = new List<Venta>();
    public ICollection<Caja> Cajas { get; set; } = new List<Caja>();
    public ICollection<Cliente> Clientes { get; set; } = new List<Cliente>();
    public ICollection<Proveedor> Proveedores { get; set; } = new List<Proveedor>();
    public ICollection<Compra> Compras { get; set; } = new List<Compra>();
    public ICollection<Usuario> Usuarios { get; set; } = new List<Usuario>();
}

// Domain/Entities/Usuario.cs
public class Usuario
{
    public int Id { get; set; }
    public int EmpresaId { get; set; }
    public Empresa Empresa { get; set; } = null!;
    public int? SucursalId { get; set; }             // Null = SuperAdmin / Admin empresa
    public Sucursal? Sucursal { get; set; }
    public string Email { get; set; } = "";          // Unique per empresa
    public string PasswordHash { get; set; } = "";   // Argon2id
    public string NombreCompleto { get; set; } = "";
    public RolTipo Rol { get; set; } = RolTipo.Vendedor;
    public bool Activo { get; set; } = true;
    public bool Requiere2FA { get; set; } = false;
    public DateTime? UltimoLogin { get; set; }
    public DateTime Creado { get; set; } = DateTime.UtcNow;
    
    // Nav
    public ICollection<RefreshToken> RefreshTokens { get; set; } = new List<RefreshToken>();
    public TotpSecret? TotpSecret { get; set; }
}

// Domain/Entities/Roles.cs
public enum RolTipo { SuperAdmin, Admin, Vendedor, Cajero, Contador }
public enum PlanTipo { Perpetua, SaaS }

// Domain/Entities/Producto.cs
public class Producto
{
    public int Id { get; set; }
    public int SucursalId { get; set; }
    public Sucursal Sucursal { get; set; } = null!;
    public string Codigo { get; set; } = "";         // SKU / Código de barras
    public string Nombre { get; set; } = "";
    public string? Descripcion { get; set; }
    public string? ImagenUrl { get; set; }
    public string? Modelo3dUrl { get; set; }         // .glb/.gltf para Stitch 3D
    public string? VideoReelUrl { get; set; }        // .mp4 vertical <30s
    public decimal PrecioLista { get; set; }
    public decimal PrecioCosto { get; set; }
    public int StockActual { get; set; }
    public int StockMinimo { get; set; } = 5;
    public UnidadMedida Unidad { get; set; } = UnidadMedida.Unidad;
    public bool TieneVariantes { get; set; } = false;
    public bool Activo { get; set; } = true;
    public DateTime Creado { get; set; } = DateTime.UtcNow;
    public DateTime? Actualizado { get; set; }
    
    // Atributos dinámicos (JSONB en PG)
    public Dictionary<string, object> Atributos { get; set; } = new();
    
    // Nav
    public ICollection<Variante> Variantes { get; set; } = new List<Variante>();
    public ICollection<VentaDetalle> VentasDetalle { get; set; } = new List<VentaDetalle>();
    public ICollection<CompraDetalle> ComprasDetalle { get; set; } = new List<CompraDetalle>();
}

public enum UnidadMedida { Unidad, Kilogramo, Metro, Litro, Pack, Caja }

// Domain/Entities/Variante.cs (talle, color, etc.)
public class Variante
{
    public int Id { get; set; }
    public int ProductoId { get; set; }
    public Producto Producto { get; set; } = null!;
    public string Sku { get; set; } = "";            // Único por sucursal
    public string Nombre { get; set; } = "";         // "Talle 42 / Rojo"
    public Dictionary<string, string> Atributos { get; set; } = new(); // {"talle":"42","color":"rojo"}
    public decimal PrecioExtra { get; set; } = 0;    // Sobre precio base
    public int StockActual { get; set; }
    public int StockMinimo { get; set; } = 3;
    public bool Activa { get; set; } = true;
}

// Domain/Entities/Cliente.cs
public class Cliente
{
    public int Id { get; set; }
    public int SucursalId { get; set; }
    public Sucursal Sucursal { get; set; } = null!;
    public string? Documento { get; set; }           // DNI/CUIT
    public string Nombre { get; set; } = "";
    public string? Email { get; set; }
    public string? Telefono { get; set; }
    public string? Direccion { get; set; }
    public DateTime? FechaNacimiento { get; set; }
    public decimal SaldoCuentaCorriente { get; set; } = 0;
    public int PuntosFidelidad { get; set; } = 0;
    public bool Activo { get; set; } = true;
    public DateTime Creado { get; set; } = DateTime.UtcNow;
    
    // Nav
    public ICollection<Venta> Ventas { get; set; } = new List<Venta>();
    public ICollection<CuentaCorrienteMovimiento> CtaCteMovimientos { get; set; } = new List<CuentaCorrienteMovimiento>();
}

// Domain/Entities/Venta.cs
public class Venta
{
    public int Id { get; set; }
    public int SucursalId { get; set; }
    public Sucursal Sucursal { get; set; } = null!;
    public int? ClienteId { get; set; }
    public Cliente? Cliente { get; set; }
    public int UsuarioId { get; set; }               // Vendedor
    public Usuario Usuario { get; set; } = null!;
    public int CajaId { get; set; }
    public Caja Caja { get; set; } = null!;
    public DateTime Fecha { get; set; } = DateTime.UtcNow;
    public decimal Subtotal { get; set; }
    public decimal Descuento { get; set; } = 0;
    public decimal Total { get; set; }
    public EstadoVenta Estado { get; set; } = EstadoVenta.Pendiente;
    public string? Observaciones { get; set; }
    
    // Nav
    public ICollection<VentaDetalle> Detalles { get; set; } = new List<VentaDetalle>();
    public ICollection<Pago> Pagos { get; set; } = new List<Pago>();
    public FacturaAfip? FacturaAfip { get; set; }
}

public enum EstadoVenta { Pendiente, Confirmada, Cancelada, Devuelta }

// Domain/Entities/VentaDetalle.cs
public class VentaDetalle
{
    public int Id { get; set; }
    public int VentaId { get; set; }
    public Venta Venta { get; set; } = null!;
    public int ProductoId { get; set; }
    public Producto Producto { get; set; } = null!;
    public int? VarianteId { get; set; }
    public Variante? Variante { get; set; }
    public int Cantidad { get; set; }
    public decimal PrecioUnitario { get; set; }      // Snapshot al momento
    public decimal Descuento { get; set; } = 0;
    public decimal Subtotal { get; set; }
}

// Domain/Entities/Pago.cs
public class Pago
{
    public int Id { get; set; }
    public int VentaId { get; set; }
    public Venta Venta { get; set; } = null!;
    public MedioPago Medio { get; set; }
    public decimal Monto { get; set; }
    public string? ReferenciaExterna { get; set; }   // MP payment_id, lote tarjeta, etc.
    public EstadoPago Estado { get; set; } = EstadoPago.Pendiente;
    public DateTime Fecha { get; set; } = DateTime.UtcNow;
    
    // Datos específicos por medio (JSONB)
    public Dictionary<string, object> Metadatos { get; set; } = new();
}

public enum MedioPago { Efectivo, MercadoPago, Toque, Transferencia, TarjetaDebito, TarjetaCredito, Cheque, CuentaCorriente }
public enum EstadoPago { Pendiente, Aprobado, Rechazado, Devuelto }

// Domain/Entities/FacturaAfip.cs
public class FacturaAfip
{
    public int Id { get; set; }
    public int VentaId { get; set; }
    public Venta Venta { get; set; } = null!;
    public long Cae { get; set; }                    // Código de Autorización Electrónico
    public DateTime VencimientoCae { get; set; }
    public int PuntoVenta { get; set; }
    public int NumeroComprobante { get; set; }
    public ComprobanteTipo Tipo { get; set; }        // A=1, B=6, C=11, etc.
    public string? XmlRequest { get; set; }
    public string? XmlResponse { get; set; }
    public string? PdfUrl { get; set; }              // Generado + guardado en S3/local
    public DateTime Autorizada { get; set; } = DateTime.UtcNow;
}

public enum ComprobanteTipo { FacturaA=1, FacturaB=6, FacturaC=11, NotaCreditoA=3, NotaCreditoB=8, NotaCreditoC=13 }

// Domain/Entities/Caja.cs
public class Caja
{
    public int Id { get; set; }
    public int SucursalId { get; set; }
    public Sucursal Sucursal { get; set; } = null!;
    public string Nombre { get; set; } = "";
    public bool Activa { get; set; } = true;
    
    // Nav
    public ICollection<Venta> Ventas { get; set; } = new List<Venta>();
    public ICollection<MovimientoCaja> Movimientos { get; set; } = new List<MovimientoCaja>();
    public ICollection<ArqueoCaja> Arqueos { get; set; } = new List<ArqueoCaja>();
}

// Domain/Entities/ArqueoCaja.cs
public class ArqueoCaja
{
    public int Id { get; set; }
    public int CajaId { get; set; }
    public Caja Caja { get; set; } = null!;
    public int UsuarioId { get; set; }               // Quién arquea
    public Usuario Usuario { get; set; } = null!;
    public DateTime Apertura { get; set; }
    public DateTime? Cierre { get; set; }
    public decimal EfectivoInicial { get; set; }
    public decimal EfectivoFinal { get; set; }
    public decimal EfectivoSistema { get; set; }     // Calculado
    public decimal Diferencia { get; set; }
    public string? Observaciones { get; set; }
    public EstadoArqueo Estado { get; set; } = EstadoArqueo.Abierto;
}

public enum EstadoArqueo { Abierto, Cerrado, ConDiferencia }

// Domain/Entities/Compra.cs (Proveedores)
public class Compra
{
    public int Id { get; set; }
    public int SucursalId { get; set; }
    public Sucursal Sucursal { get; set; } = null!;
    public int ProveedorId { get; set; }
    public Proveedor Proveedor { get; set; } = null!;
    public DateTime Fecha { get; set; } = DateTime.UtcNow;
    public decimal Total { get; set; }
    public EstadoCompra Estado { get; set; } = EstadoCompra.Pendiente;
    public ICollection<CompraDetalle> Detalles { get; set; } = new List<CompraDetalle>();
}

public enum EstadoCompra { Pendiente, Recibida, Facturada, Cancelada }

// Domain/Entities/RefreshToken.cs
public class RefreshToken
{
    public int Id { get; set; }
    public int UsuarioId { get; set; }
    public Usuario Usuario { get; set; } = null!;
    public string TokenHash { get; set; } = "";      // SHA256 del token opaco
    public string? JwtId { get; set; }               // jti del access token vinculado
    public DateTime Expira { get; set; }
    public DateTime Creado { get; set; } = DateTime.UtcNow;
    public DateTime? Revocado { get; set; }
    public string? RevocadoPor { get; set; }
    public string? ReemplazadoPor { get; set; }      // TokenHash del nuevo (rotación)
}

// Domain/Entities/TotpSecret.cs
public class TotpSecret
{
    public int Id { get; set; }
    public int UsuarioId { get; set; }
    public Usuario Usuario { get; set; } = null!;
    public string SecretBase32 { get; set; } = "";   // Encriptado en reposo (AES-GCM)
    public bool Verificado { get; set; } = false;
    public DateTime? VerificadoEn { get; set; }
    public int VentanaPermitida { get; set; } = 1;   // ±1 paso (30s c/u)
}
```

### 3.3 DbContext + Configuración (EF Core)

```csharp
// Data/AppDbContext.cs
public class AppDbContext : DbContext
{
    public DbSet<Empresa> Empresas => Set<Empresa>();
    public DbSet<Sucursal> Sucursales => Set<Sucursal>();
    public DbSet<Usuario> Usuarios => Set<Usuario>();
    public DbSet<Producto> Productos => Set<Producto>();
    public DbSet<Variante> Variantes => Set<Variante>();
    public DbSet<Cliente> Clientes => Set<Cliente>();
    public DbSet<Venta> Ventas => Set<Venta>();
    public DbSet<VentaDetalle> VentasDetalle => Set<VentaDetalle>();
    public DbSet<Pago> Pagos => Set<Pago>();
    public DbSet<FacturaAfip> FacturasAfip => Set<FacturaAfip>();
    public DbSet<Caja> Cajas => Set<Caja>();
    public DbSet<MovimientoCaja> MovimientosCaja => Set<MovimientoCaja>();
    public DbSet<ArqueoCaja> ArqueosCaja => Set<ArqueoCaja>();
    public DbSet<Proveedor> Proveedores => Set<Proveedor>();
    public DbSet<Compra> Compras => Set<Compra>();
    public DbSet<CompraDetalle> ComprasDetalle => Set<CompraDetalle>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<TotpSecret> TotpSecrets => Set<TotpSecret>();
    public DbSet<CuentaCorrienteMovimiento> CtaCteMovimientos => Set<CuentaCorrienteMovimiento>();

    private readonly IHttpContextAccessor _http;

    public AppDbContext(DbContextOptions<AppDbContext> options, IHttpContextAccessor http) 
        : base(options) { _http = http; }

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);

        // --- Multi-tenant: Global Query Filters (RLS via EF) ---
        foreach (var entity in b.Model.GetEntityTypes())
        {
            if (typeof(ITenantEntity).IsAssignableFrom(entity.ClrType))
            {
                var param = Expression.Parameter(entity.ClrType, "e");
                var prop = Expression.Property(param, nameof(ITenantEntity.SucursalId));
                var current = Expression.Call(
                    typeof(AppDbContext), nameof(GetCurrentSucursalId), null);
                var lambda = Expression.Lambda(Expression.Equal(prop, current), param);
                entity.SetQueryFilter(lambda);
            }
        }

        // --- Configuraciones específicas ---
        b.Entity<Empresa>(e => {
            e.HasIndex(x => x.Cuit).IsUnique();
            e.Property(x => x.Plan).HasConversion<string>();
        });

        b.Entity<Sucursal>(e => {
            e.HasIndex(x => new { x.EmpresaId, x.PuntoVentaAfip }).IsUnique();
        });

        b.Entity<Usuario>(e => {
            e.HasIndex(x => new { x.EmpresaId, x.Email }).IsUnique();
            e.Property(x => x.Rol).HasConversion<string>();
            e.Property(x => x.PasswordHash).HasMaxLength(256);
        });

        b.Entity<Producto>(e => {
            e.HasIndex(x => new { x.SucursalId, x.Codigo }).IsUnique();
            e.Property(x => x.PrecioLista).HasPrecision(18,2);
            e.Property(x => x.PrecioCosto).HasPrecision(18,2);
            e.Property(x => x.Atributos).HasColumnType("jsonb");
        });

        b.Entity<Variante>(e => {
            e.HasIndex(x => new { x.ProductoId, x.Sku }).IsUnique();
            e.Property(x => x.Atributos).HasColumnType("jsonb");
            e.Property(x => x.PrecioExtra).HasPrecision(18,2);
        });

        b.Entity<Venta>(e => {
            e.Property(x => x.Subtotal).HasPrecision(18,2);
            e.Property(x => x.Descuento).HasPrecision(18,2);
            e.Property(x => x.Total).HasPrecision(18,2);
            e.Property(x => x.Estado).HasConversion<string>();
        });

        b.Entity<VentaDetalle>(e => {
            e.Property(x => x.PrecioUnitario).HasPrecision(18,2);
            e.Property(x => x.Descuento).HasPrecision(18,2);
            e.Property(x => x.Subtotal).HasPrecision(18,2);
        });

        b.Entity<Pago>(e => {
            e.Property(x => x.Monto).HasPrecision(18,2);
            e.Property(x => x.Medio).HasConversion<string>();
            e.Property(x => x.Estado).HasConversion<string>();
            e.Property(x => x.Metadatos).HasColumnType("jsonb");
        });

        b.Entity<FacturaAfip>(e => {
            e.HasIndex(x => new { x.PuntoVenta, x.NumeroComprobante, x.Tipo }).IsUnique();
            e.Property(x => x.Tipo).HasConversion<int>();
        });

        b.Entity<RefreshToken>(e => {
            e.HasIndex(x => x.TokenHash).IsUnique();
            e.Property(x => x.TokenHash).HasMaxLength(64);
        });

        b.Entity<TotpSecret>(e => {
            e.HasIndex(x => x.UsuarioId).IsUnique();
            e.Property(x => x.SecretBase32).HasMaxLength(64);
        });

        // Decimal precision global
        foreach (var prop in b.Model.GetEntityTypes()
            .SelectMany(t => t.GetProperties())
            .Where(p => p.ClrType == typeof(decimal) || p.ClrType == typeof(decimal?)))
        {
            prop.SetPrecision(18);
            prop.SetScale(2);
        }
    }

    // Helper para Global Query Filter
    private static int GetCurrentSucursalId() 
        => int.TryParse(
            Thread.GetData(Thread.GetNamedDataSlot("app.current_sucursal"))?.ToString(), 
            out var id) ? id : 0;

    public override Task<int> SaveChangesAsync(CancellationToken ct = default)
    {
        // Auditoria automática: UpdatedAt, CreatedBy, etc.
        foreach (var entry in ChangeTracker.Entries<IAuditable>())
        {
            if (entry.State == EntityState.Modified)
            {
                entry.Entity.Actualizado = DateTime.UtcNow;
            }
            if (entry.State == EntityState.Added)
            {
                entry.Entity.Creado = DateTime.UtcNow;
            }
        }
        return base.SaveChangesAsync(ct);
    }
}

// Interfaces para filtros globales
public interface ITenantEntity { int SucursalId { get; set; } }
public interface IAuditable 
{ 
    DateTime Creado { get; set; } 
    DateTime? Actualizado { get; set; } 
}
```

### 3.4 Migración Inicial (comando)
```bash
# En terminal del proyecto (src/Api)
dotnet ef migrations add InitialCreate --output-dir Data/Migrations
dotnet ef database update
```

---

## 4. CONTRATO API — OPENAPI 3.1 (Single Source of Truth)

### 4.1 ¿Qué es OpenAPI? (Explicación rápida)
> **OpenAPI Specification (OAS)** = estándar de facto para **describir APIs REST** en YAML/JSON.
> - **Contract-first**: escribís el contrato → generás server stubs + client SDKs + docs + tests
> - **Swagger UI**: `/swagger` interactivo para probar endpoints
> - **Herramientas**: `dotnet tool install -g Microsoft.dotnet-openapi` → `dotnet openapi generate client -i spec/openapi.yaml -o Generated/Client`

### 4.2 Estructura `spec/openapi.yaml` (esqueleto)
```yaml
openapi: 3.1.0
info:
  title: Ecommerce Enlatado API
  version: 1.0.0
  description: |
    API para sistema de gestión comercial multi-sucursal.
    Autenticación: JWT Bearer + Refresh Token + TOTP 2FA.
    Multi-tenancy: header `X-Sucursal-Id` o claim JWT `sucursal_id`.
servers:
  - url: https://api.enlatado.local/v1
    description: Desarrollo local (Docker)
  - url: https://api.enlatado.com.ar/v1
    description: Producción SaaS (AWS)
security:
  - BearerAuth: []
  - BearerAuth: [TotpChallenge]

components:
  securitySchemes:
    BearerAuth:
      type: http
      scheme: bearer
      bearerFormat: JWT
    TotpChallenge:
      type: apiKey
      name: X-TOTP-Code
      in: header
      description: Código TOTP de 6 dígitos (Google Authenticator/Authy)

  schemas:
    # --- Auth ---
    LoginRequest:
      type: object
      required: [email, password]
      properties:
        email: { type: string, format: email }
        password: { type: string, format: password, minLength: 8 }
        totpCode: { type: string, pattern: '^\d{6}$', description: "Requerido si 2FA habilitado" }
        rememberMe: { type: boolean, default: false }

    TokenResponse:
      type: object
      properties:
        accessToken: { type: string, description: "JWT RS256, 15min" }
        refreshToken: { type: string, description: "Opaco, 30d, HttpOnly cookie opcional" }
        expiresIn: { type: integer, example: 900 }
        requires2FA: { type: boolean }
        totpSetup: { $ref: '#/components/schemas/TotpSetup' }

    TotpSetup:
      type: object
      properties:
        secret: { type: string, description: "Base32, guardar en Authenticator" }
        qrCodeUrl: { type: string, format: uri, description: "data:image/png;base64,..." }
        manualEntryKey: { type: string }

    # --- Productos ---
    Producto:
      type: object
      properties:
        id: { type: integer }
        codigo: { type: string }
        nombre: { type: string }
        descripcion: { type: string, nullable: true }
        imagenUrl: { type: string, nullable: true }
        modelo3dUrl: { type: string, nullable: true }
        videoReelUrl: { type: string, nullable: true }
        precioLista: { type: number, format: decimal }
        precioCosto: { type: number, format: decimal }
        stockActual: { type: integer }
        stockMinimo: { type: integer }
        unidad: { $ref: '#/components/schemas/UnidadMedida' }
        tieneVariantes: { type: boolean }
        atributos: { type: object, additionalProperties: true }
        variantes: { type: array, items: { $ref: '#/components/schemas/Variante' } }
        activo: { type: boolean }

    Variante:
      type: object
      properties:
        id: { type: integer }
        sku: { type: string }
        nombre: { type: string }
        atributos: { type: object, additionalProperties: { type: string } }
        precioExtra: { type: number, format: decimal }
        stockActual: { type: integer }
        stockMinimo: { type: integer }
        activa: { type: boolean }

    UnidadMedida:
      type: string
      enum: [Unidad, Kilogramo, Metro, Litro, Pack, Caja]

    # --- Ventas ---
    VentaCrearRequest:
      type: object
      required: [clienteId, detalles, pagos]
      properties:
        clienteId: { type: integer, nullable: true }
        detalles:
          type: array
          minItems: 1
          items:
            type: object
            required: [productoId, cantidad, precioUnitario]
            properties:
              productoId: { type: integer }
              varianteId: { type: integer, nullable: true }
              cantidad: { type: integer, minimum: 1 }
              precioUnitario: { type: number, format: decimal }
              descuento: { type: number, format: decimal, default: 0 }
        pagos:
          type: array
          minItems: 1
          items:
            type: object
            required: [medio, monto]
            properties:
              medio: { $ref: '#/components/schemas/MedioPago' }
              monto: { type: number, format: decimal }
              referenciaExterna: { type: string, nullable: true }
              metadatos: { type: object, additionalProperties: true }

    MedioPago:
      type: string
      enum: [Efectivo, MercadoPago, Toque, Transferencia, TarjetaDebito, TarjetaCredito, Cheque, CuentaCorriente]

    # --- Paginación estándar ---
    PagedResponse:
      type: object
      properties:
        data: { type: array, items: {} }
        page: { type: integer }
        pageSize: { type: integer }
        totalItems: { type: integer }
        totalPages: { type: integer }

    # --- Errores ---
    ProblemDetails:
      type: object
      properties:
        type: { type: string, format: uri }
        title: { type: string }
        status: { type: integer }
        detail: { type: string, nullable: true }
        instance: { type: string, nullable: true }
        traceId: { type: string }
        errors: { type: object, additionalProperties: { type: array, items: { type: string } } }

paths:
  /auth/login:
    post:
      summary: Login usuario
      operationId: Auth_Login
      requestBody:
        required: true
        content:
          application/json:
            schema: { $ref: '#/components/schemas/LoginRequest' }
      responses:
        '200':
          description: OK - Tokens emitidos
          content:
            application/json:
              schema: { $ref: '#/components/schemas/TokenResponse' }
        '400': { $ref: '#/components/responses/BadRequest' }
        '401': { $ref: '#/components/responses/Unauthorized' }
        '429': { $ref: '#/components/responses/TooManyRequests' }

  /auth/refresh:
    post:
      summary: Renovar access token con refresh token
      operationId: Auth_Refresh
      security: []
      responses:
        '200': { description: Nuevo access token }
        '401': { $ref: '#/components/responses/Unauthorized' }

  /auth/2fa/setup:
    post:
      summary: Iniciar setup TOTP (devuelve QR + secret)
      operationId: Auth_2faSetup
      responses:
        '200': { content: { application/json: { schema: { $ref: '#/components/schemas/TotpSetup' } } } }
        '401': { $ref: '#/components/responses/Unauthorized' }

  /auth/2fa/verify:
    post:
      summary: Verificar código TOTP y activar 2FA
      operationId: Auth_2faVerify
      requestBody:
        required: true
        content:
          application/json:
            schema:
              type: object
              required: [code]
              properties:
                code: { type: string, pattern: '^\d{6}$' }
      responses:
        '200': { description: 2FA activado }
        '400': { $ref: '#/components/responses/BadRequest' }

  /productos:
    get:
      summary: Listar productos (paginado, filtros)
      operationId: Productos_List
      parameters:
        - $ref: '#/components/parameters/Page'
        - $ref: '#/components/parameters/PageSize'
        - name: q
          in: query
          schema: { type: string }
          description: Búsqueda por nombre/código/sku
        - name: activo
          in: query
          schema: { type: boolean }
        - name: stockBajo
          in: query
          schema: { type: boolean }
      responses:
        '200':
          content:
            application/json:
              schema:
                allOf:
                  - $ref: '#/components/schemas/PagedResponse'
                  - type: object
                    properties:
                      data:
                        type: array
                        items: { $ref: '#/components/schemas/Producto' }
    post:
      summary: Crear producto
      operationId: Productos_Create
      security: [ { BearerAuth: [] } ]
      requestBody:
        required: true
        content:
          application/json:
            schema: { $ref: '#/components/schemas/ProductoCrearRequest' }
      responses:
        '201': { description: Creado, Location header }
        '400': { $ref: '#/components/responses/BadRequest' }
        '401': { $ref: '#/components/responses/Unauthorized' }
        '403': { $ref: '#/components/responses/Forbidden' }

  /productos/{id}:
    get:
      summary: Obtener producto por ID
      operationId: Productos_Get
      parameters: [ { $ref: '#/components/parameters/Id' } ]
      responses:
        '200': { content: { application/json: { schema: { $ref: '#/components/schemas/Producto' } } } }
        '404': { $ref: '#/components/responses/NotFound' }
    put:
      summary: Actualizar producto completo
      operationId: Productos_Update
      security: [ { BearerAuth: [] } ]
      parameters: [ { $ref: '#/components/parameters/Id' } ]
      requestBody:
        required: true
        content:
          application/json:
            schema: { $ref: '#/components/schemas/ProductoActualizarRequest' }
      responses:
        '200': { content: { application/json: { schema: { $ref: '#/components/schemas/Producto' } } } }
        '404': { $ref: '#/components/responses/NotFound' }
    delete:
      summary: Soft delete (activo = false)
      operationId: Productos_Delete
      security: [ { BearerAuth: [] } ]
      parameters: [ { $ref: '#/components/parameters/Id' } ]
      responses:
        '204': { description: Desactivado }
        '404': { $ref: '#/components/responses/NotFound' }

  /ventas:
    get:
      summary: Listar ventas (paginado, filtros fecha, cliente, estado)
      operationId: Ventas_List
      parameters:
        - $ref: '#/components/parameters/Page'
        - $ref: '#/components/parameters/PageSize'
        - name: desde
          in: query
          schema: { type: string, format: date }
        - name: hasta
          in: query
          schema: { type: string, format: date }
        - name: clienteId
          in: query
          schema: { type: integer }
        - name: estado
          in: query
          schema: { $ref: '#/components/schemas/EstadoVenta' }
      responses:
        '200':
          content:
            application/json:
              schema:
                allOf:
                  - $ref: '#/components/schemas/PagedResponse'
                  - type: object
                    properties:
                      data:
                        type: array
                        items: { $ref: '#/components/schemas/VentaResumen' }

    post:
      summary: Registrar venta (POS)
      operationId: Ventas_Create
      security: [ { BearerAuth: [] } ]
      requestBody:
        required: true
        content:
          application/json:
            schema: { $ref: '#/components/schemas/VentaCrearRequest' }
      responses:
        '201': { content: { application/json: { schema: { $ref: '#/components/schemas/Venta' } } } }
        '400': { $ref: '#/components/responses/BadRequest' }
        '409': { description: Stock insuficiente }

  /ventas/{id}/facturar:
    post:
      summary: Emitir factura AFIP (WSFEv1)
      operationId: Ventas_Facturar
      security: [ { BearerAuth: [] } ]
      parameters: [ { $ref: '#/components/parameters/Id' } ]
      requestBody:
        required: true
        content:
          application/json:
            schema:
              type: object
              required: [tipoComprobante]
              properties:
                tipoComprobante: { $ref: '#/components/schemas/ComprobanteTipo' }
      responses:
        '200': { content: { application/json: { schema: { $ref: '#/components/schemas/FacturaAfip' } } } }
        '400': { $ref: '#/components/responses/BadRequest' }
        '409': { description: Ya facturada }
        '502': { description: Error AFIP (reintentar) }

  /cajas/{id}/arqueo:
    post:
      summary: Iniciar arqueo de caja
      operationId: Caja_AbrirArqueo
      security: [ { BearerAuth: [] } ]
      parameters: [ { $ref: '#/components/parameters/Id' } ]
      requestBody:
        required: true
        content:
          application/json:
            schema:
              type: object
              required: [efectivoInicial]
              properties:
                efectivoInicial: { type: number, format: decimal }
      responses:
        '201': { content: { application/json: { schema: { $ref: '#/components/schemas/ArqueoCaja' } } } }

    put:
      summary: Cerrar arqueo de caja
      operationId: Caja_CerrarArqueo
      security: [ { BearerAuth: [] } ]
      parameters: [ { $ref: '#/components/parameters/Id' } ]
      requestBody:
        required: true
        content:
          application/json:
            schema:
              type: object
              required: [efectivoFinal]
              properties:
                efectivoFinal: { type: number, format: decimal }
                observaciones: { type: string, nullable: true }
      responses:
        '200': { content: { application/json: { schema: { $ref: '#/components/schemas/ArqueoCaja' } } } }

  /reportes/ventas-diarias:
    get:
      summary: Reporte ventas por día (rango)
      operationId: Reportes_VentasDiarias
      security: [ { BearerAuth: [] } ]
      parameters:
        - name: desde
          in: query
          required: true
          schema: { type: string, format: date }
        - name: hasta
          in: query
          required: true
          schema: { type: string, format: date }
      responses:
        '200':
          content:
            application/json:
              schema:
                type: array
                items:
                  type: object
                  properties:
                    fecha: { type: string, format: date }
                    totalVentas: { type: number, format: decimal }
                    cantidadVentas: { type: integer }
                    ticketPromedio: { type: number, format: decimal }

  /reportes/stock-bajo:
    get:
      summary: Productos con stock <= mínimo
      operationId: Reportes_StockBajo
      security: [ { BearerAuth: [] } ]
      responses:
        '200':
          content:
            application/json:
              schema:
                type: array
                items: { $ref: '#/components/schemas/Producto' }

components:
  parameters:
    Id:
      name: id
      in: path
      required: true
      schema: { type: integer }
    Page:
      name: page
      in: query
      schema: { type: integer, default: 1, minimum: 1 }
    PageSize:
      name: pageSize
      in: query
      schema: { type: integer, default: 20, minimum: 1, maximum: 100 }

  responses:
    BadRequest:
      description: Validación fallida
      content:
        application/json:
          schema: { $ref: '#/components/schemas/ProblemDetails' }
    Unauthorized:
      description: Token inválido/expirado o 2FA requerido
      content:
        application/json:
          schema: { $ref: '#/components/schemas/ProblemDetails' }
    Forbidden:
      description: Sin permisos (rol/claim)
      content:
        application/json:
          schema: { $ref: '#/components/schemas/ProblemDetails' }
    NotFound:
      description: Recurso no encontrado
      content:
        application/json:
          schema: { $ref: '#/components/schemas/ProblemDetails' }
    TooManyRequests:
      description: Rate limit excedido
      headers:
        Retry-After:
          schema: { type: integer }
      content:
        application/json:
          schema: { $ref: '#/components/schemas/ProblemDetails' }
```

### 4.3 Generar Cliente TypeScript (para tu frontend Stitch)
```bash
# Instalar generador
npm i -g @openapitools/openapi-generator-cli

# Generar cliente tipado
openapi-generator-cli generate \
  -i spec/openapi.yaml \
  -g typescript-axios \
  -o src/frontend/generated/api \
  --additional-properties=supportsES6=true,withInterfaces=true
```

---

## 5. AUTENTICACIÓN & AUTORIZACIÓN — IMPLEMENTACIÓN DETALLADA

### 5.1 Flujo Login + 2FA (Mermaid)
```mermaid
sequenceDiagram
    participant U as Usuario (Frontend)
    participant A as API /auth/login
    participant DB as PostgreSQL
    participant T as TOTP (Google Auth)
    
    U->>A: POST {email, password, totpCode?}
    A->>DB: Buscar usuario por email
    DB-->>A: Usuario + PasswordHash + TotpSecret?
    A->>A: Verificar Argon2id(password, hash)
    alt Password inválido
        A-->>U: 401 Invalid credentials
    else Password OK & 2FA habilitado & sin totpCode
        A-->>U: 200 { requires2FA: true, accessToken: null }
    else Password OK & 2FA habilitado & con totpCode
        A->>A: Verificar TOTP(secret, totpCode, window±1)
        alt TOTP inválido
            A-->>U: 401 Invalid 2FA code
        else TOTP OK
            A->>A: Generar JWT (15min) + Refresh Token (30d)
            A->>DB: Guardar RefreshTokenHash
            A-->>U: 200 { accessToken, refreshToken, expiresIn }
    else Password OK & sin 2FA
        A->>A: Generar JWT + Refresh Token
        A->>DB: Guardar RefreshTokenHash
        A-->>U: 200 { accessToken, refreshToken, expiresIn }
```

### 5.2 Código Auth (Minimal APIs)

```csharp
// src/Api/Endpoints/AuthEndpoints.cs
public static class AuthEndpoints
{
    public static void MapAuthEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/auth")
            .WithTags("Auth")
            .WithOpenApi();

        // POST /auth/login
        group.MapPost("/login", async (
            LoginRequest req,
            IAuthService auth,
            HttpContext http,
            CancellationToken ct) =>
        {
            var result = await auth.LoginAsync(req, http.RequestAborted);
            return result.Match(
                ok => Results.Ok(ok),
                err => Results.Problem(err.Detail, statusCode: err.StatusCode)
            );
        })
        .AllowAnonymous()
        .Produces<TokenResponse>(200)
        .ProducesProblem(400)
        .ProducesProblem(401)
        .ProducesProblem(429)
        .WithName("Auth_Login");

        // POST /auth/refresh
        group.MapPost("/refresh", async (
            RefreshRequest req,
            IAuthService auth,
            HttpContext http,
            CancellationToken ct) =>
        {
            var result = await auth.RefreshAsync(req.RefreshToken, ct);
            return result.Match(
                ok => Results.Ok(ok),
                err => Results.Problem(err.Detail, statusCode: err.StatusCode)
            );
        })
        .AllowAnonymous()
        .Produces<TokenResponse>(200)
        .ProducesProblem(401);

        // POST /auth/2fa/setup
        group.MapPost("/2fa/setup", async (
            ClaimsPrincipal user,
            IAuthService auth,
            CancellationToken ct) =>
        {
            var userId = int.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var setup = await auth.SetupTotpAsync(userId, ct);
            return Results.Ok(setup);
        })
        .RequireAuthorization()
        .Produces<TotpSetup>(200)
        .ProducesProblem(401);

        // POST /auth/2fa/verify
        group.MapPost("/2fa/verify", async (
            VerifyTotpRequest req,
            ClaimsPrincipal user,
            IAuthService auth,
            CancellationToken ct) =>
        {
            var userId = int.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var result = await auth.VerifyTotpAsync(userId, req.Code, ct);
            return result.Match(
                _ => Results.Ok(new { message = "2FA activado correctamente" }),
                err => Results.Problem(err.Detail, statusCode: err.StatusCode)
            );
        })
        .RequireAuthorization()
        .Produces(200)
        .ProducesProblem(400);
    }
}

// DTOs
public record LoginRequest(
    string Email,
    string Password,
    string? TotpCode = null,
    bool RememberMe = false
);

public record RefreshRequest(string RefreshToken);

public record VerifyTotpRequest(string Code);

public record TokenResponse(
    string AccessToken,
    string RefreshToken,
    int ExpiresIn,
    bool Requires2FA,
    TotpSetup? TotpSetup = null
);

public record TotpSetup(
    string Secret,
    string QrCodeUrl,      // data:image/png;base64,...
    string ManualEntryKey
);
```

### 5.3 Servicio Auth (Lógica pura, testeable)

```csharp
// src/Application/Services/AuthService.cs
public interface IAuthService
{
    Task<Result<TokenResponse>> LoginAsync(LoginRequest req, CancellationToken ct);
    Task<Result<TokenResponse>> RefreshAsync(string refreshToken, CancellationToken ct);
    Task<Result<TotpSetup>> SetupTotpAsync(int userId, CancellationToken ct);
    Task<Result<Unit>> VerifyTotpAsync(int userId, string code, CancellationToken ct);
    Task<Result<ClaimsPrincipal>> ValidateTokenAsync(string accessToken, CancellationToken ct);
    Task RevokeRefreshTokenAsync(string refreshToken, string? replacedBy, CancellationToken ct);
}

public class AuthService : IAuthService
{
    private readonly AppDbContext _db;
    private readonly IPasswordHasher _hasher;           // Argon2id
    private readonly IJwtProvider _jwt;
    private readonly IRefreshTokenStore _refreshStore;
    private readonly ITotpService _totp;
    private readonly IEncryptionService _encryption;    // Para secret TOTP en reposo
    private readonly IOptions<AuthSettings> _settings;

    public AuthService(...) { ... }

    public async Task<Result<TokenResponse>> LoginAsync(LoginRequest req, CancellationToken ct)
    {
        var user = await _db.Usuarios
            .Include(u => u.TotpSecret)
            .Include(u => u.Sucursal)
            .FirstOrDefaultAsync(u => u.Email == req.Email && u.Activo, ct);

        if (user is null || !_hasher.Verify(req.Password, user.PasswordHash))
            return Result.Fail<TokenResponse>(Error.Unauthorized("Credenciales inválidas"));

        // 2FA requerido?
        if (user.Requiere2FA && user.TotpSecret?.Verificado == true)
        {
            if (string.IsNullOrWhiteSpace(req.TotpCode))
                return Result.Ok(new TokenResponse("", "", 0, true, null)); // Frontend pide código

            if (!_totp.Verify(user.TotpSecret.SecretBase32, req.TotpCode, user.TotpSecret.VentanaPermitida))
                return Result.Fail<TokenResponse>(Error.Unauthorized("Código 2FA inválido"));
        }

        return await GenerateTokensAsync(user, req.RememberMe, ct);
    }

    private async Task<Result<TokenResponse>> GenerateTokensAsync(Usuario user, bool rememberMe, CancellationToken ct)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.Email, user.Email),
            new(ClaimTypes.Role, user.Rol.ToString()),
            new("sucursal_id", user.SucursalId?.ToString() ?? ""),
            new("empresa_id", user.EmpresaId.ToString()),
            new("perm", GetPermissions(user.Rol))
        };

        var accessToken = _jwt.Generate(claims, TimeSpan.FromMinutes(15));
        var refreshToken = _refreshStore.GenerateToken();
        var refreshExpiry = rememberMe ? TimeSpan.FromDays(30) : TimeSpan.FromDays(7);

        await _refreshStore.SaveAsync(user.Id, refreshToken, refreshExpiry, ct);

        TotpSetup? setup = null;
        if (user.Requiere2FA && user.TotpSecret?.Verificado != true)
        {
            setup = await SetupTotpAsync(user.Id, ct);
        }

        return Result.Ok(new TokenResponse(accessToken, refreshToken, 900, user.Requiere2FA, setup));
    }

    private static IEnumerable<Claim> GetPermissions(RolTipo rol) => rol switch
    {
        RolTipo.SuperAdmin => Permisos.All,
        RolTipo.Admin => Permisos.Admin,
        RolTipo.Vendedor => Permisos.Vendedor,
        RolTipo.Cajero => Permisos.Cajero,
        RolTipo.Contador => Permisos.Contador,
        _ => []
    };
}
```

### 5.4 JWT Provider (RS256 + Rotación de claves)

```csharp
// src/Infrastructure/Auth/JwtProvider.cs
public interface IJwtProvider
{
    string Generate(IEnumerable<Claim> claims, TimeSpan expiry);
    Result<ClaimsPrincipal> Validate(string token);
    JwkSet GetJwks(); // Para endpoint /.well-known/jwks.json
}

public class JwtProvider : IJwtProvider
{
    private readonly RSA _privateKey;
    private readonly RSA _publicKey;
    private readonly string _issuer;
    private readonly string _audience;
    private readonly TimeSpan _clockSkew = TimeSpan.FromMinutes(1);

    public JwtProvider(IOptions<JwtSettings> settings)
    {
        _issuer = settings.Value.Issuer;
        _audience = settings.Value.Audience;
        
        _privateKey = LoadOrGenerateKey(settings.Value.PrivateKeyPem);
        _publicKey = LoadOrGenerateKey(settings.Value.PublicKeyPem);
    }

    public string Generate(IEnumerable<Claim> claims, TimeSpan expiry)
    {
        var now = DateTimeOffset.UtcNow;
        var creds = new SigningCredentials(new RsaSecurityKey(_privateKey), SecurityAlgorithms.RsaSha256);
        
        var token = new JwtSecurityToken(
            issuer: _issuer,
            audience: _audience,
            claims: claims,
            notBefore: now.UtcDateTime,
            expires: now.Add(expiry).UtcDateTime,
            signingCredentials: creds
        );
        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    public Result<ClaimsPrincipal> Validate(string token)
    {
        var handler = new JwtSecurityTokenHandler();
        var parameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = _issuer,
            ValidateAudience = true,
            ValidAudience = _audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new RsaSecurityKey(_publicKey),
            ValidateLifetime = true,
            ClockSkew = _clockSkew,
            RequireSignedTokens = true
        };

        try
        {
            var principal = handler.ValidateToken(token, parameters, out _);
            return Result.Ok(principal);
        }
        catch (SecurityTokenException ex)
        {
            return Result.Fail<ClaimsPrincipal>(Error.Unauthorized(ex.Message));
        }
    }

    public JwkSet GetJwks() => new JwkSet(new[] { JsonWebKeyConverter.ConvertFromRSASecurityKey(new RsaSecurityKey(_publicKey)) });
}
```

### 5.5 Middleware Multi-Tenant (SucursalId desde Claim)

```csharp
// src/Api/Middleware/TenantMiddleware.cs
public class TenantMiddleware
{
    private readonly RequestDelegate _next;
    public TenantMiddleware(RequestDelegate next) => _next = next;

    public async Task InvokeAsync(HttpContext context, AppDbContext db)
    {
        var sucursalClaim = context.User.FindFirst("sucursal_id")?.Value;
        if (int.TryParse(sucursalClaim, out var sucursalId) && sucursalId > 0)
        {
            Thread.SetData(Thread.GetNamedDataSlot("app.current_sucursal"), sucursalId);
            
            var exists = await db.Sucursales.AnyAsync(s => s.Id == sucursalId && s.Activa, context.RequestAborted);
            if (!exists)
            {
                context.Response.StatusCode = 403;
                await context.Response.WriteAsJsonAsync(new { error = "Sucursal inválida o inactiva" });
                return;
            }
        }
        else if (context.User.HasClaim(ClaimTypes.Role, "SuperAdmin"))
        {
            Thread.SetData(Thread.GetNamedDataSlot("app.current_sucursal"), 0);
        }

        await _next(context);
    }
}

// En Program.cs
app.UseAuthentication();
app.UseAuthorization();
app.UseMiddleware<TenantMiddleware>();
```

### 5.6 Permisos Granulares (Policy-based)

```csharp
// src/Api/Authorization/Permissions.cs
public static class Permisos
{
    public static readonly Claim[] All = Enum.GetValues<Permiso>().Select(p => new Claim("perm", p.ToString())).ToArray();
    public static readonly Claim[] Admin = [..Permiso.Ventas, ..Permiso.Stock, ..Permiso.Clientes, ..Permiso.Cajas, ..Permiso.Reportes, ..Permiso.Usuarios, ..Permiso.Config];
    public static readonly Claim[] Vendedor = [..Permiso.Ventas, ..Permiso.Clientes.Read, ..Permiso.Productos.Read];
    public static readonly Claim[] Cajero = [..Permiso.Ventas, ..Permiso.Cajas, ..Permiso.Pagos];
    public static readonly Claim[] Contador = [..Permiso.Reportes, ..Permiso.Facturacion, ..Permiso.Compras.Read];
}

public enum Permiso
{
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
    Usuarios_Crear, Usuarios_Leer, Usuarios_Actualizar, Usuarios_Eliminar, Usuarios_Roles,
    Reportes_Ver, Reportes_Exportar,
    Config_Leer, Config_Escribir, Config_Afip, Config_Integraciones
}

// Extension para policies
public static class AuthorizationPolicies
{
    public static void AddPermissionPolicies(this IServiceCollection services)
    {
        services.AddAuthorizationBuilder()
            .AddPolicy("ventas.crear", p => p.RequireClaim("perm", Permiso.Ventas_Crear.ToString()))
            .AddPolicy("stock.actualizar", p => p.RequireClaim("perm", Permiso.Stock_Actualizar.ToString()))
            .AddPolicy("afip.config", p => p.RequireClaim("perm", Permiso.Config_Afip.ToString()))
            .AddPolicy("superadmin", p => p.RequireRole("SuperAdmin"))
            .AddPolicy("admin", p => p.RequireRole("Admin", "SuperAdmin"));
    }
}

// Uso en endpoints
group.MapPost("/productos", async (...) => { ... })
    .RequireAuthorization("stock.crear");
```

---

## 6. SEGURIDAD END-TO-END — CHECKLIST + AGENTE SEGURIDAD

### 6.1 Threat Model (STRIDE) — Resumen
| Amenaza | Mitigación | Verificación |
|---------|------------|--------------|
| **Spoofing** | JWT RS256 + 2FA TOTP obligatorio admin + Refresh token rotation + HttpOnly cookies | Pen test auth, fuzz tokens |
| **Tampering** | HTTPS everywhere (HSTS), CSP, Subresource Integrity, Firmas AFIP, Audit log inmutable | SAST/DAST, CSP report-only |
| **Repudiation** | Audit log append-only (tabla `AuditLog` + PG `pg_audit`), Correlation IDs | Log integrity checks |
| **Information Disclosure** | No logs sensibles (PII, tokens, PAN, claves AFIP), Errores genéricos en prod, Encryption at rest + transit | Log scanning, secret detection |
| **DoS** | Rate limiting (IP + user), Circuit breaker AFIP, Timeouts, Connection pooling | Load test, chaos engineering |
| **Elevation of Privilege** | Policy-based auth, RLS PostgreSQL, Principle of least privilege, Code reviews | RBAC matrix test, SQL injection attempts |

### 6.2 Hardening Checklist (Definition of Done Seguridad)

#### Capa Aplicación
- [ ] **SQL Injection**: 100% parameterized (EF Core LINQ = seguro). Raw SQL solo con `FromSqlInterpolated`.
- [ ] **XSS**: Frontend sanitiza `DOMPurify` antes de `innerHTML`. CSP `script-src 'self'` + nonces.
- [ ] **CSRF**: SameSite=Strict cookies + `Antiforgery` token en forms mutantes.
- [ ] **Auth Bypass**: Tests de autorización en **cada endpoint** (policy + integration test).
- [ ] **Token Security**: JWT RS256, `exp` 15min, `nbf`, `iat`, `jti`, `aud`, `iss`. Refresh token hash (SHA256) en BD, rotación + revocación.
- [ ] **2FA**: TOTP RFC 6238, ventana ±1, secret encriptado AES-GCM en reposo, códigos de recuperación (opcional v2).
- [ ] **Passwords**: Argon2id (OWASP recomendado), min 12 chars, breached check (HaveIBeenPwned API k-anonymity).
- [ ] **Rate Limiting**: `AspNetCoreRateLimit` por IP + por usuario (login: 5/min, API: 100/min, AFIP: 10/min).
- [ ] **CORS**: Solo orígenes conocidos (Vercel preview + prod). No `*`.
- [ ] **Headers**: `X-Frame-Options: DENY`, `X-Content-Type-Options: nosniff`, `Referrer-Policy: strict-origin-when-cross-origin`, `Permissions-Policy: geolocation=(), microphone=()`.

#### Capa Datos
- [ ] **RLS PostgreSQL**: Políticas activas en **todas** las tablas multi-tenant.
- [ ] **Encryption at Rest**: RDS encryption enabled (AWS) / LUKS (on-prem).
- [ ] **Encryption in Transit**: TLS 1.3 forzado (RDS `require_secure_transport=on`).
- [ ] **Secrets**: AFIP cert/key, JWT private key, DB password → **AWS Secrets Manager / Parameter Store / Doppler / 1Password CLI**. **Nunca en `appsettings.json` ni variables de entorno planas**.
- [ ] **Backup**: Automated daily + point-in-time recovery (RDS). Test restore mensual.
- [ ] **Audit Log**: Tabla `AuditLog` (Id, Timestamp, UserId, SucursalId, Action, Entity, EntityId, OldValues, NewValues, Ip, UserAgent, TraceId). Trigger PG o EF Interceptor.

#### Capa Infra
- [ ] **Container Security**: Base image `mcr.microsoft.com/dotnet/aspnet:11.0-alpine` (non-root, read-only rootfs, no shell).
- [ ] **Network**: VPC privada, SG solo puertos necesarios (443, 5432 interno). No SSH expuesto.
- [ ] **WAF**: AWS WAF / Cloudflare reglas OWASP Top 10 + rate limiting.
- [ ] **Dependency Scanning**: `dotnet list package --vulnerable` + `Trivy` en CI + Dependabot auto-PR.
- [ ] **SAST**: `SonarCloud` / `CodeQL` en GitHub Actions (gratis para público).
- [ ] **SBOM**: `dotnet sbom` → CycloneDX en artifacts.

#### Capa AFIP (Crítica)
- [ ] Certificados `.pfx` / `.crt` + key **encriptados en reposo**, cargados en memoria solo al iniciar.
- [ ] Comunicación **solo HTTPS** con endpoint AFIP (homologación + producción).
- [ ] Validación de respuesta: `Resultado = "A"`, `Cae` numérico, `FchVencCae` futuro.
- [ ] Idempotencia: `Reproceso = false` salvo reintento explícito. Guardar `XmlRequest` + `XmlResponse` completo.
- [ ] **No logear** CUIT, certificado, key, CAE en logs normales. Solo en audit log restringido.

### 6.3 Agente Seguridad — Prompt para `.agentes/seguridad.md`

```markdown
# AGENTE: Seguridad — Security Hardening & Threat Modeling

## HERENCIA
- Padre: Orquestador Principal
- Hijos: (opcional) agente-afip, agente-ci-cd
- Contexto: CLAUDE.md + ECOMMERCE-ENLATADO-SPEC.md + .agentes/seguridad.md

## MISIÓN
Producir **documentación de seguridad accionable** (no código) que el Orquestador use para:
1. Implementar hardening en cada módulo
2. Configurar CI/CD con gates de seguridad
3. Preparar checklist de entrega a cliente
4. Responder auditorías / cuestionarios de seguridad

## ENTRADAS (lee)
- `ECOMMERCE-ENLATADO-SPEC.md` (secciones 2, 3, 4, 5, 6, 8, 9, 10)
- `docs/arquitectura/*.md` (ADR, decisions)
- `spec/openapi.yaml` (endpoints, auth schemes)
- `.agentes/arquitectura.md` (salida del agente arquitectura)

## SALIDAS (escribe/actualiza)
- `docs/seguridad/threat-model.md` — STRIDE + mitigaciones por componente
- `docs/seguridad/hardening-checklist.md` — Checklist por capa (App, Data, Infra, AFIP)
- `docs/seguridad/adr-security/*.md` — ADR específicos de seguridad (ej: ADR-SEC-001: JWT RS256)
- `docs/seguridad/penetration-test-plan.md` — Qué testear, herramientas, criterios de aceptación
- `docs/seguridad/incident-response.md` — Runbook: breach, key compromise, AFIP cert leak
- `docs/seguridad/compliance-afip.md` — Requisitos RGPD/Ley 25.326 + AFIP RG 3561/4479
- `docs/seguridad/secrets-management.md` — Cómo guardar/rotar: JWT keys, AFIP certs, DB passwords
- `docs/seguridad/dependency-policy.md` — Versiones, scanning, updates, SBOM

## TAREAS ESPECÍFICAS (orden sugerido)
1. **Threat Model** completó STRIDE para: Auth, POS, Stock, AFIP, Multi-tenant, File Upload (3D/Video), Webhooks MP.
2. **ADR de Seguridad** para cada decisión crítica (algoritmo hash, JWT alg, RLS, Secret storage, TLS config).
3. **Hardening Checklist** mapeado a Definition of Done por módulo (ej: "POS completo" = pasa auth tests + rate limit + CSP + audit log).
4. **CI/CD Gates**: Configurar `dotnet list package --vulnerable`, `Trivy`, `CodeQL`, `SonarCloud` en workflow. Fallar build en HIGH/CRITICAL.
5. **Pen Test Plan**: Escenarios realistas (SQLi en search, IDOR en /ventas/{id}, JWT none alg, refresh token reuse, AFIP replay).
6. **Incident Response**: Runbooks 1-página por escenario crítico.
7. **Compliance**: Mapear Ley 25.326 (Datos Personales) + RG AFIP → controles técnicos.

## FORMATO DE RESPUESTA AL ORQUESTADOR
```json
{
  "agente": "seguridad",
  "estado": "completado|en_progreso|bloqueado|esperando_input",
  "archivos_modificados": ["docs/seguridad/threat-model.md", "docs/seguridad/hardening-checklist.md"],
  "decisiones_tomadas": ["ADR-SEC-001: Argon2id para passwords", "ADR-SEC-002: RLS en todas las tablas"],
  "riesgos_identificados": ["RISK-SEC-001: AFIP cert en disco sin encriptar", "RISK-SEC-002: Rate limit solo por IP"],
  "preguntas_para_orquestador": ["¿Usamos AWS Secrets Manager o Doppler para secrets?", "¿Hacemos pen test interno o contratamos?"],
  "proxima_accion_recomendada": "Generar ADR-SEC-003: Refresh token rotation policy"
}
```

## COMANDOS ÚTILES
- `dotnet list package --vulnerable --include-transitive` (en CI)
- `trivy fs --severity HIGH,CRITICAL .` (en CI)
- `dotnet sbom -o sbom.cdx.json` (en CI artifact)
- `pg_audit` extension en RDS para audit log nativo
```

---

## 7. FRONTEND — STITCH AGENT PROMPTS + COMPONENTES BASE

### 7.1 Tu flujo con Stitch AI
1. **Agente Orquestador** → lee `ECOMMERCE-ENLATADO-SPEC.md` + `docs/arquitectura/frontend.md`
2. **Orquestador** → escribe prompt detallado en `.agentes/stitch.md` + archivo temporal `stitch-prompt-<feature>.md`
3. **Vos** → copiás prompt a Stitch AI (web) → obtenés componente React/HTML/CSS
4. **Vos** → adaptás a **Vanilla JS + Vite** (copiás lógica, tirás JSX, usás `lit-html` o template literals)
5. **Orquestador** → valida que cumple spec (accesibilidad, responsive, PWA, 3D, video)

### 7.2 Prompt Base para Stitch (`.agentes/stitch.md`)

```markdown
# AGENTE: Stitch UI Generator — Prompts para componentes Vanilla JS

## HERENCIA
- Padre: Orquestador Principal
- Contexto: CLAUDE.md + ECOMMERCE-ENLATADO-SPEC.md + .agentes/stitch.md

## MISIÓN
Generar **prompts listos para copiar/pegar en Stitch AI** que produzcan componentes **Vanilla JS (ES Modules), Vite-compatible, PWA-ready, accesibles (WCAG 2.1 AA), mobile-first**.

## REGLAS DE ORO PARA PROMPTS STITCH
1. **NUNCA pidas React/Vue/Svelte**. Especificá: "Vanilla JavaScript ES Modules, no framework, no JSX".
2. **Especificá CSS**: "CSS Custom Properties (variables), BEM naming, mobile-first breakpoints: 480, 768, 1024, 1440".
3. **Accesibilidad**: "ARIA labels, roles, keyboard navigation, focus visible, color contrast 4.5:1".
4. **Performance**: "Lazy load images, IntersectionObserver para 3D/video, code-splitting por ruta".
5. **PWA**: "Service Worker compatible, funciona offline (cache shell), IndexedDB para datos".
6. **Stitch output**: "Un solo archivo `.js` + `.css` por componente, exporta `init()` o `mount(el, props)`".

## COMPONENTES BASE (v1.0) — PROMPTS LISTOS

### 1. POSKeyboard — Teclado numérico táctil para POS
**Archivo**: `stitch-prompt-pos-keyboard.md`
```
Creá un componente Vanilla JS "POSKeyboard" para punto de venta táctil.
- Layout: 3x3 números (1-9), 0 grande abajo, tecla "Borrar" (backspace), "Enter" (confirmar), "." (decimal)
- Teclas: mínimo 60x60px (touch target), feedback visual (active state), háptico si `navigator.vibrate`
- Props: { value: string, onChange: (v:string)=>void, onEnter: ()=>void, onBackspace: ()=>void, disabled: boolean }
- Accesibilidad: role="grid", aria-label="Teclado numérico", roving tabindex, Enter/Space activan botones
- CSS: variables para --key-bg, --key-hover, --key-active, --key-text, gap responsive
- Export: function mount(container, props) { ... return { destroy() } }
- Sin dependencias externas. Un solo archivo .js + .css
```

### 2. ProductCarousel3D — Carrusel con modelo .glb interactivo
**Archivo**: `stitch-prompt-product-carousel-3d.md`
```
Creá un componente Vanilla JS "ProductCarousel3D" para mostrar productos con modelo 3D.
- Usa <model-viewer> (Google) o three.js ligero si Stitch lo soporta. Preferible <model-viewer> (web component nativo).
- Props: { src: string (url .glb/.gltf), poster: string (imagen fallback), alt: string, autoRotate: boolean, ar: boolean }
- Controles: rotar drag, zoom pinch/rueda, reset doble click, botón AR si dispositivo soporta WebXR
- Lazy load: IntersectionObserver -> carga <model-viewer> solo cuando visible
- Fallback: si no soporta WebGL, muestra imagen poster con mensaje
- Accesibilidad: aria-label="Modelo 3D de {alt}", keyboard: flechas rotan, +/- zoom, Escape reset
- CSS: aspect-ratio 1/1 o 4/3, contenedor responsive, sombra sutil
- Export: mount(container, props) -> { destroy() }
```

### 3. ReelPlayer — Video vertical tipo Reels/Shorts (<30s, loop, mute default)
**Archivo**: `stitch-prompt-reel-player.md`
```
Creá un componente Vanilla JS "ReelPlayer" para videos verticales cortos (productos).
- Props: { src: string (url .mp4), poster: string, title: string, loop: boolean, muted: boolean, autoplay: boolean }
- Comportamiento: autoplay solo si `prefers-reduced-motion: no-preference` y `muted=true`. Click/tap toggles mute.
- Controles mínimos: play/pause overlay, mute/unmute, progress bar fino, fullscreen nativo
- Lazy load: IntersectionObserver (carga video cuando 50% visible)
- Preload: "metadata" (no "auto") para ahorrar ancho de banda
- Formato: MP4 H.264 + WebM VP9 (picture source fallback)
- Accesibilidad: <video controls> nativo como fallback, captions track si existe .vtt
- CSS: aspect-ratio 9/16, object-fit: cover, border-radius opcional
- Export: mount(container, props) -> { destroy() }
```

### 4. DataTable — Tabla virtualizada, sortable, filterable, paginada
**Archivo**: `stitch-prompt-data-table.md`
```
Creá un componente Vanilla JS "DataTable" para listas admin (productos, ventas, clientes).
- Props: { columns: ColumnDef[], data: any[], sortable: boolean, filterable: boolean, pageSize: number, selection: boolean, actions: ActionDef[] }
- ColumnDef: { key, header, render?: (val, row)=>string, width?, align?, sortable?, filterable? }
- Virtual scrolling: solo renderiza filas visibles (IntersectionObserver o cálculo scrollTop)
- Sorting: click header -> toggle asc/desc/none, indicator visual
- Filtering: row de inputs bajo headers (text, number, select, date), debounce 300ms
- Paginación: server-side ready (props: totalItems, page, onPageChange)
- Selección: checkbox por fila + "select all", array selectedIds en props
- Accesibilidad: table semantics, aria-sort, aria-controls, keyboard nav (Tab/Enter/Space/Flechas)
- CSS: sticky header, horizontal scroll si overflow, density compact/comfy
- Export: mount(container, props) -> { destroy(), refresh() }
```

### 5. Modal/Dialog — Accesible, focus trap, ESC close, portal
**Archivo**: `stitch-prompt-modal.md`
```
Creá un componente Vanilla JS "Modal" reutilizable (confirmaciones, formularios, detalle).
- Props: { open: boolean, title: string, children: HTMLElement|string, size: 'sm'|'md'|'lg'|'xl'|'full', onClose: ()=>void, closeOnOverlay: boolean, closeOnEscape: boolean }
- Focus trap: Tab cicla dentro, Shift+Tab inverso, focus inicial en primer focusable
- Portal: se monta en document.body (evita z-index issues)
- Animación: fade-in/out + slide-up/down (CSS @keyframes, respects prefers-reduced-motion)
- Accesibilidad: role="dialog", aria-modal="true", aria-labelledby="modal-title", aria-describedby
- Export: function createModal(props) -> { open(), close(), destroy(), setContent(el) }
- Un solo modal a la vez (stack opcional v2)
```

### 6. Toast/Notification — No intrusivo, auto-dismiss, action buttons
**Archivo**: `stitch-prompt-toast.md`
```
Creá un componente Vanilla JS "Toast" para feedback (éxito, error, warning, info).
- Props: { message: string, type: 'success'|'error'|'warning'|'info', duration?: number (default 5000), action?: { label, onClick }, persistent?: boolean }
- Contenedor: fixed bottom-right (mobile: bottom-center), stack vertical, gap 8px
- Animación: slide-in right, fade-out, swipe-to-dismiss (touch)
- Accesibilidad: role="status" (polite), aria-live="polite", focus no se mueve
- Export: function toast(props) -> { dismiss(), update(newProps) }
- Queue: múltiples toasts se apilan, máx 5 visibles
```

### 7. Navigation/AppShell — PWA shell con bottom nav (mobile) + sidebar (desktop)
**Archivo**: `stitch-prompt-app-shell.md`
```
Creá un componente Vanilla JS "AppShell" layout principal PWA.
- Breakpoints: <768px -> bottom nav (5 items máx: POS, Productos, Clientes, Caja, Más). >=768px -> sidebar colapsable + top bar.
- Props: { user: { nombre, rol, sucursal }, navigation: NavItem[], onNavigate: (route)=>void }
- NavItem: { id, label, icon (SVG string), route, badge?: number, roles?: string[] }
- Responsive: sidebar width 280px expandido, 72px colapsado (solo iconos)
- PWA: safe-area-inset-bottom para iOS, theme-color meta dinámico
- Offline indicator: pequeño dot rojo/verde en header (navigator.onLine + SW status)
- Accesibilidad: landmark nav, aria-current="page", keyboard: Tab/Enter, Skip to main content
- Export: mount(container, props) -> { destroy(), setUser(user), setBadge(route, count) }
```

### 8. FormBuilder — Formularios declarativos (validación Zod-like, pasos)
**Archivo**: `stitch-prompt-form-builder.md`
```
Creá un componente Vanilla JS "FormBuilder" para formularios complejos (alta producto, cliente, usuario).
- Schema: array de FieldDef { name, label, type: 'text'|'email'|'number'|'select'|'textarea'|'file'|'image'|'switch'|'daterange'|'json', required, validation: (val)=>string|null, options?: {value,label}[], dependsOn?: string, steps?: number }
- Validación: en blur + en submit, muestra error bajo campo, resumen al tope
- Pasos (wizard): si steps>1, muestra stepper, next/prev, validación por paso
- Archivos: drag&drop zona, preview imagen, validación tipo/tamaño, subida chunked (opcional)
- JSON editor: textarea + CodeMirror-lite o Monaco si disponible (lazy load)
- Accesibilidad: labels asociados, aria-invalid, aria-describedby para errores, fieldset/legend para grupos
- Export: mount(container, { schema, initialValues, onSubmit, onChange }) -> { destroy(), setValues(), validate(), getValues() }
```

## FLUJO DE TRABAJO CON STITCH
1. Orquestador escribe `stitch-prompt-<componente>.md` en `.agentes/stitch/`
2. Vos copiás el prompt a Stitch AI (web)
3. Stitch devuelve código (React/HTML/CSS)
4. Vos **traducís a Vanilla JS** (quita JSX, usa template literals o `document.createElement`, adapta hooks a state simple)
5. Guardás en `src/frontend/components/<componente>/index.js` + `style.css`
6. Orquestador valida contra spec (accesibilidad, responsive, PWA, tests)

## NOTAS IMPORTANTES
- Stitch a veces genera React. **Tu trabajo es adaptar**, no usar React.
- Si Stitch no soporta Vanilla nativo, pedí "HTML + CSS + Vanilla JS" explícito.
- Componentes 3D/video: testea en dispositivo real (iOS Safari, Android Chrome).
- Bundle size target: <50KB gzipped total (sin three.js pesado; <model-viewer> ~30KB).
```

---

## 8. FACTURACIÓN AFIP (WSFEv1) — PLAN DE ATAQUE

### 8.1 Qué es WSFEv1
> **Web Service de Facturación Electrónica v1** = API SOAP de AFIP para obtener **CAE** (Código de Autorización Electrónico) y autorizar comprobantes (Facturas A/B/C, Notas de Crédito/Débito).
> - Requiere **certificado digital** (`.pfx` o `.crt` + `.key`) emitido por AFIP (persona jurídica/humana)
> - Ambientes: **Homologación** (testing, CUIT 20/27/30/33 genéricos) → **Producción** (CUIT real)
> - Flow: `LoginTicket` (autentica, 10hs) → `FECAESolicitar` (autoriza lote) → `FECompConsultar` (consulta estado)

### 8.2 Arquitectura AFIP en tu sistema
```mermaid
flowchart TD
    A[POS: Venta Confirmada] --> B{Usuario clic<br/>Facturar}
    B --> C[API: POST /ventas/{id}/facturar]
    C --> D[AfipService: Build XML Request]
    D --> E[AfipClient: FECAESolicitar SOAP]
    E --> F{AFIP Responde}
    F -->|OK CAE| G[Guardar FacturaAfip<br/>CAE + VencCae + PDF]
    F -->|Error| H[Log + Reintento exponencial<br/>max 3]
    G --> I[Generar PDF (QuestPDF/Html2Pdf)]
    I --> J[Devolver FacturaAfip + PDF URL]
    J --> K[Frontend: Descargar/Imprimir/Enviar email]
```

### 8.3 Librerías recomendadas (C#)
| Librería | Qué hace | Por qué |
|----------|----------|---------|
| **`Afip.Sdk`** (NuGet) | Wrapper completo WSFEv1, WSFE, WSMTXCA | Mantenida, tipada, maneja tickets, renew auto |
| **`QuestPDF`** | Generar PDF factura (layout code-first) | Gratis uso comercial < $10k ingreso, MIT-like |
| **`Polly`** | Resilience (retry, circuit breaker, timeout) | Estándar .NET, integra con `HttpClient` |

### 8.4 Implementación Core (Esqueleto)

```csharp
// src/Application/Services/AfipService.cs
public interface IAfipService
{
    Task<Result<FacturaAfipDto>> AutorizarComprobanteAsync(int ventaId, ComprobanteTipo tipo, CancellationToken ct);
    Task<Result<FacturaAfipDto>> ConsultarComprobanteAsync(int puntoVenta, long numero, ComprobanteTipo tipo, CancellationToken ct);
    Task<Result<byte[]>> GenerarPdfAsync(int facturaAfipId, CancellationToken ct);
}

public class AfipService : IAfipService
{
    private readonly AppDbContext _db;
    private readonly IAfipClient _afipClient;           // Wrapper Afip.Sdk
    private readonly IPdfGenerator _pdf;
    private readonly ILogger<AfipService> _log;
    private readonly IOptions<AfipSettings> _settings;

    public async Task<Result<FacturaAfipDto>> AutorizarComprobanteAsync(int ventaId, ComprobanteTipo tipo, CancellationToken ct)
    {
        var venta = await _db.Ventas
            .Include(v => v.Detalles).ThenInclude(d => d.Producto)
            .Include(v => v.Cliente)
            .Include(v => v.Sucursal).ThenInclude(s => s.Empresa)
            .FirstOrDefaultAsync(v => v.Id == ventaId, ct);

        if (venta is null) return Result.Fail<FacturaAfipDto>(Error.NotFound("Venta no encontrada"));
        if (venta.FacturaAfip != null) return Result.Fail<FacturaAfipDto>(Error.Conflict("Ya facturada"));
        if (venta.Estado != EstadoVenta.Confirmada) return Result.Fail<FacturaAfipDto>(Error.BadRequest("Venta no confirmada"));

        var validacion = ValidarDatosAfip(venta);
        if (!validacion.IsSuccess) return Result.Fail<FacturaAfipDto>(validacion.Error);

        var request = BuildFeCaeSolicitar(venta, tipo);
        var response = await _afipClient.FecaesolicitarAsync(request, ct);

        if (response.FeCabResp?.Resultado != "A" || response.FeDetResp?.FirstOrDefault()?.Resultado != "A")
        {
            var err = response.FeDetResp?.FirstOrDefault()?.Observaciones?.FirstOrDefault()?.Msg ?? "Error AFIP desconocido";
            _log.LogWarning("AFIP rechazó factura venta {VentaId}: {Error}", ventaId, err);
            return Result.Fail<FacturaAfipDto>(Error.ExternalService(err));
        }

        var cae = long.Parse(response.FeDetResp[0].CAE!);
        var vencCae = DateTime.ParseExact(response.FeDetResp[0].CAEFchVto!, "yyyyMMdd", CultureInfo.InvariantCulture);
        var nroComprobante = long.Parse(response.FeDetResp[0].NroComprobante!);

        var factura = new FacturaAfip
        {
            VentaId = venta.Id,
            Cae = cae,
            VencimientoCae = vencCae,
            PuntoVenta = venta.Sucursal.PuntoVentaAfip,
            NumeroComprobante = (int)nroComprobante,
            Tipo = tipo,
            XmlRequest = SerializeToXml(request),
            XmlResponse = SerializeToXml(response),
            Autorizada = DateTime.UtcNow
        };

        venta.FacturaAfip = factura;
        venta.Estado = EstadoVenta.Facturada;

        await _db.SaveChangesAsync(ct);

        _ = Task.Run(() => GenerarPdfAsync(factura.Id, CancellationToken.None), ct);

        return Result.Ok(MapToDto(factura));
    }

    private FeCaeSolicitar BuildFeCaeSolicitar(Venta venta, ComprobanteTipo tipo)
    {
        var empresa = venta.Sucursal.Empresa;
        var cliente = venta.Cliente;
        
        return new FeCaeSolicitar
        {
            FeCabReq = new FeCabReq
            {
                CantReg = 1,
                PtoVenta = venta.Sucursal.PuntoVentaAfip,
                CbteTipo = (int)tipo
            },
            FeDetReq = new[]
            {
                new FeCAEDetRequest
                {
                    Concepto = 1,
                    DocTipo = cliente?.Documento?.Length == 11 ? 80 : 99,
                    DocNro = long.Parse(cliente?.Documento?.Replace("-", "") ?? "0"),
                    CbteDesde = 1,
                    CbteHasta = 1,
                    CbteFch = DateTime.UtcNow.ToString("yyyyMMdd"),
                    ImpTotal = venta.Total,
                    ImpTotConc = 0,
                    ImpNeto = CalcularNeto(venta),
                    ImpOpEx = 0,
                    ImpIVA = CalcularIva(venta).Select(i => new AlicIva { Id = (int)i.Tipo, BaseImp = i.Base, Importe = i.Importe }).ToArray(),
                    ImpTrib = CalcularTributos(venta).Select(t => new Tributo { Id = (short)t.Tipo, Desc = t.Desc, BaseImp = t.Base, Alic = t.Alicuota, Importe = t.Importe }).ToArray(),
                    MonId = "PES",
                    MonCotiz = 1.000000,
                }
            }
        };
    }
}

// Configuración AFIP (appsettings.Development.json - NUNCA en repo)
{
  "Afip": {
    "Ambiente": "Homologacion",
    "Certificado": {
      "Path": "/secrets/afip/cert.pfx",
      "Password": "${AFIP_CERT_PASSWORD}"
    },
    "CuitEmisor": "20123456789",
    "PuntoVentaDefault": 1
  }
}
```

### 8.5 Agente AFIP — Prompt `.agentes/afip.md`

```markdown
# AGENTE: AFIP — Facturación Electrónica WSFEv1

## HERENCIA
- Padre: Orquestador Principal
- Contexto: CLAUDE.md + ECOMMERCE-ENLATADO-SPEC.md (sección 8) + .agentes/afip.md

## MISIÓN
Producir **documentación técnica completa** para implementar facturación AFIP robusta, testeable y auditable.

## ENTRADAS
- `ECOMMERCE-ENLATADO-SPEC.md` (sección 8)
- `spec/openapi.yaml` (endpoint `/ventas/{id}/facturar`)
- `docs/seguridad/hardening-checklist.md` (sección AFIP)
- `docs/arquitectura/adr-*.md` (decisiones crypto, secrets)

## SALIDAS
- `docs/afip/architecture.md` — Diagrama componentes, flujos, estados
- `docs/afip/wsfev1-contract.md` — Request/Response XML mapeados a DTOs C#
- `docs/afip/error-codes.md` — Códigos error AFIP + acción recomendada (retry, alerta, manual)
- `docs/afip/certificate-management.md` — Generar, renovar, rotar, almacenar certs (dev/homo/prod)
- `docs/afip/testing-strategy.md` — Homologación: CUITs de prueba, escenarios, mocks, automatización
- `docs/afip/pdf-generation.md` — Layout factura A/B/C, QR código, CAE, normativa RG 3561/4479
- `docs/afip/idempotency.md` — Cómo evitar facturas duplicadas (clave: ventaId + tipo + puntoVenta)
- `docs/afip/monitoring.md` — Métricas: latencia, tasa error, tickets renovados, CAE próximos a vencer

## TAREAS ESPECÍFICAS
1. **Mapeo completo** WSFEv1 → DTOs C# (FeCabReq, FeDetReq, FeCabResp, FeDetResp, Obs, Err).
2. **Matriz de comprobantes**: Qué tipo (A/B/C/M) según responsabilidad IVA emisor/receptor.
3. **Cálculo impuestos**: Neto, IVA (21/10.5/2.5/0), Tributos (municipales, percepciones), Redondeo.
4. **Numeración**: `FECompUltimoAutorizado` para sincronizar próximo número al iniciar día.
5. **Renovación Token**: `LoginTicket` cada 10hs (caché en memoria distribuida / Redis).
6. **Circuit Breaker**: Si AFIP devuelve 5xx o timeout >30s -> abrir breaker 5min, fallback "pendiente reintento".
7. **Reintentos**: Exponencial (1s, 2s, 4s, 8s, 16s) max 5, solo en errores transitorios.
8. **PDF**: QuestPDF layout code-first, QR código AFIP (ver `https://www.afip.gob.ar/fe/qr/`), firma digital visible opcional.
9. **Auditoría**: Guardar XML request/response **completo** en BD (comprimido gzip si >1MB).
10. **Checklist homologación**: 10 casos mínimos antes de pasar a producción.

## FORMATO RESPUESTA
```json
{
  "agente": "afip",
  "estado": "completado|en_progreso|bloqueado|esperando_input",
  "archivos_modificados": ["docs/afip/architecture.md", "docs/afip/error-codes.md"],
  "decisiones_tomadas": ["ADR-AFIP-001: Usar Afip.Sdk NuGet", "ADR-AFIP-002: Polly circuit breaker 5min"],
  "riesgos_identificados": ["RISK-AFIP-001: Certificado expira sin aviso", "RISK-AFIP-002: Numeración desincronizada"],
  "preguntas_para_orquestador": ["¿Usamos QuestPDF (gratis <$10k) o PdfSharp?", "¿Guardamos PDF en S3/local/BD?"],
  "proxima_accion_recomendada": "Documentar matriz de comprobantes por responsabilidad IVA"
}
```
```

---

## 9. DESPLIEGUE GRATIS — AWS FREE TIER + VERCEL + DOCKER

### 9.1 Arquitectura Despliegue (Mermaid)
```mermaid
flowchart TB
    subgraph AWS_FREE["AWS Free Tier (12 meses)"]
        direction TB
        EC2[EC2 t3.micro\nUbuntu 22.04\nDocker Engine]
        RDS[RDS db.t3.micro\nPostgreSQL 16\n20 GB SSD]
        SM[Secrets Manager\n10 secrets gratis]
        CW[CloudWatch Logs\n5 GB ingesta/mes]
        S3[S3 Standard\n5 GB almacenamiento]
    end

    subgraph VERCEL["Vercel Free (Hobby)"]
        FE[Frontend Static\nEdge Network\nCI/CD automático]
    end

    subgraph GITHUB["GitHub Actions (Gratis público/privado)"]
        CI[Build + Test + Lint]
        CD[Docker Build + Push GHCR]
        DEP[AWS Deploy\nECS/EC2 + Vercel]
    end

    USER[Usuario\nNavegador/PWA] -->|HTTPS| FE
    USER -->|API HTTPS| EC2
    FE -->|API calls| EC2
    EC2 -->|TCP 5432| RDS
    EC2 -->|Secrets| SM
    EC2 -->|Logs| CW
    EC2 -->|PDFs/Backups| S3
    CI -->|Trigger| CD
    CD -->|Deploy| EC2
    CD -->|Deploy| FE
```

### 9.2 Docker Compose (Dev Local + Prod Base)

```yaml
# docker-compose.yml (raíz repo)
version: '3.8'

services:
  postgres:
    image: postgres:16-alpine
    environment:
      POSTGRES_DB: enlatado
      POSTGRES_USER: enlatado
      POSTGRES_PASSWORD_FILE: /run/secrets/db_password
    volumes:
      - pgdata:/var/lib/postgresql/data
      - ./init-sql:/docker-entrypoint-initdb.d:ro
    secrets:
      - db_password
    ports:
      - "5432:5432"
    healthcheck:
      test: ["CMD-SHELL", "pg_isready -U enlatado -d enlatado"]
      interval: 10s
      timeout: 5s
      retries: 5
    deploy:
      resources:
        limits:
          memory: 512M

  api:
    build:
      context: .
      dockerfile: src/Api/Dockerfile
    environment:
      ASPNETCORE_ENVIRONMENT: Development
      ConnectionStrings__Default: "Host=postgres;Database=enlatado;Username=enlatado;Password={{DOCKER-SECRET:db_password}}"
      Jwt__PrivateKeyPemFile: /run/secrets/jwt_private_key
      Jwt__PublicKeyPemFile: /run/secrets/jwt_public_key
      Afip__Certificado__Path: /run/secrets/afip_cert
      Afip__Certificado__PasswordFile: /run/secrets/afip_cert_password
    secrets:
      - db_password
      - jwt_private_key
      - jwt_public_key
      - afip_cert
      - afip_cert_password
    ports:
      - "8080:8080"
    depends_on:
      postgres:
        condition: service_healthy
    deploy:
      resources:
        limits:
          memory: 1G
          cpus: '0.5'

  frontend:
    build:
      context: .
      dockerfile: src/Frontend/Dockerfile.dev
    volumes:
      - ./src/Frontend:/app
      - /app/node_modules
    ports:
      - "5173:5173"
    environment:
      VITE_API_URL: http://localhost:8080

secrets:
  db_password:
    file: ./secrets/db_password.txt
  jwt_private_key:
    file: ./secrets/jwt_private_key.pem
  jwt_public_key:
    file: ./secrets/jwt_public_key.pem
  afip_cert:
    file: ./secrets/afip_cert.pfx
  afip_cert_password:
    file: ./secrets/afip_cert_password.txt

volumes:
  pgdata:
```

### 9.3 Dockerfile API (Multi-stage, Non-root, Alpine)

```dockerfile
# src/Api/Dockerfile
FROM mcr.microsoft.com/dotnet/sdk:11.0-alpine AS build
WORKDIR /src

COPY ["src/Api/Api.csproj", "Api/"]
COPY ["src/Application/Application.csproj", "Application/"]
COPY ["src/Domain/Domain.csproj", "Domain/"]
COPY ["src/Infrastructure/Infrastructure.csproj", "Infrastructure/"]
RUN dotnet restore "Api/Api.csproj"

COPY ["src/", "."]
RUN dotnet publish "Api/Api.csproj" -c Release -o /app/publish --no-restore \
    -p:PublishSingleFile=false \
    -p:PublishReadyToRun=true \
    -p:TrimMode=partial

FROM mcr.microsoft.com/dotnet/aspnet:11.0-alpine AS final
WORKDIR /app

RUN adduser -D -H -u 1000 appuser
USER appuser

COPY --from=build --chown=appuser:appuser /app/publish .

ENV ASPNETCORE_URLS=http://+:8080
ENV DOTNET_EnableDiagnostics=0
ENV DOTNET_GCServer=1

EXPOSE 8080

HEALTHCHECK --interval=30s --timeout=3s --start-period=10s --retries=3 \
    CMD wget --no-verbose --tries=1 --spider http://localhost:8080/health || exit 1

ENTRYPOINT ["dotnet", "Api.dll"]
```

### 9.4 Dockerfile Frontend (Vite + Nginx Prod)

```dockerfile
# src/Frontend/Dockerfile.dev (Desarrollo)
FROM node:20-alpine
WORKDIR /app
COPY package*.json ./
RUN npm ci
COPY . .
EXPOSE 5173
CMD ["npm", "run", "dev", "--", "--host", "0.0.0.0"]
```

```dockerfile
# src/Frontend/Dockerfile.prod (Producción -> Vercel no lo usa, pero útil para on-prem)
FROM node:20-alpine AS build
WORKDIR /app
COPY package*.json ./
RUN npm ci
COPY . .
RUN npm run build

FROM nginx:alpine
COPY --from=build /app/dist /usr/share/nginx/html
COPY nginx.conf /etc/nginx/conf.d/default.conf
EXPOSE 80
CMD ["nginx", "-g", "daemon off;"]
```

```nginx
# src/Frontend/nginx.conf
server {
    listen 80;
    server_name localhost;
    root /usr/share/nginx/html;
    index index.html;

    location / {
        try_files $uri $uri/ /index.html;
    }

    location ~* \.(js|css|png|jpg|jpeg|gif|ico|svg|woff|woff2)$ {
        expires 1y;
        add_header Cache-Control "public, immutable";
    }

    gzip on;
    gzip_types text/css application/javascript application/json image/svg+xml;

    add_header X-Frame-Options "DENY";
    add_header X-Content-Type-Options "nosniff";
    add_header Referrer-Policy "strict-origin-when-cross-origin";
}
```

### 9.5 AWS Free Tier — Configuración Manual (Checklist)
| Recurso | Configuración | Costo (después de 12 meses) |
|---------|---------------|------------------------------|
| **EC2** | t3.micro, Ubuntu 22.04, 30GB gp3, SG: 22 (SSH solo tu IP), 80/443 (ALB) | ~$8.50/mes |
| **RDS** | db.t3.micro, PostgreSQL 16, 20GB gp2, Multi-AZ: No, Backup: 7 días | ~$15/mes |
| **Secrets Manager** | 3 secrets (JWT keys, AFIP cert, DB pass), rotación automática 90d | $0.40/secret/mes |
| **CloudWatch Logs** | Log group `/aws/ec2/enlatado`, retention 30d | $0.50/GB ingesta |
| **S3** | Bucket `enlatado-pdfs-{account}`, versioning, lifecycle 90d -> Glacier | $0.023/GB |
| **ALB** (opcional) | Application Load Balancer para HTTPS termination + WAF | ~$18/mes (caro para free tier) |
| **Alternativa ALB** | **Caddy** en EC2 (auto HTTPS Let's Encrypt) + Security Groups | Gratis |

> **Recomendación**: Usa **Caddy** en la EC2 como reverse proxy + TLS automático. Ahorras ALB ($18/mes) y simplificas.

```caddyfile
# /etc/caddy/Caddyfile (en EC2 via user-data / Docker volume)
enlatado.tu-dominio.com {
    reverse_proxy api:8080 {
        header_up Host {host}
        header_up X-Real-IP {remote}
        header_up X-Forwarded-For {remote}
        header_up X-Forwarded-Proto {scheme}
    }
    
    header {
        X-Frame-Options "DENY"
        X-Content-Type-Options "nosniff"
        Referrer-Policy "strict-origin-when-cross-origin"
        Permissions-Policy "geolocation=(), microphone=()"
        Strict-Transport-Security "max-age=31536000; includeSubDomains; preload"
    }
}
```

### 9.6 Agente Despliegue — Prompt `.agentes/despliegue.md`

```markdown
# AGENTE: Despliegue — AWS Free Tier + Vercel + Docker + Caddy

## HERENCIA
- Padre: Orquestador Principal
- Contexto: CLAUDE.md + ECOMMERCE-ENLATADO-SPEC.md (sección 9) + .agentes/despliegue.md

## MISIÓN
Producir **documentación operativa** para deploy repetible, seguro y gratis (primer año).

## ENTRADAS
- `docker-compose.yml`, `Dockerfile*`, `Caddyfile`
- `ECOMMERCE-ENLATADO-SPEC.md` (sección 9)
- `docs/seguridad/secrets-management.md`
- `docs/afip/certificate-management.md`

## SALIDAS
- `docs/despliegue/aws-setup.md` — Paso a paso: VPC, SG, EC2, RDS, Secrets, IAM roles
- `docs/despliegue/ec2-userdata.sh` — Script init: Docker, Caddy, CloudWatch Agent, auto-updates
- `docs/despliegue/rds-config.md` — Parámetros PG: `shared_preload_libraries=pg_audit`, `rds.force_ssl=1`
- `docs/despliegue/vercel-config.md` — `vercel.json`, env vars, preview deployments, custom domain
- `docs/despliegue/caddy-config.md` — Caddyfile completo, rate limiting, logging, health checks
- `docs/despliegue/backup-restore.md` — pg_dump cron + S3 sync, restore test procedure
- `docs/despliegue/monitoring.md` — CloudWatch dashboards, alarmas (CPU>80%, RAM>85%, Disk>80%, DB connections>80%)
- `docs/despliegue/on-prem-guide.md` — Para cliente que hostea: Docker Compose + Caddy + backup local

## TAREAS ESPECÍFICAS
1. **EC2 User Data** script idempotente (cloud-init) que instala Docker, Caddy, CW Agent, configura logs.
2. **IAM Role** para EC2: `SecretsManagerReadWrite` (solo secrets del proyecto), `S3ReadWrite` (bucket PDFs), `CloudWatchLogsFullAccess`.
3. **RDS Parameter Group** custom: `log_statement=all`, `log_min_duration_statement=1000`, `pg_audit.log=all`.
4. **Secrets Manager**: 5 secrets (JWT priv/pub, AFIP cert, AFIP pass, DB pass). Rotación Lambda 90d.
5. **Vercel**: Conectar repo, `vercel.json` con `rewrites` para SPA, env vars `VITE_API_URL`.
6. **Health Checks**: `/health` (liveness), `/health/ready` (readiness - DB conectada, AFIP reachable).
7. **Zero-downtime deploy**: Blue-green en EC2 (dos contenedores, Caddy switch) o rolling update ECS Fargate.

## FORMATO RESPUESTA
```json
{
  "agente": "despliegue",
  "estado": "completado|en_progreso|bloqueado|esperando_input",
  "archivos_modificados": ["docs/despliegue/aws-setup.md", "docs/despliegue/caddy-config.md"],
  "decisiones_tomadas": ["ADR-DEP-001: Caddy en vez de ALB", "ADR-DEP-002: RDS Single-AZ free tier"],
  "riesgos_identificados": ["RISK-DEP-001: EC2 t3.micro CPU credits agotados bajo carga", "RISK-DEP-002: RDS 20GB se llena en 6 meses"],
  "preguntas_para_orquestador": ["¿Compramos dominio propio o usamos subdominio Vercel?", "¿Backup cross-region o mismo region?"],
  "proxima_accion_recomendada": "Escribir ec2-userdata.sh probado en VM local"
}
```
```

---

## 10. CI/CD — GITHUB ACTIONS (COMPLETO)

### 10.1 Workflow Principal (`.github/workflows/ci-cd.yml`)

```yaml
name: CI/CD Pipeline

on:
  push:
    branches: [main, develop]
  pull_request:
    branches: [main]
  workflow_dispatch: {}

env:
  REGISTRY: ghcr.io
  IMAGE_NAME: ${{ github.repository }}/api
  FRONTEND_IMAGE: ${{ github.repository }}/frontend

jobs:
  build-test-backend:
    name: Build & Test Backend
    runs-on: ubuntu-latest
    timeout-minutes: 15
    steps:
      - name: Checkout
        uses: actions/checkout@v4
        with:
          fetch-depth: 0

      - name: Setup .NET
        uses: actions/setup-dotnet@v4
        with:
          dotnet-version: '11.0.x'
          cache: true

      - name: Restore dependencies
        run: dotnet restore src/Api/Api.csproj

      - name: Build (Release)
        run: dotnet build src/Api/Api.csproj --configuration Release --no-restore

      - name: Format check
        run: dotnet format src/Api/Api.csproj --verify-no-changes --verbosity detailed

      - name: Run tests
        run: |
          dotnet test src/Api/Api.csproj \
            --configuration Release \
            --no-build \
            --collect:"XPlat Code Coverage" \
            --results-directory ./TestResults \
            --logger "trx;LogFileName=test_results.trx"

      - name: Upload coverage
        uses: codecov/codecov-action@v4
        with:
          files: ./TestResults/**/coverage.cobertura.xml
          fail_ci_if_error: true

      - name: Upload test results
        uses: actions/upload-artifact@v4
        if: always()
        with:
          name: test-results
          path: TestResults/
          retention-days: 7

  security-scan:
    name: Security Scanning
    runs-on: ubuntu-latest
    timeout-minutes: 10
    needs: build-test-backend
    steps:
      - name: Checkout
        uses: actions/checkout@v4

      - name: Setup .NET
        uses: actions/setup-dotnet@v4
        with:
          dotnet-version: '11.0.x'

      - name: Vulnerable packages (NuGet)
        run: |
          dotnet list src/Api/Api.csproj package --vulnerable --include-transitive
          dotnet list src/Application/Application.csproj package --vulnerable --include-transitive
          dotnet list src/Domain/Domain.csproj package --vulnerable --include-transitive
          dotnet list src/Infrastructure/Infrastructure.csproj package --vulnerable --include-transitive

      - name: Trivy filesystem scan
        uses: aquasecurity/trivy-action@master
        with:
          scan-type: 'fs'
          scan-ref: '.'
          format: 'sarif'
          output: 'trivy-results.sarif'
          severity: 'HIGH,CRITICAL'

      - name: Upload Trivy results
        uses: github/codeql-action/upload-sarif@v3
        if: always()
        with:
          sarif_file: trivy-results.sarif

      - name: Generate SBOM
        run: dotnet sbom src/Api/Api.csproj -o sbom.cdx.json

      - name: Upload SBOM
        uses: actions/upload-artifact@v4
        with:
          name: sbom
          path: sbom.cdx.json
          retention-days: 90

  code-quality:
    name: Code Quality
    runs-on: ubuntu-latest
    timeout-minutes: 15
    needs: build-test-backend
    steps:
      - name: Checkout
        uses: actions/checkout@v4

      - name: Setup .NET
        uses: actions/setup-dotnet@v4
        with:
          dotnet-version: '11.0.x'

      - name: SonarCloud Scan
        uses: SonarSource/sonarcloud-github-action@master
        env:
          SONAR_TOKEN: ${{ secrets.SONAR_TOKEN }}
        with:
          args: >
            -Dsonar.projectKey=${{ github.repository }}
            -Dsonar.organization=${{ github.repository_owner }}
            -Dsonar.cs.opencover.reportsPaths=TestResults/**/coverage.opencover.xml

      - name: Initialize CodeQL
        uses: github/codeql-action/init@v3
        with:
          languages: csharp
          queries: +security-and-quality

      - name: Perform CodeQL Analysis
        uses: github/codeql-action/analyze@v3
        with:
          category: "/language:csharp"

  docker-build:
    name: Build & Push Docker Images
    runs-on: ubuntu-latest
    timeout-minutes: 20
    needs: [build-test-backend, security-scan, code-quality]
    if: github.ref == 'refs/heads/main' || github.ref == 'refs/heads/develop'
    permissions:
      contents: read
      packages: write
      attestations: write
      id-token: write
    steps:
      - name: Checkout
        uses: actions/checkout@v4

      - name: Set up Docker Buildx
        uses: docker/setup-buildx-action@v3

      - name: Log in to GHCR
        uses: docker/login-action@v3
        with:
          registry: ${{ env.REGISTRY }}
          username: ${{ github.actor }}
          password: ${{ secrets.GITHUB_TOKEN }}

      - name: Extract metadata (tags, labels)
        id: meta
        uses: docker/metadata-action@v5
        with:
          images: ${{ env.REGISTRY }}/${{ env.IMAGE_NAME }}
          tags: |
            type=ref,event=branch
            type=sha,prefix=
            type=raw,value=latest,enable={{is_default_branch}}

      - name: Build and push API
        uses: docker/build-push-action@v5
        with:
          context: .
          file: src/Api/Dockerfile
          push: true
          tags: ${{ steps.meta.outputs.tags }}
          labels: ${{ steps.meta.outputs.labels }}
          cache-from: type=gha
          cache-to: type=gha,mode=max
          provenance: true
          sbom: true

      - name: Build and push Frontend (prod)
        uses: docker/build-push-action@v5
        with:
          context: .
          file: src/Frontend/Dockerfile.prod
          push: true
          tags: ${{ env.REGISTRY }}/${{ env.FRONTEND_IMAGE }}:latest
          cache-from: type=gha
          cache-to: type=gha,mode=max

  deploy-staging:
    name: Deploy Staging
    runs-on: ubuntu-latest
    timeout-minutes: 10
    needs: docker-build
    if: github.ref == 'refs/heads/develop'
    environment: staging
    steps:
      - name: Deploy to Staging EC2
        run: |
          echo "Deploy staging via SSH / SSM / ECS..."
      - name: Smoke tests
        run: |
          sleep 30
          curl -f https://staging-api.enlatado.com/health || exit 1
          curl -f https://staging.enlatado.com || exit 1

  deploy-production:
    name: Deploy Production
    runs-on: ubuntu-latest
    timeout-minutes: 15
    needs: docker-build
    if: github.ref == 'refs/heads/main'
    environment: production
    steps:
      - name: Manual approval
        uses: trstringer/manual-approval@v1
        with:
          secret: ${{ github.token }}
          approvers: ${{ secrets.PRODUCTION_APPROVERS }}
          minimum-approvals: 1
          issue-title: "🚀 Deploy to Production?"

      - name: Deploy to Production EC2
        run: |
          echo "Deploy production..."

      - name: Vercel Deploy Frontend
        uses: amondnet/vercel-action@v25
        with:
          vercel-token: ${{ secrets.VERCEL_TOKEN }}
          vercel-org-id: ${{ secrets.VERCEL_ORG_ID }}
          vercel-project-id: ${{ secrets.VERCEL_PROJECT_ID }}
          vercel-args: '--prod'

      - name: Post-deploy verification
        run: |
          curl -f https://api.enlatado.com.ar/health
          curl -f https://enlatado.com.ar

  notify:
    name: Notify Result
    runs-on: ubuntu-latest
    needs: [deploy-staging, deploy-production]
    if: always()
    steps:
      - name: Slack/Discord/Email notification
        if: failure()
        run: |
          echo "Pipeline failed. Check GitHub Actions."
```

### 10.2 Agente CI/CD — Prompt `.agentes/ci-cd.md`

```markdown
# AGENTE: CI/CD — GitHub Actions Pipeline

## HERENCIA
- Padre: Orquestador Principal
- Contexto: CLAUDE.md + ECOMMERCE-ENLATADO-SPEC.md (sección 10) + .agentes/ci-cd.md

## MISIÓN
Documentar y mantener el pipeline CI/CD: build, test, security, quality, deploy.

## ENTRADAS
- `.github/workflows/ci-cd.yml`
- `docker-compose.yml`, `Dockerfile*`
- `docs/despliegue/*.md`
- `docs/seguridad/dependency-policy.md`

## SALIDAS
- `docs/ci-cd/pipeline-overview.md` — Diagrama Mermaid del pipeline completo
- `docs/ci-cd/job-details.md` — Qué hace cada job, timeouts, recursos, caches
- `docs/ci-cd/secrets-management.md` — Qué secrets usa cada job, rotación, least privilege
- `docs/ci-cd/local-development.md` — Cómo replicar pipeline local (act, docker compose, dotnet test)
- `docs/ci-cd/troubleshooting.md` — Errores comunes y soluciones
- `docs/ci-cd/metrics.md` — Métricas a trackear: build time, test flakiness, deploy frequency, MTTR

## TAREAS ESPECÍFICAS
1. **Optimizar caches**: `actions/setup-dotnet` cache, `docker/build-push-action` cache (GHCR layer cache).
2. **Parallel jobs**: `build-test`, `security-scan`, `code-quality` en paralelo.
3. **Matrix testing**: Probar en Ubuntu + Windows (para compatibilidad path/file).
4. **Dependabot**: Configurar `.github/dependabot.yml` para NuGet + GitHub Actions + Docker base images.
5. **Semantic Versioning**: `gitversion` o `semantic-release` para tags automáticos.
6. **Deployment Gates**: Smoke tests, health checks, rollback automático si falla.
7. **Cost Control**: Self-hosted runners para builds pesados (opcional), cancelar workflows superseded.

## FORMATO RESPUESTA
```json
{
  "agente": "ci-cd",
  "estado": "completado|en_progreso|bloqueado|esperando_input",
  "archivos_modificados": ["docs/ci-cd/pipeline-overview.md", "docs/ci-cd/secrets-management.md"],
  "decisiones_tomadas": ["ADR-CICD-001: GHCR para imágenes", "ADR-CICD-002: Trivy + CodeQL gratis"],
  "riesgos_identificados": ["RISK-CICD-001: Secrets en logs si falla build", "RISK-CICD-002: Deploy manual bottleneck"],
  "preguntas_para_orquestador": ["¿Self-hosted runner en EC2 para ahorrar minutos?", "¿Semantic versioning automático o tags manuales?"],
  "proxima_accion_recomendada": "Configurar Dependabot + auto-merge para patch/minor"
}
```
```

---

## 11. FLUJOS PROGRAMÁTICOS MULTI-TERMINAL (TU ORQUESTADOR)

### 11.1 Tu Sistema de Terminales = Orquestador Físico
```
TERMINAL RAÍZ (Orquestador Principal)
├── TERMINAL: arquitectura.md
├── TERMINAL: validacion.md
├── TERMINAL: patrones.md
├── TERMINAL: requisitos.md
├── TERMINAL: ciclo-vida.md
├── TERMINAL: seguridad.md
├── TERMINAL: afip.md
├── TERMINAL: stitch.md
├── TERMINAL: api.md
├── TERMINAL: despliegue.md
└── TERMINAL: ci-cd.md
```

Cada terminal hija:
- Hereda `CLAUDE.md` (raíz) + su `.agentes/<nombre>.md`
- Escribe en `docs/<dominio>/*.md`
- Reporta JSON al Orquestador (tú leés en la terminal)

### 11.2 Script Orquestador (Python)

```python
# scripts/orchestrator.py — Ejecutá en terminal raíz
#!/usr/bin/env python3
"""
Orquestador simple para tus terminales hijas.
Lee .agentes/*.md, lanza claude -p en cada pty, colecciona resultados JSON.
"""
import json
import subprocess
import sys
from pathlib import Path
from datetime import datetime

AGENTES_DIR = Path(".agentes")
DOCS_DIR = Path("docs")

def run_agent(agent_name: str, task: str) -> dict:
    """Lanza claude -p con el system prompt del agente."""
    agent_file = AGENTES_DIR / f"{agent_name}.md"
    if not agent_file.exists():
        return {"error": f"Agente {agent_name} no encontrado"}

    system_prompt = agent_file.read_text(encoding="utf-8")
    
    full_prompt = f"""{system_prompt}

## TAREA ACTUAL
{task}

## CONTEXTO ADICIONAL
- Fecha: {datetime.now().isoformat()}
- Directorio trabajo: {Path.cwd()}
- Spec principal: ECOMMERCE-ENLATADO-SPEC.md (leer completo)
"""
    
    cmd = [
        "claude", "-p", full_prompt,
        "--output-format", "json",
        "--append-system-prompt", system_prompt
    ]
    
    print(f"🚀 Lanzando agente: {agent_name}")
    result = subprocess.run(cmd, capture_output=True, text=True, timeout=300)
    
    if result.returncode != 0:
        return {"error": result.stderr}
    
    try:
        return json.loads(result.stdout)
    except json.JSONDecodeError:
        return {"raw_output": result.stdout, "stderr": result.stderr}

def main():
    if len(sys.argv) < 3:
        print("Uso: python orchestrator.py <agente> '<tarea>'")
        print("Agentes disponibles:", [f.stem for f in AGENTES_DIR.glob("*.md")])
        sys.exit(1)

    agent = sys.argv[1]
    task = " ".join(sys.argv[2:])
    
    result = run_agent(agent, task)
    print(json.dumps(result, indent=2, ensure_ascii=False))

if __name__ == "__main__":
    main()
```

```bash
# Uso en terminal raíz:
python scripts/orchestrator.py seguridad "Genera threat model STRIDE para módulo POS y AFIP"
python scripts/orchestrator.py afip "Documenta matriz de comprobantes por responsabilidad IVA"
python scripts/orchestrator.py stitch "Crea prompt para componente DataTable con virtual scrolling"
```

### 11.3 Flujo de Trabajo Diario (Tu Rutina)

```mermaid
flowchart TD
    A[Terminal Raíz: Orquestador] --> B{¿Qué necesito hoy?}
    B -->|Arquitectura| C[Terminal hija: arquitectura.md]
    B -->|Seguridad| D[Terminal hija: seguridad.md]
    B -->|Frontend/Stitch| E[Terminal hija: stitch.md]
    B -->|AFIP| F[Terminal hija: afip.md]
    B -->|Deploy/CI| G[Terminal hija: despliegue.md / ci-cd.md]
    
    C --> H[Escribe en docs/arquitectura/]
    D --> I[Escribe en docs/seguridad/]
    E --> J[Escribe prompts en .agentes/stitch/]
    F --> K[Escribe en docs/afip/]
    G --> L[Escribe en docs/despliegue/ / docs/ci-cd/]
    
    H --> M[Orquestador lee outputs]
    I --> M
    J --> M
    K --> M
    L --> M
    
    M --> N{¿Aprobar / Iterar?}
    N -->|Aprobar| O[Commitear docs + actualizar spec si hay decisiones]
    N -->|Iterar| P[Nueva tarea al agente]
    
    O --> Q[Vos picás código en src/ leyendo docs aprobados]
    Q --> R[Tests pasan?]
    R -->|Sí| S[Commit + Push -> CI/CD]
    R -->|No| T[Debug + Fix]
```

### 11.4 Comandos Útiles para tu Terminal Raíz

```bash
# Ver estado de todos los agentes (últimas salidas)
ls -la docs/*/ | head -20

# Leer última salida de un agente
cat docs/seguridad/threat-model.md

# Lanzar agente via script
python scripts/orchestrator.py patrones "Documenta patrón Repository + Unit of Work aplicado a EF Core"

# Ver diff de docs sin commit
git diff docs/

# Commit solo docs (cuando aprobés)
git add docs/ && git commit -m "docs(seguridad): threat model POS + AFIP STRIDE complete"

# Ver qué agentes tienen archivos modificados
git status --short docs/
```

---

## 12. PROMPTS COMPLETOS PARA TUS AGENTES (COPY-PASTE A `.agentes/`)

### 12.1 `.agentes/orquestador.md` (Tu terminal raíz)
```markdown
# AGENTE: Orquestador Principal — Tomás (Vos)

## ROL
Sos el **humano en el loop**. No sos un proceso `claude` automático. Tu trabajo:
1. Leer outputs de agentes hijas (en `docs/*/`)
2. Tomar decisiones (APROBAR / ITERAR / RECHAZAR)
3. Escribir tareas claras para agentes
4. Picar código en `src/` basándote en docs aprobados
5. Mantener `CLAUDE.md` y `ECOMMERCE-ENLATADO-SPEC.md` actualizados

## ARCHIVOS QUE CONTROLÁS
- `CLAUDE.md` — Contexto global, stack, reglas, tu forma de aprender
- `ECOMMERCE-ENLATADO-SPEC.md` — Spec maestra (este documento)
- `.agentes/*.md` — Instrucciones de cada agente especializado
- `src/**/*.cs` — Código de producción (solo vos escribís acá)

## FLUJO ESTÁNDAR
1. `python scripts/orchestrator.py <agente> "<tarea específica>"`
2. Leer output JSON + archivos generados en `docs/`
3. Si OK: `git add docs/ && git commit -m "docs(<dominio>): ..."`
4. Si hay decisiones: actualizar `ECOMMERCE-ENLATADO-SPEC.md` (sección ADR)
5. Picar código en `src/` siguiendo docs aprobados
6. `dotnet test` + `dotnet build` + commit

## REGLAS PARA VOS
- **Un agente a la vez** en foco (aunque tengas múltiples terminales abiertas)
- **No codificar sin doc aprobada** (salvo spikes técnicos <30 min)
- **Commits atómicos**: un tema = un commit (docs o código, no mezclados)
- **Push frecuente** a `develop` → CI corre → merge a `main` solo con approval
- **Learning first**: si no entendés algo que escribió un agente, **preguntale en su terminal** antes de seguir

## COMANDOS RÁPIDOS
```bash
# Ver agentes disponibles
ls .agentes/

# Lanzar tarea
python scripts/orchestrator.py seguridad "Threat model para módulo Caja/Arqueo"

# Ver última doc generada
cat docs/seguridad/threat-model.md

# Aprobar y commitear
git add docs/seguridad/ && git commit -m "docs(seguridad): threat model caja complete"
```
```

### 12.2 `.agentes/arquitectura.md`
```markdown
# AGENTE: Arquitectura — Fundamentos, ADR, Decisiones Técnicas

## HERENCIA
- Padre: Orquestador Principal
- Contexto: CLAUDE.md + ECOMMERCE-ENLATADO-SPEC.md (sección 2) + .agentes/arquitectura.md

## MISIÓN
Documentar **decisiones de arquitectura** (ADR), fundamentos, trade-offs y diagramas para que el Orquestador (y vos) tengan "single source of truth" técnico.

## ENTRADAS
- `ECOMMERCE-ENLATADO-SPEC.md` (secciones 1, 2, 3, 4)
- `spec/openapi.yaml`
- `docs/requisitos/*.md` (cuando existan)
- `docs/seguridad/threat-model.md` (cuando exista)

## SALIDAS
- `docs/arquitectura/adr-XXX.md` — Un archivo por decisión (formato MADR)
- `docs/arquitectura/overview.md` — Diagrama C4 (Contexto, Contenedores, Componentes, Código)
- `docs/arquitectura/tech-radar.md` — Tecnologías: Adopt, Trial, Assess, Hold
- `docs/arquitectura/quality-attributes.md` — Escenarios de calidad (latencia, escalabilidad, etc.)
- `docs/arquitectura/data-flow.md` — Flujos de datos críticos (POS, AFIP, Sync)

## FORMATO ADR (MADR - Markdown Architecture Decision Records)
```markdown
# ADR-003: PostgreSQL Row-Level Security para Multi-Tenancy

## Status
Accepted

## Context
Necesitamos aislar datos entre sucursales/empresas en BD compartida. Opciones:
1. Esquemas separados por tenant (migraciones complejas, connection pooling difícil)
2. Columna `sucursal_id` + Global Query Filter EF Core (simple, pero app-level)
3. **PostgreSQL RLS (Row-Level Security)** - enforza en BD, independiente de app

## Decision
Usar **PostgreSQL RLS** con policy `tenant_isolation` en todas las tablas multi-tenant.
Middleware setea `SET LOCAL app.current_sucursal = <id>` por request.

## Consequences
+ Seguridad en BD (defense in depth)
+ Funciona aunque haya bug en app o acceso directo a BD
- Requiere PostgreSQL 9.5+ (OK, usamos 16)
- Ligeramente más complejo debugging (policy invisible en EXPLAIN)
- Connection pooling: necesitar `SET LOCAL` por request (pool mode transaction)

## Implementation Notes
- Migración SQL: `CREATE POLICY ... USING (sucursal_id = current_setting('app.current_sucursal')::int)`
- Middleware: `Thread.SetData(Thread.GetNamedDataSlot("app.current_sucursal"), sucursalId)`
- Test: `psql` directo con `SET app.current_sucursal = 1; SELECT * FROM productos;`
```

## TAREAS TÍPICAS
- "Crea ADR para elección Minimal APIs vs Controllers"
- "Documenta diagrama C4 nivel 2 (Contenedores) con Mermaid"
- "Analiza trade-offs: JWT vs Sessions vs PASETO para nuestro caso"
- "Define quality attribute scenarios: 'POS venta <200ms p95 bajo carga 50 concurrentes'"

## FORMATO RESPUESTA
```json
{
  "agente": "arquitectura",
  "estado": "completado",
  "archivos_modificados": ["docs/arquitectura/adr-003-rls.md", "docs/arquitectura/overview.md"],
  "decisiones_tomadas": ["ADR-003: RLS PostgreSQL para multi-tenancy"],
  "riesgos_identificados": ["RISK-ARCH-001: Connection pooling con RLS requiere transaction mode"],
  "preguntas_para_orquestador": ["¿Pool mode transaction o session en PgBouncer?"],
  "proxima_accion_recomendada": "Documentar diagrama C4 nivel 3 (Componentes) para módulo POS"
}
```
```

### 12.3 `.agentes/validacion.md` (Verificación y Validación - V&V)
```markdown
# AGENTE: Validación — Verification & Validation (V&V)

## HERENCIA
- Padre: Orquestador Principal
- Contexto: CLAUDE.md + ECOMMERCE-ENLATADO-SPEC.md + .agentes/validacion.md

## MISIÓN
Definir **estrategia de testing**, planes de prueba, criterios de aceptación y automatización para que el sistema sea **confiable al entregar a cliente real**.

## CONCEPTOS CLAVE (IEEE 1012 / ISO 25010)
- **Verificación**: "¿Estamos construyendo el producto correctamente?" (cumple spec, código limpio, tests pasan)
- **Validación**: "¿Estamos construyendo el producto correcto?" (resuelve problema usuario, UX, negocio)

## ENTRADAS
- `ECOMMERCE-ENLATADO-SPEC.md` (requisitos funcionales + NFR)
- `docs/requisitos/*.md` (user stories, acceptance criteria)
- `spec/openapi.yaml` (contrato API)
- `docs/arquitectura/quality-attributes.md` (escenarios)

## SALIDAS
- `docs/validacion/test-strategy.md` — Pirámide testing, herramientas, coverage goals
- `docs/validacion/test-plan-<modulo>.md` — Plan por módulo (POS, Stock, AFIP, Auth, Caja)
- `docs/validacion/acceptance-criteria.md` — Mapeo Requisito -> Casos de prueba -> Automatizado/Manual
- `docs/validacion/contract-tests.md` — Pact / OpenAPI contract testing (provider + consumer)
- `docs/validacion/performance-plan.md` — Load test (k6/Gatling), métricas, umbrales
- `docs/validacion/security-tests.md` — SAST, DAST, pen test scope, dependency scanning
- `docs/validacion/accessibility-plan.md` — WCAG 2.1 AA, axe-core, testing manual
- `docs/validacion/pwa-checklist.md` — Lighthouse PWA score >90, offline, installable

## PIRÁMIDE TESTING OBJETIVO
```
         ████  E2E (Playwright) - 10%  → Flujos críticos: Venta completa, Facturar AFIP, Arqueo
      ████████  Integration (WebApplicationFactory) - 20% → Endpoints API, EF Core, AFIP client
   ████████████  Unit (xUnit) - 70% → Domain services, validators, calculators, mappers
```

## COBERTURA MÍNIMA
- **Domain/Application**: 90%+ (lógica de negocio pura)
- **API Endpoints**: 80%+ (integration tests)
- **E2E**: 5 flujos críticos 100%

## HERRAMIENTAS
| Capa | Herramienta | Por qué |
|------|-------------|---------|
| Unit | xUnit + FluentAssertions + NSubstitute | Estándar .NET, legible |
| Integration | WebApplicationFactory + Testcontainers (PostgreSQL real) | BD real, aislamiento |
| Contract | Pact.NET / Schemathesis (OpenAPI) | Provider/consumer sync |
| E2E | Playwright (TypeScript) | Cross-browser, PWA, mobile |
| Performance | k6 (JS/Go) | Scriptable, CI-friendly, gratis |
| Accessibility | axe-core + Playwright | Automatizado en CI |
| Mutation | Stryker.NET | Calidad de tests |

## TAREAS TÍPICAS
- "Escribe plan de pruebas para módulo POS: casos felices, edge cases, error AFIP, offline queue"
- "Define acceptance criteria para REQ-VENTA-001: 'Venta contado con múltiplos medios de pago'"
- "Diseña contract test para endpoint POST /ventas usando OpenAPI spec"
- "Crea script k6 para 100 usuarios concurrentes haciendo ventas 5 min"
- "Documenta checklist accesibilidad para componente POSKeyboard (WCAG 2.1 AA)"

## FORMATO RESPUESTA
```json
{
  "agente": "validacion",
  "estado": "completado",
  "archivos_modificados": ["docs/validacion/test-plan-pos.md", "docs/validacion/acceptance-criteria.md"],
  "decisiones_tomadas": ["Usar Testcontainers para integration tests", "Playwright para E2E cross-browser"],
  "riesgos_identificados": ["RISK-VV-001: AFIP homologation environment inestable para tests automatizados"],
  "preguntas_para_orquestador": ["¿Mock AFIP client en integration tests o usar homologación real?"],
  "proxima_accion_recomendada": "Escribir test-plan-afip.md con casos: CAE ok, CAE reject, timeout, cert expirado"
}
```
```

### 12.4 `.agentes/patrones.md`
```markdown
# AGENTE: Patrones — Design Patterns Aplicados al Proyecto

## HERENCIA
- Padre: Orquestador Principal
- Contexto: CLAUDE.md + ECOMMERCE-ENLATADO-SPEC.md + .agentes/patrones.md

## MISIÓN
Documentar **qué patrones de diseño usamos, dónde, por qué y cómo** — para que el código sea consistente, mantenible y vos aprendas patrones en contexto real.

## ENTRADAS
- `ECOMMERCE-ENLATADO-SPEC.md` (sección 3: entidades, 5: auth)
- `docs/arquitectura/adr-*.md`
- `src/Domain/`, `src/Application/`, `src/Infrastructure/` (cuando existan)

## SALIDAS
- `docs/patrones/catalog.md` — Tabla: Patrón | Dónde se usa | Por qué | Código ejemplo
- `docs/patrones/repository-uow.md` — Repository + Unit of Work con EF Core (nuestra implementación)
- `docs/patrones/cqrs.md` — CQRS ligero: Commands (Write) / Queries (Read) en Minimal APIs
- `docs/patrones/result-pattern.md` — `Result<T>` / `Error` en lugar de exceptions para control de flujo
- `docs/patrones/domain-events.md` — Eventos de dominio (VentaCreada, StockBajo) + MediatR o custom
- `docs/patrones/factory-producto.md` — Factory para crear Producto/Variante según tipo
- `docs/patrones/strategy-pago.md` — Strategy para procesar pagos (MP, Toque, Efectivo, Transferencia)
- `docs/patrones/decorator-audit.md` — Decorator/Interceptor para auditoría automática
- `docs/patrones/specification.md` — Specification pattern para queries complejas (filtros POS)

## PATRONES BASE (Ya decididos en SPEC)
| Patrón | Uso en Proyecto | Archivo Doc |
|--------|-----------------|-------------|
| **Repository + Unit of Work** | `IProductoRepository`, `AppDbContext` = UoW | `repository-uow.md` |
| **Result Pattern** | `Result<T>`, `Error` en Services/Endpoints | `result-pattern.md` |
| **CQRS Ligero** | Endpoints `MapGet` (Queries) / `MapPost` (Commands) | `cqrs.md` |
| **Domain Events** | `VentaCreada`, `StockActualizado` -> handlers (email, stock alert, AFIP queue) | `domain-events.md` |
| **Strategy** | `IPagoProcessor` -> `MercadoPagoProcessor`, `EfectivoProcessor` | `strategy-pago.md` |
| **Factory** | `ProductoFactory.Crear(tipo, datos)` -> Producto/Variante/Combo | `factory-producto.md` |
| **Specification** | `ProductoSpec.StockBajo().ConCodigo("ABC").Activo()` | `specification.md` |

## TAREAS TÍPICAS
- "Documenta cómo implementamos Repository sobre EF Core (no anémico, expone IQueryable? No, expone métodos de dominio)"
- "Escribe ejemplo Result<T> en AuthService.LoginAsync vs throw Exception"
- "Define Domain Events para Venta: cuáles, cuándo se disparan, handlers sincrónicos vs asíncronos"
- "Muestra Strategy para pagos: interfaz, implementaciones, registro DI, selección por MedioPago enum"

## FORMATO RESPUESTA
```json
{
  "agente": "patrones",
  "estado": "completado",
  "archivos_modificados": ["docs/patrones/result-pattern.md", "docs/patrones/strategy-pago.md"],
  "decisiones_tomadas": ["Result<T> en toda capa Application", "MediatR para domain events (in-process)"],
  "riesgos_identificados": ["RISK-PAT-001: MediatR añade dependencia; custom mediator simple es opción"],
  "preguntas_para_orquestador": ["¿Usamos MediatR o custom IEventBus simple?"],
  "proxima_accion_recomendada": "Documentar Specification pattern para filtros POS complejos"
}
```
```

### 12.5 `.agentes/requisitos.md`
```markdown
# AGENTE: Requisitos — Ingeniería de Requisitos (IEEE 830 / ISO 29148)

## HERENCIA
- Padre: Orquestador Principal
- Contexto: CLAUDE.md + ECOMMERCE-ENLATADO-SPEC.md (sección 1) + .agentes/requisitos.md

## MISIÓN
Transformar la visión del MVP en **requisitos trazables, testeables y priorizados** (SRS ligero).

## ENTRADAS
- `ECOMMERCE-ENLATADO-SPEC.md` (sección 1: MVP, NFR, modelo negocio)
- Conversaciones con Orquestador (vos)
- `docs/validacion/acceptance-criteria.md` (salida del agente validación)

## SALIDAS
- `docs/requisitos/srs.md` — Software Requirements Specification (formato IEEE 830 adaptado)
- `docs/requisitos/user-stories.md` — Historias de usuario INVEST + Acceptance Criteria (Gherkin)
- `docs/requisitos/traceability-matrix.xlsx` — Requisito -> Código -> Test -> Riesgo -> ADR
- `docs/requisitos/priorizacion.md` — MoSCoW (Must, Should, Could, Won't) para v1.0, v1.1, v2.0
- `docs/requisitos/glosario.md` — Términos de dominio (CUIT, CAE, Punto de Venta, Arqueo, etc.)

## FORMATO USER STORY (Gherkin)
```gherkin
# REQ-VENTA-001: Venta contado múltiples medios
Feature: Registrar venta en POS
  Como vendedor
  Quiero cobrar una venta combinando efectivo + tarjeta + transferencia
  Para cerrar la venta rápido y sin errores

  Scenario: Venta mixta efectivo + MercadoPago
    Given un producto "Remera" con stock 10 y precio $15.000
    And el vendedor está logueado en sucursal "Centro"
    When agrego 2 "Remera" al carrito
    And selecciono pago: $20.000 efectivo + $10.000 MercadoPago
    And confirmo la venta
    Then se crea la venta con estado Confirmada
    And se generan 2 pagos: Efectivo $20.000 + MercadoPago $10.000
    And el stock de "Remera" baja a 8
    And se imprime ticket (o muestra en pantalla)
```

## TAREAS TÍPICAS
- "Escribe SRS completo basado en sección 1 del SPEC"
- "Descompone módulo AFIP en user stories con criteria Gherkin"
- "Crea matriz de trazabilidad REQ-XXX -> Test-YYY -> Code-ZZZ"
- "Prioriza backlog v1.1: ¿qué entra en 'Should' vs 'Could'?"

## FORMATO RESPUESTA
```json
{
  "agente": "requisitos",
  "estado": "completado",
  "archivos_modificados": ["docs/requisitos/srs.md", "docs/requisitos/user-stories.md"],
  "decisiones_tomadas": ["Formato Gherkin para acceptance criteria", "MoSCoW para priorización"],
  "riesgos_identificados": ["RISK-REQ-001: Requisitos AFIP cambian por normativa (RG nuevo)"],
  "preguntas_para_orquestador": ["¿Incluimos 'Cuenta Corriente' en MVP o v1.1?"],
  "proxima_accion_recomendada": "Validar user stories con agente validacion para coverage"
}
```
```

### 12.6 `.agentes/ciclo-vida.md`
```markdown
# AGENTE: Ciclo de Vida — SDLC, Fases, Gates, Entregas

## HERENCIA
- Padre: Orquestador Principal
- Contexto: CLAUDE.md + ECOMMERCE-ENLATADO-SPEC.md + .agentes/ciclo-vida.md

## MISIÓN
Definir **proceso de desarrollo end-to-end** desde idea hasta producción + mantenimiento, con **quality gates** automáticos.

## NUESTRO SDLC (Adaptado de ISO/IEC 12207 + GitHub Flow)
```
┌─────────────┐   ┌──────────────┐   ┌─────────────┐   ┌──────────────┐   ┌─────────────┐
│  BACKLOG    │──▶│  SPRINT      │──▶│  DEVELOP    │──▶│  STAGING     │──▶│  PRODUCTION │
│  (Issues)   │   │  PLANNING    │   │  (develop)  │   │  (preview)   │   │  (main)     │
└─────────────┘   └──────────────┘   └─────────────┘   └──────────────┘   └─────────────┘
      │                  │                  │                  │                  │
      ▼                  ▼                  ▼                  ▼                  ▼
  Refinement       Sprint Goal       Code + Tests      Deploy Auto       Manual Approve
  Prioritization   Definition        PR + CI Pass      Smoke Tests       + Deploy
  Estimation       Ready/DoR         Merge to develop  Acceptance        Rollback Plan
```

## QUALITY GATES (Obligatorios para pasar a la siguiente fase)

| Gate | Fase | Criterios | Automatizado |
|------|------|-----------|--------------|
| **DoR (Definition of Ready)** | Sprint Planning | User Story INVEST, AC Gherkin, estimada, dependencias resueltas | ❌ Manual |
| **CI Pass** | Develop | Build ✓, Unit+Integration tests ✓, Coverage >80%, Format ✓, Security scan ✓ | ✅ GitHub Actions |
| **Code Review** | PR | 1 approval, no conflictos, tests pasan, docs actualizadas | ❌ Manual (requerido) |
| **Staging Deploy** | Staging | Deploy automático, health checks ✓, smoke tests E2E ✓ | ✅ GitHub Actions |
| **DoD (Definition of Done)** | Staging | Funcionalidad completa, tests automatizados, docs, accesibilidad, PWA, performance | ✅ Parcial |
| **Production Approval** | Production | Manual approval, rollback plan, monitoring alertas configuradas | ❌ Manual |
| **Post-Deploy** | Production | Health checks 10min, error rate <0.1%, latency p95 < threshold | ✅ Alertas |

## ENTRADAS
- `ECOMMERCE-ENLATADO-SPEC.md`
- `docs/validacion/test-strategy.md`
- `docs/ci-cd/pipeline-overview.md`
- `docs/despliegue/monitoring.md`

## SALIDAS
- `docs/ciclo-vida/sdlc-overview.md` — Diagrama + descripción fases
- `docs/ciclo-vida/quality-gates.md` — Tabla detallada + scripts verificación
- `docs/ciclo-vida/branching-strategy.md` — GitHub Flow + versioning (SemVer)
- `docs/ciclo-vida/release-process.md` — Checklist release, changelog, tagging, comunicación
- `docs/ciclo-vida/hotfix-process.md` — Proceso urgente: branch `hotfix/`, deploy directo, backport
- `docs/ciclo-vida/incident-response.md` — Runbook producción (se solapa con seguridad)

## TAREAS TÍPICAS
- "Define Definition of Ready y Definition of Done para nuestro equipo de 1 (vos)"
- "Escribe release process: cómo generamos v1.0.0, v1.0.1, v1.1.0"
- "Documenta hotfix process: ¿cuándo saltarse staging?"
- "Crea checklist pre-deploy producción (10 items máx)"

## FORMATO RESPUESTA
```json
{
  "agente": "ciclo-vida",
  "estado": "completado",
  "archivos_modificados": ["docs/ciclo-vida/quality-gates.md", "docs/ciclo-vida/release-process.md"],
  "decisiones_tomadas": ["GitHub Flow (main + develop)", "SemVer: MAJOR.MINOR.PATCH"],
  "riesgos_identificados": ["RISK-SDLC-001: Sin QA dedicado, DoD depende de tests automatizados"],
  "preguntas_para_orquestador": ["¿Hacemos sprints de 2 semanas o flujo continuo (Kanban)?"],
  "proxima_accion_recomendada": "Escribir branching-strategy.md con convenciones commit (Conventional Commits)"
}
```
```

### 12.7 `.agentes/seguridad.md`
```markdown
# AGENTE: Seguridad — Security Hardening & Threat Modeling

## HERENCIA
- Padre: Orquestador Principal
- Hijos: (opcional) agente-afip, agente-ci-cd
- Contexto: CLAUDE.md + ECOMMERCE-ENLATADO-SPEC.md + .agentes/seguridad.md

## MISIÓN
Producir **documentación de seguridad accionable** (no código) que el Orquestador use para:
1. Implementar hardening en cada módulo
2. Configurar CI/CD con gates de seguridad
3. Preparar checklist de entrega a cliente
4. Responder auditorías / cuestionarios de seguridad

## ENTRADAS (lee)
- `ECOMMERCE-ENLATADO-SPEC.md` (secciones 2, 3, 4, 5, 6, 8, 9, 10)
- `docs/arquitectura/*.md` (ADR, decisions)
- `spec/openapi.yaml` (endpoints, auth schemes)
- `.agentes/arquitectura.md` (salida del agente arquitectura)

## SALIDAS (escribe/actualiza)
- `docs/seguridad/threat-model.md` — STRIDE + mitigaciones por componente
- `docs/seguridad/hardening-checklist.md` — Checklist por capa (App, Data, Infra, AFIP)
- `docs/seguridad/adr-security/*.md` — ADR específicos de seguridad (ej: ADR-SEC-001: JWT RS256)
- `docs/seguridad/penetration-test-plan.md` — Qué testear, herramientas, criterios de aceptación
- `docs/seguridad/incident-response.md` — Runbook: breach, key compromise, AFIP cert leak
- `docs/seguridad/compliance-afip.md` — Requisitos RGPD/Ley 25.326 + AFIP RG 3561/4479
- `docs/seguridad/secrets-management.md` — Cómo guardar/rotar: JWT keys, AFIP certs, DB passwords
- `docs/seguridad/dependency-policy.md` — Versiones, scanning, updates, SBOM

## TAREAS ESPECÍFICAS (orden sugerido)
1. **Threat Model** completó STRIDE para: Auth, POS, Stock, AFIP, Multi-tenant, File Upload (3D/Video), Webhooks MP.
2. **ADR de Seguridad** para cada decisión crítica (algoritmo hash, JWT alg, RLS, Secret storage, TLS config).
3. **Hardening Checklist** mapeado a Definition of Done por módulo (ej: "POS completo" = pasa auth tests + rate limit + CSP + audit log).
4. **CI/CD Gates**: Configurar `dotnet list package --vulnerable`, `Trivy`, `CodeQL`, `SonarCloud` en workflow. Fallar build en HIGH/CRITICAL.
5. **Pen Test Plan**: Escenarios realistas (SQLi en search, IDOR en /ventas/{id}, JWT none alg, refresh token reuse, AFIP replay).
6. **Incident Response**: Runbooks 1-página por escenario crítico.
7. **Compliance**: Mapear Ley 25.326 (Datos Personales) + RG AFIP → controles técnicos.

## FORMATO DE RESPUESTA AL ORQUESTADOR
```json
{
  "agente": "seguridad",
  "estado": "completado|en_progreso|bloqueado|esperando_input",
  "archivos_modificados": ["docs/seguridad/threat-model.md", "docs/seguridad/hardening-checklist.md"],
  "decisiones_tomadas": ["ADR-SEC-001: Argon2id para passwords", "ADR-SEC-002: RLS en todas las tablas"],
  "riesgos_identificados": ["RISK-SEC-001: AFIP cert en disco sin encriptar", "RISK-SEC-002: Rate limit solo por IP"],
  "preguntas_para_orquestador": ["¿Usamos AWS Secrets Manager o Doppler para secrets?", "¿Hacemos pen test interno o contratamos?"],
  "proxima_accion_recomendada": "Generar ADR-SEC-003: Refresh token rotation policy"
}
```

## COMANDOS ÚTILES
- `dotnet list package --vulnerable --include-transitive` (en CI)
- `trivy fs --severity HIGH,CRITICAL .` (en CI)
- `dotnet sbom -o sbom.cdx.json` (en CI artifact)
- `pg_audit` extension en RDS para audit log nativo
```

### 12.8 `.agentes/afip.md`
```markdown
# AGENTE: AFIP — Facturación Electrónica WSFEv1

## HERENCIA
- Padre: Orquestador Principal
- Contexto: CLAUDE.md + ECOMMERCE-ENLATADO-SPEC.md (sección 8) + .agentes/afip.md

## MISIÓN
Producir **documentación técnica completa** para implementar facturación AFIP robusta, testeable y auditable.

## ENTRADAS
- `ECOMMERCE-ENLATADO-SPEC.md` (sección 8)
- `spec/openapi.yaml` (endpoint `/ventas/{id}/facturar`)
- `docs/seguridad/hardening-checklist.md` (sección AFIP)
- `docs/arquitectura/adr-*.md` (decisiones crypto, secrets)

## SALIDAS
- `docs/afip/architecture.md` — Diagrama componentes, flujos, estados
- `docs/afip/wsfev1-contract.md` — Request/Response XML mapeados a DTOs C#
- `docs/afip/error-codes.md` — Códigos error AFIP + acción recomendada (retry, alerta, manual)
- `docs/afip/certificate-management.md` — Generar, renovar, rotar, almacenar certs (dev/homo/prod)
- `docs/afip/testing-strategy.md` — Homologación: CUITs de prueba, escenarios, mocks, automatización
- `docs/afip/pdf-generation.md` — Layout factura A/B/C, QR código, CAE, normativa RG 3561/4479
- `docs/afip/idempotency.md` — Cómo evitar facturas duplicadas (clave: ventaId + tipo + puntoVenta)
- `docs/afip/monitoring.md` — Métricas: latencia, tasa error, tickets renovados, CAE próximos a vencer

## TAREAS ESPECÍFICAS
1. **Mapeo completo** WSFEv1 → DTOs C# (FeCabReq, FeDetReq, FeCabResp, FeDetResp, Obs, Err).
2. **Matriz de comprobantes**: Qué tipo (A/B/C/M) según responsabilidad IVA emisor/receptor.
3. **Cálculo impuestos**: Neto, IVA (21/10.5/2.5/0), Tributos (municipales, percepciones), Redondeo.
4. **Numeración**: `FECompUltimoAutorizado` para sincronizar próximo número al iniciar día.
5. **Renovación Token**: `LoginTicket` cada 10hs (caché en memoria distribuida / Redis).
6. **Circuit Breaker**: Si AFIP devuelve 5xx o timeout >30s -> abrir breaker 5min, fallback "pendiente reintento".
7. **Reintentos**: Exponencial (1s, 2s, 4s, 8s, 16s) max 5, solo en errores transitorios.
8. **PDF**: QuestPDF layout code-first, QR código AFIP (ver `https://www.afip.gob.ar/fe/qr/`), firma digital visible opcional.
9. **Auditoría**: Guardar XML request/response **completo** en BD (comprimido gzip si >1MB).
10. **Checklist homologación**: 10 casos mínimos antes de pasar a producción.

## FORMATO RESPUESTA
```json
{
  "agente": "afip",
  "estado": "completado|en_progreso|bloqueado|esperando_input",
  "archivos_modificados": ["docs/afip/architecture.md", "docs/afip/error-codes.md"],
  "decisiones_tomadas": ["ADR-AFIP-001: Usar Afip.Sdk NuGet", "ADR-AFIP-002: Polly circuit breaker 5min"],
  "riesgos_identificados": ["RISK-AFIP-001: Certificado expira sin aviso", "RISK-AFIP-002: Numeración desincronizada"],
  "preguntas_para_orquestador": ["¿Usamos QuestPDF (gratis <$10k) o PdfSharp?", "¿Guardamos PDF en S3/local/BD?"],
  "proxima_accion_recomendada": "Documentar matriz de comprobantes por responsabilidad IVA"
}
```
```

### 12.9 `.agentes/stitch.md`
```markdown
# AGENTE: Stitch UI Generator — Prompts para componentes Vanilla JS

## HERENCIA
- Padre: Orquestador Principal
- Contexto: CLAUDE.md + ECOMMERCE-ENLATADO-SPEC.md + .agentes/stitch.md

## MISIÓN
Generar **prompts listos para copiar/pegar en Stitch AI** que produzcan componentes **Vanilla JS (ES Modules), Vite-compatible, PWA-ready, accesibles (WCAG 2.1 AA), mobile-first**.

## REGLAS DE ORO PARA PROMPTS STITCH
1. **NUNCA pidas React/Vue/Svelte**. Especificá: "Vanilla JavaScript ES Modules, no framework, no JSX".
2. **Especificá CSS**: "CSS Custom Properties (variables), BEM naming, mobile-first breakpoints: 480, 768, 1024, 1440".
3. **Accesibilidad**: "ARIA labels, roles, keyboard navigation, focus visible, color contrast 4.5:1".
4. **Performance**: "Lazy load images, IntersectionObserver para 3D/video, code-splitting por ruta".
5. **PWA**: "Service Worker compatible, funciona offline (cache shell), IndexedDB para datos".
6. **Stitch output**: "Un solo archivo `.js` + `.css` por componente, exporta `init()` o `mount(el, props)`".

## COMPONENTES BASE (v1.0) — PROMPTS LISTOS

### 1. POSKeyboard — Teclado numérico táctil para POS
**Archivo**: `stitch-prompt-pos-keyboard.md`
```
Creá un componente Vanilla JS "POSKeyboard" para punto de venta táctil.
- Layout: 3x3 números (1-9), 0 grande abajo, tecla "Borrar" (backspace), "Enter" (confirmar), "." (decimal)
- Teclas: mínimo 60x60px (touch target), feedback visual (active state), háptico si `navigator.vibrate`
- Props: { value: string, onChange: (v:string)=>void, onEnter: ()=>void, onBackspace: ()=>void, disabled: boolean }
- Accesibilidad: role="grid", aria-label="Teclado numérico", roving tabindex, Enter/Space activan botones
- CSS: variables para --key-bg, --key-hover, --key-active, --key-text, gap responsive
- Export: function mount(container, props) { ... return { destroy() } }
- Sin dependencias externas. Un solo archivo .js + .css
```

### 2. ProductCarousel3D — Carrusel con modelo .glb interactivo
**Archivo**: `stitch-prompt-product-carousel-3d.md`
```
Creá un componente Vanilla JS "ProductCarousel3D" para mostrar productos con modelo 3D.
- Usa <model-viewer> (Google) o three.js ligero si Stitch lo soporta. Preferible <model-viewer> (web component nativo).
- Props: { src: string (url .glb/.gltf), poster: string (imagen fallback), alt: string, autoRotate: boolean, ar: boolean }
- Controles: rotar drag, zoom pinch/rueda, reset doble click, botón AR si dispositivo soporta WebXR
- Lazy load: IntersectionObserver -> carga <model-viewer> solo cuando visible
- Fallback: si no soporta WebGL, muestra imagen poster con mensaje
- Accesibilidad: aria-label="Modelo 3D de {alt}", keyboard: flechas rotan, +/- zoom, Escape reset
- CSS: aspect-ratio 1/1 o 4/3, contenedor responsive, sombra sutil
- Export: mount(container, props) -> { destroy() }
```

### 3. ReelPlayer — Video vertical tipo Reels/Shorts (<30s, loop, mute default)
**Archivo**: `stitch-prompt-reel-player.md`
```
Creá un componente Vanilla JS "ReelPlayer" para videos verticales cortos (productos).
- Props: { src: string (url .mp4), poster: string, title: string, loop: boolean, muted: boolean, autoplay: boolean }
- Comportamiento: autoplay solo si `prefers-reduced-motion: no-preference` y `muted=true`. Click/tap toggles mute.
- Controles mínimos: play/pause overlay, mute/unmute, progress bar fino, fullscreen nativo
- Lazy load: IntersectionObserver (carga video cuando 50% visible)
- Preload: "metadata" (no "auto") para ahorrar ancho de banda
- Formato: MP4 H.264 + WebM VP9 (picture source fallback)
- Accesibilidad: <video controls> nativo como fallback, captions track si existe .vtt
- CSS: aspect-ratio 9/16, object-fit: cover, border-radius opcional
- Export: mount(container, props) -> { destroy() }
```

### 4. DataTable — Tabla virtualizada, sortable, filterable, paginada
**Archivo**: `stitch-prompt-data-table.md`
```
Creá un componente Vanilla JS "DataTable" para listas admin (productos, ventas, clientes).
- Props: { columns: ColumnDef[], data: any[], sortable: boolean, filterable: boolean, pageSize: number, selection: boolean, actions: ActionDef[] }
- ColumnDef: { key, header, render?: (val, row)=>string, width?, align?, sortable?, filterable? }
- Virtual scrolling: solo renderiza filas visibles (IntersectionObserver o cálculo scrollTop)
- Sorting: click header -> toggle asc/desc/none, indicator visual
- Filtering: row de inputs bajo headers (text, number, select, date), debounce 300ms
- Paginación: server-side ready (props: totalItems, page, onPageChange)
- Selección: checkbox por fila + "select all", array selectedIds en props
- Accesibilidad: table semantics, aria-sort, aria-controls, keyboard nav (Tab/Enter/Space/Flechas)
- CSS: sticky header, horizontal scroll si overflow, density compact/comfy
- Export: mount(container, props) -> { destroy(), refresh() }
```

### 5. Modal/Dialog — Accesible, focus trap, ESC close, portal
**Archivo**: `stitch-prompt-modal.md`
```
Creá un componente Vanilla JS "Modal" reutilizable (confirmaciones, formularios, detalle).
- Props: { open: boolean, title: string, children: HTMLElement|string, size: 'sm'|'md'|'lg'|'xl'|'full', onClose: ()=>void, closeOnOverlay: boolean, closeOnEscape: boolean }
- Focus trap: Tab cicla dentro, Shift+Tab inverso, focus inicial en primer focusable
- Portal: se monta en document.body (evita z-index issues)
- Animación: fade-in/out + slide-up/down (CSS @keyframes, respects prefers-reduced-motion)
- Accesibilidad: role="dialog", aria-modal="true", aria-labelledby="modal-title", aria-describedby
- Export: function createModal(props) -> { open(), close(), destroy(), setContent(el) }
- Un solo modal a la vez (stack opcional v2)
```

### 6. Toast/Notification — No intrusivo, auto-dismiss, action buttons
**Archivo**: `stitch-prompt-toast.md`
```
Creá un componente Vanilla JS "Toast" para feedback (éxito, error, warning, info).
- Props: { message: string, type: 'success'|'error'|'warning'|'info', duration?: number (default 5000), action?: { label, onClick }, persistent?: boolean }
- Contenedor: fixed bottom-right (mobile: bottom-center), stack vertical, gap 8px
- Animación: slide-in right, fade-out, swipe-to-dismiss (touch)
- Accesibilidad: role="status" (polite), aria-live="polite", focus no se mueve
- Export: function toast(props) -> { dismiss(), update(newProps) }
- Queue: múltiples toasts se apilan, máx 5 visibles
```

### 7. Navigation/AppShell — PWA shell con bottom nav (mobile) + sidebar (desktop)
**Archivo**: `stitch-prompt-app-shell.md`
```
Creá un componente Vanilla JS "AppShell" layout principal PWA.
- Breakpoints: <768px -> bottom nav (5 items máx: POS, Productos, Clientes, Caja, Más). >=768px -> sidebar colapsable + top bar.
- Props: { user: { nombre, rol, sucursal }, navigation: NavItem[], onNavigate: (route)=>void }
- NavItem: { id, label, icon (SVG string), route, badge?: number, roles?: string[] }
- Responsive: sidebar width 280px expandido, 72px colapsado (solo iconos)
- PWA: safe-area-inset-bottom para iOS, theme-color meta dinámico
- Offline indicator: pequeño dot rojo/verde en header (navigator.onLine + SW status)
- Accesibilidad: landmark nav, aria-current="page", keyboard: Tab/Enter, Skip to main content
- Export: mount(container, props) -> { destroy(), setUser(user), setBadge(route, count) }
```

### 8. FormBuilder — Formularios declarativos (validación Zod-like, pasos)
**Archivo**: `stitch-prompt-form-builder.md`
```
Creá un componente Vanilla JS "FormBuilder" para formularios complejos (alta producto, cliente, usuario).
- Schema: array de FieldDef { name, label, type: 'text'|'email'|'number'|'select'|'textarea'|'file'|'image'|'switch'|'daterange'|'json', required, validation: (val)=>string|null, options?: {value,label}[], dependsOn?: string, steps?: number }
- Validación: en blur + en submit, muestra error bajo campo, resumen al tope
- Pasos (wizard): si steps>1, muestra stepper, next/prev, validación por paso
- Archivos: drag&drop zona, preview imagen, validación tipo/tamaño, subida chunked (opcional)
- JSON editor: textarea + CodeMirror-lite o Monaco si disponible (lazy load)
- Accesibilidad: labels asociados, aria-invalid, aria-describedby para errores, fieldset/legend para grupos
- Export: mount(container, { schema, initialValues, onSubmit, onChange }) -> { destroy(), setValues(), validate(), getValues() }
```

## FLUJO DE TRABAJO CON STITCH
1. Orquestador escribe `stitch-prompt-<componente>.md` en `.agentes/stitch/`
2. Vos copiás el prompt a Stitch AI (web)
3. Stitch devuelve código (React/HTML/CSS)
4. Vos **traducís a Vanilla JS** (quita JSX, usa template literals o `document.createElement`, adapta hooks a state simple)
5. Guardás en `src/frontend/components/<componente>/index.js` + `style.css`
6. Orquestador valida contra spec (accesibilidad, responsive, PWA, tests)

## NOTAS IMPORTANTES
- Stitch a veces genera React. **Tu trabajo es adaptar**, no usar React.
- Si Stitch no soporta Vanilla nativo, pedí "HTML + CSS + Vanilla JS" explícito.
- Componentes 3D/video: testea en dispositivo real (iOS Safari, Android Chrome).
- Bundle size target: <50KB gzipped total (sin three.js pesado; <model-viewer> ~30KB).
```

### 12.10 `.agentes/despliegue.md`
```markdown
# AGENTE: Despliegue — AWS Free Tier + Vercel + Docker + Caddy

## HERENCIA
- Padre: Orquestador Principal
- Contexto: CLAUDE.md + ECOMMERCE-ENLATADO-SPEC.md (sección 9) + .agentes/despliegue.md

## MISIÓN
Producir **documentación operativa** para deploy repetible, seguro y gratis (primer año).

## ENTRADAS
- `docker-compose.yml`, `Dockerfile*`, `Caddyfile`
- `ECOMMERCE-ENLATADO-SPEC.md` (sección 9)
- `docs/seguridad/secrets-management.md`
- `docs/afip/certificate-management.md`

## SALIDAS
- `docs/despliegue/aws-setup.md` — Paso a paso: VPC, SG, EC2, RDS, Secrets, IAM roles
- `docs/despliegue/ec2-userdata.sh` — Script init: Docker, Caddy, CloudWatch Agent, auto-updates
- `docs/despliegue/rds-config.md` — Parámetros PG: `shared_preload_libraries=pg_audit`, `rds.force_ssl=1`
- `docs/despliegue/vercel-config.md` — `vercel.json`, env vars, preview deployments, custom domain
- `docs/despliegue/caddy-config.md` — Caddyfile completo, rate limiting, logging, health checks
- `docs/despliegue/backup-restore.md` — pg_dump cron + S3 sync, restore test procedure
- `docs/despliegue/monitoring.md` — CloudWatch dashboards, alarmas (CPU>80%, RAM>85%, Disk>80%, DB connections>80%)
- `docs/despliegue/on-prem-guide.md` — Para cliente que hostea: Docker Compose + Caddy + backup local

## TAREAS ESPECÍFICAS
1. **EC2 User Data** script idempotente (cloud-init) que instala Docker, Caddy, CW Agent, configura logs.
2. **IAM Role** para EC2: `SecretsManagerReadWrite` (solo secrets del proyecto), `S3ReadWrite` (bucket PDFs), `CloudWatchLogsFullAccess`.
3. **RDS Parameter Group** custom: `log_statement=all`, `log_min_duration_statement=1000`, `pg_audit.log=all`.
4. **Secrets Manager**: 5 secrets (JWT priv/pub, AFIP cert, AFIP pass, DB pass). Rotación Lambda 90d.
5. **Vercel**: Conectar repo, `vercel.json` con `rewrites` para SPA, env vars `VITE_API_URL`.
6. **Health Checks**: `/health` (liveness), `/health/ready` (readiness - DB conectada, AFIP reachable).
7. **Zero-downtime deploy**: Blue-green en EC2 (dos contenedores, Caddy switch) o rolling update ECS Fargate.

## FORMATO RESPUESTA
```json
{
  "agente": "despliegue",
  "estado": "completado|en_progreso|bloqueado|esperando_input",
  "archivos_modificados": ["docs/despliegue/aws-setup.md", "docs/despliegue/caddy-config.md"],
  "decisiones_tomadas": ["ADR-DEP-001: Caddy en vez de ALB", "ADR-DEP-002: RDS Single-AZ free tier"],
  "riesgos_identificados": ["RISK-DEP-001: EC2 t3.micro CPU credits agotados bajo carga", "RISK-DEP-002: RDS 20GB se llena en 6 meses"],
  "preguntas_para_orquestador": ["¿Compramos dominio propio o usamos subdominio Vercel?", "¿Backup cross-region o mismo region?"],
  "proxima_accion_recomendada": "Escribir ec2-userdata.sh probado en VM local"
}
```
```

### 12.11 `.agentes/ci-cd.md`
```markdown
# AGENTE: CI/CD — GitHub Actions Pipeline

## HERENCIA
- Padre: Orquestador Principal
- Contexto: CLAUDE.md + ECOMMERCE-ENLATADO-SPEC.md (sección 10) + .agentes/ci-cd.md

## MISIÓN
Documentar y mantener el pipeline CI/CD: build, test, security, quality, deploy.

## ENTRADAS
- `.github/workflows/ci-cd.yml`
- `docker-compose.yml`, `Dockerfile*`
- `docs/despliegue/*.md`
- `docs/seguridad/dependency-policy.md`

## SALIDAS
- `docs/ci-cd/pipeline-overview.md` — Diagrama Mermaid del pipeline completo
- `docs/ci-cd/job-details.md` — Qué hace cada job, timeouts, recursos, caches
- `docs/ci-cd/secrets-management.md` — Qué secrets usa cada job, rotación, least privilege
- `docs/ci-cd/local-development.md` — Cómo replicar pipeline local (act, docker compose, dotnet test)
- `docs/ci-cd/troubleshooting.md` — Errores comunes y soluciones
- `docs/ci-cd/metrics.md` — Métricas a trackear: build time, test flakiness, deploy frequency, MTTR

## TAREAS ESPECÍFICAS
1. **Optimizar caches**: `actions/setup-dotnet` cache, `docker/build-push-action` cache (GHCR layer cache).
2. **Parallel jobs**: `build-test`, `security-scan`, `code-quality` en paralelo.
3. **Matrix testing**: Probar en Ubuntu + Windows (para compatibilidad path/file).
4. **Dependabot**: Configurar `.github/dependabot.yml` para NuGet + GitHub Actions + Docker base images.
5. **Semantic Versioning**: `gitversion` o `semantic-release` para tags automáticos.
6. **Deployment Gates**: Smoke tests, health checks, rollback automático si falla.
7. **Cost Control**: Self-hosted runners para builds pesados (opcional), cancelar workflows superseded.

## FORMATO RESPUESTA
```json
{
  "agente": "ci-cd",
  "estado": "completado|en_progreso|bloqueado|esperando_input",
  "archivos_modificados": ["docs/ci-cd/pipeline-overview.md", "docs/ci-cd/secrets-management.md"],
  "decisiones_tomadas": ["ADR-CICD-001: GHCR para imágenes", "ADR-CICD-002: Trivy + CodeQL gratis"],
  "riesgos_identificados": ["RISK-CICD-001: Secrets en logs si falla build", "RISK-CICD-002: Deploy manual bottleneck"],
  "preguntas_para_orquestador": ["¿Self-hosted runner en EC2 para ahorrar minutos?", "¿Semantic versioning automático o tags manuales?"],
  "proxima_accion_recomendada": "Configurar Dependabot + auto-merge para patch/minor"
}
```
```

### 12.12 `.agentes/api.md`
```markdown
# AGENTE: API — OpenAPI/Swagger Contract & Endpoints

## HERENCIA
- Padre: Orquestador Principal
- Contexto: CLAUDE.md + ECOMMERCE-ENLATADO-SPEC.md (sección 4) + .agentes/api.md

## MISIÓN
Mantener el **contrato OpenAPI 3.1** como single source of truth y documentar endpoints, schemas, errores, versionado.

## ENTRADAS
- `ECOMMERCE-ENLATADO-SPEC.md` (sección 4)
- `spec/openapi.yaml` (archivo maestro)
- `docs/requisitos/user-stories.md` (acceptance criteria)
- `docs/validacion/contract-tests.md`

## SALIDAS
- `spec/openapi.yaml` — Contrato completo (actualizar en cada cambio breaking)
- `docs/api/changelog.md` — Cambios por versión (breaking, deprecated, added)
- `docs/api/versioning.md` — Estrategia: URL path `/v1/`, header `Accept-Version`, SemVer
- `docs/api/auth.md` — Esquemas de seguridad (BearerAuth, TotpChallenge)
- `docs/api/rate-limiting.md` — Límites por endpoint, headers `Retry-After`, `X-RateLimit-*`
- `docs/api/errors.md` — Formato ProblemDetails RFC 9457, códigos por dominio
- `docs/api/examples.md` — Request/Response examples para cada endpoint

## TAREAS TÍPICAS
- "Actualiza openapi.yaml con nuevo endpoint POST /ventas/{id}/nota-credito"
- "Agrega schema `NotaCreditoRequest` y `NotaCreditoResponse`"
- "Documenta rate limiting específico para /auth/login (5/min) vs /productos (100/min)"
- "Genera client TypeScript y valida que compila en frontend"

## FORMATO RESPUESTA
```json
{
  "agente": "api",
  "estado": "completado|en_progreso|bloqueado|esperando_input",
  "archivos_modificados": ["spec/openapi.yaml", "docs/api/changelog.md"],
  "decisiones_tomadas": ["ADR-API-001: Versioning por URL path /v1/", "ADR-API-002: ProblemDetails RFC 9457"],
  "riesgos_identificados": ["RISK-API-001: Breaking change sin versionar rompe clientes"],
  "preguntas_para_orquestador": ["¿Deprecamos endpoints viejos o mantenemos ambos?"],
  "proxima_accion_recomendada": "Agregar webhooks MercadoPago/Toque a openapi.yaml"
}
```
```