using Ecommerce.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Ecommerce.Data;

public class AppDbContext : DbContext
{
    private readonly ICurrentSucursal _currentSucursal;

    public AppDbContext(DbContextOptions<AppDbContext> options, ICurrentSucursal currentSucursal) : base(options)
        => _currentSucursal = currentSucursal;

    public DbSet<Empresa> Empresas => Set<Empresa>();
    public DbSet<Sucursal> Sucursales => Set<Sucursal>();
    public DbSet<Usuario> Usuarios => Set<Usuario>();
    public DbSet<Producto> Productos => Set<Producto>();
    public DbSet<Variante> Variantes => Set<Variante>();
    public DbSet<Cliente> Clientes => Set<Cliente>();
    public DbSet<Venta> Ventas => Set<Venta>();
    public DbSet<VentaDetalle> VentasDetalle => Set<VentaDetalle>();
    public DbSet<Pago> Pagos => Set<Pago>();
    public DbSet<FacturaArca> FacturasArca => Set<FacturaArca>();
    public DbSet<Caja> Cajas => Set<Caja>();
    public DbSet<MovimientoCaja> MovimientosCaja => Set<MovimientoCaja>();
    public DbSet<ArqueoCaja> ArqueosCaja => Set<ArqueoCaja>();
    public DbSet<Proveedor> Proveedores => Set<Proveedor>();
    public DbSet<Compra> Compras => Set<Compra>();
    public DbSet<CompraDetalle> ComprasDetalle => Set<CompraDetalle>();
    public DbSet<MovimientoStock> MovimientosStock => Set<MovimientoStock>();
    public DbSet<CuentaCorrienteMovimiento> CtaCteMovimientos => Set<CuentaCorrienteMovimiento>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<TotpSecret> TotpSecrets => Set<TotpSecret>();
    public DbSet<Alerta> Alertas => Set<Alerta>();
    public DbSet<SuscripcionPush> SuscripcionesPush => Set<SuscripcionPush>();
    public DbSet<BarcodeSequence> BarcodeSequences => Set<BarcodeSequence>();
    public DbSet<ReservaStock> ReservasStock => Set<ReservaStock>();
    public DbSet<Pedido> Pedidos => Set<Pedido>();
    public DbSet<ConteoFisico> ConteosFisicos => Set<ConteoFisico>();
    public DbSet<ConteoFisicoItem> ConteoFisicoItems => Set<ConteoFisicoItem>();
    public DbSet<CambioTalle> CambiosTalle => Set<CambioTalle>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);
        var fechaSeed = new DateTime(2026, 12, 12, 0, 0, 0, DateTimeKind.Utc);

        b.Entity<Empresa>(e =>
        {
            e.HasIndex(x => x.Cuit).IsUnique();
            e.Property(x => x.RazonSocial).HasMaxLength(200).IsRequired();
            e.Property(x => x.Cuit).HasMaxLength(13).IsRequired();
            e.Property(x => x.LogoUrl).HasMaxLength(500);
            e.Property(x => x.Plan).HasConversion<string>().HasMaxLength(20);
            e.HasData(new Empresa { Id = 1, RazonSocial = "Enlatado Demo S.A.", Cuit = "20-12345678-9", Plan = PlanTipo.SaaS, Activa = true, Creada = fechaSeed });
        });
        b.Entity<Sucursal>(e =>
        {
            e.HasIndex(x => new { x.EmpresaId, x.PuntoVentaArca }).IsUnique();
            e.Property(x => x.Nombre).HasMaxLength(200).IsRequired();
            e.Property(x => x.Direccion).HasMaxLength(300);
            e.Property(x => x.Telefono).HasMaxLength(30);
            e.Property(x => x.Email).HasMaxLength(200);
            e.Property(x => x.CuitArca).HasMaxLength(13); e.Property(x => x.CondicionIva).HasMaxLength(30).IsRequired(); e.Property(x => x.AmbienteArca).HasMaxLength(20); e.Property(x => x.CertificadoArcaSecretRef).HasMaxLength(500); e.Property(x => x.ClavePrivadaArcaSecretRef).HasMaxLength(500);
            e.HasOne(x => x.Empresa).WithMany(x => x.Sucursales).HasForeignKey(x => x.EmpresaId).OnDelete(DeleteBehavior.Restrict);
            e.HasData(new Sucursal { Id = 1, EmpresaId = 1, Nombre = "Sucursal Centro (Demo)", PuntoVentaArca = 1, EsPrincipal = true, Activa = true });
        });

        b.Entity<Producto>(e =>
        {
            Tenant(e);
            e.HasIndex(x => new { x.SucursalId, x.Codigo }).IsUnique();
            e.HasIndex(x => new { x.SucursalId, x.Activo });
            e.Property(x => x.Codigo).HasMaxLength(64).IsRequired(); e.Property(x => x.Nombre).HasMaxLength(200).IsRequired();
            e.Property(x => x.Descripcion).HasMaxLength(1000); e.Property(x => x.ImagenUrl).HasMaxLength(500);
            e.Property(x => x.Modelo3dUrl).HasMaxLength(500); e.Property(x => x.VideoReelUrl).HasMaxLength(500);
            e.Property(x => x.PrecioLista).HasPrecision(18, 2); e.Property(x => x.PrecioCosto).HasPrecision(18, 2);
            e.Property(x => x.AlicuotaIva).HasPrecision(5, 2);
            e.Property(x => x.StockActual).HasPrecision(18, 3); e.Property(x => x.StockMinimo).HasPrecision(18, 3);
            e.Property(x => x.Unidad).HasConversion<string>().HasMaxLength(20); e.Property(x => x.Atributos).HasColumnType("jsonb");
            e.HasIndex(x => x.Atributos).HasMethod("gin");
            e.HasOne(x => x.Sucursal).WithMany(x => x.Productos).HasForeignKey(x => x.SucursalId).OnDelete(DeleteBehavior.Restrict);
            e.ToTable(t => { t.HasCheckConstraint("CK_Productos_PrecioLista_NoNegativo", "\"PrecioLista\" >= 0"); t.HasCheckConstraint("CK_Productos_PrecioCosto_NoNegativo", "\"PrecioCosto\" >= 0"); t.HasCheckConstraint("CK_Productos_StockActual_NoNegativo", "\"StockActual\" >= 0"); t.HasCheckConstraint("CK_Productos_StockMinimo_NoNegativo", "\"StockMinimo\" >= 0"); });
        });
        b.Entity<Variante>(e =>
        {
            e.HasIndex(x => new { x.ProductoId, x.Sku }).IsUnique(); 
            e.HasIndex(x => new { x.ProductoId, x.Talle, x.Color }).IsUnique(); // Unicidad (ProductoId, Talle, Color)
            e.Property(x => x.Sku).HasMaxLength(64).IsRequired(); 
            e.Property(x => x.Nombre).HasMaxLength(200).IsRequired();
            e.Property(x => x.Talle).HasMaxLength(50); // Ej: "42", "M", "Único"
            e.Property(x => x.Color).HasMaxLength(50); // Ej: "Rojo", "Negro", "Sin color"
            e.Property(x => x.CodigoBarras).HasMaxLength(64);
            // Índice filtrado para escaneo rápido por código (WHERE CodigoBarras IS NOT NULL).
            // No es único global: el mismo EAN de fábrica puede existir en otra sucursal.
            // La unicidad POR sucursal se impone en BarcodeService.AsignarCodigoAVarianteAsync.
            e.HasIndex(x => x.CodigoBarras).HasFilter("\"CodigoBarras\" IS NOT NULL");
            e.Property(x => x.PrecioExtra).HasPrecision(18, 2); 
            e.Property(x => x.StockActual).HasPrecision(18, 3); 
            e.Property(x => x.StockMinimo).HasPrecision(18, 3);
            e.Property(x => x.Atributos).HasColumnType("jsonb"); 
            e.HasIndex(x => x.Atributos).HasMethod("gin");
            e.HasOne(x => x.Producto).WithMany(x => x.Variantes).HasForeignKey(x => x.ProductoId).OnDelete(DeleteBehavior.Cascade);
            e.ToTable(t => 
            { 
                t.HasCheckConstraint("CK_Variantes_StockActual_NoNegativo", "\"StockActual\" >= 0"); 
                t.HasCheckConstraint("CK_Variantes_StockMinimo_NoNegativo", "\"StockMinimo\" >= 0"); 
            });
            e.HasQueryFilter(x => x.Producto.SucursalId == _currentSucursal.SucursalId);
        });

        b.Entity<Usuario>(e =>
        {
            e.HasIndex(x => x.Email).IsUnique(); e.Property(x => x.Email).HasMaxLength(254).IsRequired(); e.Property(x => x.PasswordHash).HasMaxLength(256).IsRequired(); e.Property(x => x.NombreCompleto).HasMaxLength(200).IsRequired(); e.Property(x => x.Rol).HasConversion<string>().HasMaxLength(20);
            e.HasOne(x => x.Empresa).WithMany(x => x.Usuarios).HasForeignKey(x => x.EmpresaId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Sucursal).WithMany(x => x.Usuarios).HasForeignKey(x => x.SucursalId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<Cliente>(e => { Tenant(e); e.HasIndex(x => new { x.SucursalId, x.Documento }); e.Property(x => x.Nombre).HasMaxLength(200).IsRequired(); e.Property(x => x.Documento).HasMaxLength(20); e.Property(x => x.SaldoCuentaCorriente).HasPrecision(18, 2); });
        b.Entity<Venta>(e => 
        { 
            Tenant(e); 
            e.HasIndex(x => new { x.SucursalId, x.Fecha }); 
            e.Property(x => x.Subtotal).HasPrecision(18, 2); 
            e.Property(x => x.Descuento).HasPrecision(18, 2); 
            e.Property(x => x.Total).HasPrecision(18, 2); 
            e.Property(x => x.Estado).HasConversion<string>().HasMaxLength(20); 
            e.Property(x => x.Observaciones).HasMaxLength(1000);
            // UsuarioId nullable: ventas online no tienen vendedor
            e.HasOne(x => x.Usuario).WithMany().HasForeignKey(x => x.UsuarioId).OnDelete(DeleteBehavior.SetNull);
        });
        b.Entity<VentaDetalle>(e => { Tenant(e); e.Property(x => x.Cantidad).HasPrecision(18, 3); e.Property(x => x.PrecioUnitario).HasPrecision(18, 2); e.Property(x => x.CostoUnitario).HasPrecision(18, 2); e.Property(x => x.AlicuotaIva).HasPrecision(5, 2); e.Property(x => x.Descuento).HasPrecision(18, 2); e.Property(x => x.Subtotal).HasPrecision(18, 2); });
        b.Entity<Pago>(e => 
        { 
            Tenant(e); 
            e.Property(x => x.Monto).HasPrecision(18, 2); 
            e.Property(x => x.Medio).HasConversion<string>().HasMaxLength(30); 
            e.Property(x => x.Estado).HasConversion<string>().HasMaxLength(20); 
            e.Property(x => x.ReferenciaExterna).HasMaxLength(200); 
            e.Property(x => x.Metadatos).HasColumnType("jsonb");
            // VentaId nullable: pagos tardíos sin stock (ADevolver) no tienen venta asociada
            // FK compuesta (VentaId, SucursalId): en PostgreSQL, si VentaId es NULL no se valida la FK
            e.HasOne(x => x.Venta).WithMany(x => x.Pagos).HasForeignKey(x => new { x.VentaId, x.SucursalId }).HasPrincipalKey(x => new { x.Id, x.SucursalId }).OnDelete(DeleteBehavior.SetNull).IsRequired(false);
        });
        b.Entity<FacturaArca>(e => { Tenant(e); e.HasIndex(x => new { x.PuntoVenta, x.NumeroComprobante, x.Tipo }).IsUnique(); e.HasIndex(x => x.VentaId).IsUnique(); e.Property(x => x.Tipo).HasConversion<int>(); e.Property(x => x.Estado).HasConversion<string>().HasMaxLength(20); e.Property(x => x.Observaciones).HasMaxLength(2000); e.Property(x => x.XmlRequest).HasColumnType("text"); e.Property(x => x.XmlResponse).HasColumnType("text"); e.Property(x => x.PdfUrl).HasMaxLength(500); });
        b.Entity<Caja>(e => { Tenant(e); e.Property(x => x.Nombre).HasMaxLength(100).IsRequired(); });
        b.Entity<MovimientoCaja>(e => { Tenant(e); e.Property(x => x.Monto).HasPrecision(18, 2); e.Property(x => x.MedioPago).HasConversion<string>().HasMaxLength(30); e.Property(x => x.Tipo).HasMaxLength(30).IsRequired(); e.Property(x => x.Descripcion).HasMaxLength(500).IsRequired(); });
        b.Entity<ArqueoCaja>(e => { Tenant(e); e.Property(x => x.EfectivoInicial).HasPrecision(18, 2); e.Property(x => x.EfectivoFinal).HasPrecision(18, 2); e.Property(x => x.EfectivoSistema).HasPrecision(18, 2); e.Property(x => x.Diferencia).HasPrecision(18, 2); e.Property(x => x.Estado).HasConversion<string>().HasMaxLength(20); e.Property(x => x.Observaciones).HasMaxLength(1000); });
        b.Entity<Proveedor>(e => { Tenant(e); e.HasIndex(x => new { x.SucursalId, x.Cuit }); e.Property(x => x.Nombre).HasMaxLength(200).IsRequired(); e.Property(x => x.Cuit).HasMaxLength(13); e.Property(x => x.Email).HasMaxLength(254); e.Property(x => x.Telefono).HasMaxLength(30); e.Property(x => x.Direccion).HasMaxLength(300); });
        b.Entity<Compra>(e => { Tenant(e); e.HasIndex(x => new { x.SucursalId, x.Fecha }); e.Property(x => x.Total).HasPrecision(18, 2); e.Property(x => x.Estado).HasConversion<string>().HasMaxLength(20); });
        b.Entity<CompraDetalle>(e => { Tenant(e); e.Property(x => x.Cantidad).HasPrecision(18, 3); e.Property(x => x.CantidadSolicitada).HasPrecision(18, 3); e.Property(x => x.CantidadRecibida).HasPrecision(18, 3); e.Property(x => x.PrecioUnitario).HasPrecision(18, 2); e.Property(x => x.Subtotal).HasPrecision(18, 2); });
        b.Entity<MovimientoStock>(e => 
        { 
            Tenant(e); 
            e.HasIndex(x => new { x.SucursalId, x.FechaUtc }); 
            e.HasIndex(x => new { x.SucursalId, x.ProductoId, x.VarianteId });
            e.Property(x => x.Cantidad).HasPrecision(18, 3); 
            e.Property(x => x.Tipo).HasConversion<string>().HasMaxLength(30).IsRequired(); 
            e.Property(x => x.StockResultante).HasPrecision(18, 3);
            e.Property(x => x.Motivo).HasMaxLength(500);
            e.Property(x => x.Referencia).HasMaxLength(200); 
            e.Property(x => x.FechaUtc).IsRequired();
        });
        b.Entity<CuentaCorrienteMovimiento>(e => { Tenant(e); e.HasIndex(x => new { x.SucursalId, x.ClienteId, x.Fecha }); e.Property(x => x.Monto).HasPrecision(18, 2); e.Property(x => x.Tipo).HasMaxLength(30).IsRequired(); e.Property(x => x.Descripcion).HasMaxLength(500); });
        b.Entity<RefreshToken>(e => { Tenant(e); e.HasIndex(x => x.TokenHash).IsUnique(); e.Property(x => x.TokenHash).HasMaxLength(64).IsRequired(); e.Property(x => x.JwtId).HasMaxLength(100); e.Property(x => x.RevocadoPor).HasMaxLength(64); e.Property(x => x.ReemplazadoPor).HasMaxLength(64); });
        b.Entity<TotpSecret>(e => { Tenant(e); e.HasIndex(x => x.UsuarioId).IsUnique(); e.Property(x => x.SecretBase32).HasMaxLength(64).IsRequired(); });
        b.Entity<Alerta>(e => 
        { 
            Tenant(e); 
            e.HasIndex(x => new { x.SucursalId, x.FechaUtc }); 
            e.HasIndex(x => new { x.SucursalId, x.Leida });
            e.Property(x => x.Tipo).HasMaxLength(50).IsRequired(); 
            e.Property(x => x.Mensaje).HasMaxLength(1000).IsRequired(); 
            e.Property(x => x.FechaUtc).IsRequired();
        });

        // SuscripcionPush (p7e): Web Push VAPID subscriptions
        b.Entity<SuscripcionPush>(e =>
        {
            Tenant(e);
            e.HasIndex(x => new { x.SucursalId, x.UsuarioId });
            e.HasIndex(x => x.Endpoint).IsUnique(); // Un endpoint por suscripción global
            e.Property(x => x.Endpoint).HasMaxLength(500).IsRequired();
            e.Property(x => x.P256dh).HasMaxLength(100).IsRequired(); // base64url ~88 chars
            e.Property(x => x.Auth).HasMaxLength(50).IsRequired();    // base64url ~24 chars
            e.HasOne(x => x.Usuario).WithMany().HasForeignKey(x => x.UsuarioId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Sucursal).WithMany().HasForeignKey(x => x.SucursalId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<BarcodeSequence>(e =>
        {
            Tenant(e);
            e.HasIndex(x => new { x.SucursalId, x.Prefijo }).IsUnique();
            e.Property(x => x.Prefijo).HasMaxLength(2).IsRequired();
            e.Property(x => x.UltimoNumero).HasDefaultValue(0L);
        });

        // ReservaStock (p7c): reserva de stock para pedidos online
        b.Entity<ReservaStock>(e =>
        {
            Tenant(e);
            e.HasIndex(x => new { x.SucursalId, x.Estado });
            e.HasIndex(x => new { x.SucursalId, x.VenceUtc });
            e.HasIndex(x => new { x.SucursalId, x.ProductoId, x.VarianteId });
            // Idempotencia del webhook NO pasa por índice único acá: un pedido multi-ítem crea
            // varias reservas con la misma ReferenciaPago. La idempotencia la da el chequeo en
            // transacción del webhook (advisory lock por payment id) + el claim atómico
            // Estado='Activa'→'Confirmada'/'Liberada' en StockService.
            e.HasIndex(x => x.ReferenciaPago);
            e.Property(x => x.Cantidad).HasPrecision(18, 3);
            e.Property(x => x.Estado).HasConversion<string>().HasMaxLength(20).IsRequired();
            e.Property(x => x.VenceUtc).IsRequired();
            e.Property(x => x.ReferenciaPago).HasMaxLength(200);
            e.HasOne(x => x.Producto).WithMany().HasForeignKey(x => new { x.ProductoId, x.SucursalId }).HasPrincipalKey(x => new { x.Id, x.SucursalId }).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Variante).WithMany().HasForeignKey(x => x.VarianteId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.MovimientoStock).WithMany().HasForeignKey(x => x.MovimientoStockId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.Pedido).WithMany().HasForeignKey(x => x.PedidoId).OnDelete(DeleteBehavior.SetNull);
            e.ToTable(t => t.HasCheckConstraint("CK_ReservaStock_Cantidad_Positiva", "\"Cantidad\" > 0"));
        });

        // Pedido online (p7c)
        b.Entity<Pedido>(e =>
        {
            Tenant(e);
            e.HasIndex(x => new { x.SucursalId, x.Estado });
            e.HasIndex(x => new { x.SucursalId, x.Creado });
            e.Property(x => x.Total).HasPrecision(18, 2);
            e.Property(x => x.Estado).HasConversion<string>().HasMaxLength(20).IsRequired();
            e.Property(x => x.ItemsJson).HasColumnType("jsonb").IsRequired();
            e.Property(x => x.Observaciones).HasMaxLength(1000);
            e.HasOne(x => x.Cliente).WithMany().HasForeignKey(x => new { x.ClienteId, x.SucursalId }).HasPrincipalKey(x => new { x.Id, x.SucursalId }).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.Pago).WithMany().HasForeignKey(x => x.PagoId).OnDelete(DeleteBehavior.SetNull);
        });

        // ConteoFisico (p7d)
        b.Entity<ConteoFisico>(e =>
        {
            Tenant(e);
            e.HasIndex(x => new { x.SucursalId, x.Estado });
            e.HasIndex(x => new { x.SucursalId, x.FechaApertura });
            e.Property(x => x.Estado).HasConversion<string>().HasMaxLength(20).IsRequired();
            e.Property(x => x.Observaciones).HasMaxLength(1000);
            e.Property(x => x.StockSnapshotJson).HasColumnType("jsonb").IsRequired();
            e.HasOne(x => x.Usuario).WithMany().HasForeignKey(x => x.UsuarioId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Sucursal).WithMany().HasForeignKey(x => x.SucursalId).OnDelete(DeleteBehavior.Restrict);
        });

        // ConteoFisicoItem (p7d)
        b.Entity<ConteoFisicoItem>(e =>
        {
            Tenant(e);
            e.HasIndex(x => new { x.ConteoFisicoId, x.ProductoId, x.VarianteId }).IsUnique();
            e.HasIndex(x => new { x.SucursalId, x.ConteoFisicoId });
            e.Property(x => x.CantidadContada).HasPrecision(18, 3);
            e.Property(x => x.StockSistema).HasPrecision(18, 3);
            e.HasOne(x => x.ConteoFisico).WithMany(x => x.Items).HasForeignKey(x => x.ConteoFisicoId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Producto).WithMany().HasForeignKey(x => new { x.ProductoId, x.SucursalId }).HasPrincipalKey(x => new { x.Id, x.SucursalId }).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Variante).WithMany().HasForeignKey(x => x.VarianteId).OnDelete(DeleteBehavior.Restrict);
        });

        // CambioTalle (p7d)
        b.Entity<CambioTalle>(e =>
        {
            Tenant(e);
            e.HasIndex(x => new { x.SucursalId, x.Fecha });
            e.Property(x => x.CantidadDevuelta).HasPrecision(18, 3);
            e.Property(x => x.PrecioDevuelta).HasPrecision(18, 2);
            e.Property(x => x.CantidadVendida).HasPrecision(18, 3);
            e.Property(x => x.PrecioVendida).HasPrecision(18, 2);
            e.Property(x => x.DiferenciaPrecio).HasPrecision(18, 2);
            e.Property(x => x.Observaciones).HasMaxLength(1000);
            e.HasOne(x => x.Usuario).WithMany().HasForeignKey(x => x.UsuarioId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Sucursal).WithMany().HasForeignKey(x => x.SucursalId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.VarianteDevuelta).WithMany().HasForeignKey(x => x.VarianteDevueltaId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.VarianteVendida).WithMany().HasForeignKey(x => x.VarianteVendidaId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.MovimientoDevolucion).WithMany().HasForeignKey(x => x.MovimientoDevolucionId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.MovimientoVenta).WithMany().HasForeignKey(x => x.MovimientoVentaId).OnDelete(DeleteBehavior.Restrict);
        });

        // Relaciones tenant-consistentes: las filas hijas no pueden apuntar a padres de otra sucursal.
        b.Entity<Cliente>().HasAlternateKey(x => new { x.Id, x.SucursalId });
        b.Entity<Producto>().HasAlternateKey(x => new { x.Id, x.SucursalId });
        b.Entity<Caja>().HasAlternateKey(x => new { x.Id, x.SucursalId });
        b.Entity<Proveedor>().HasAlternateKey(x => new { x.Id, x.SucursalId });
        b.Entity<Compra>().HasAlternateKey(x => new { x.Id, x.SucursalId });
        b.Entity<Venta>().HasAlternateKey(x => new { x.Id, x.SucursalId });
        b.Entity<ConteoFisico>().HasAlternateKey(x => new { x.Id, x.SucursalId });
        b.Entity<CambioTalle>().HasAlternateKey(x => new { x.Id, x.SucursalId });
        b.Entity<Venta>().HasOne(x => x.Cliente).WithMany(x => x.Ventas).HasForeignKey(x => new { x.ClienteId, x.SucursalId }).HasPrincipalKey(x => new { x.Id, x.SucursalId }).OnDelete(DeleteBehavior.Restrict);
        b.Entity<Venta>().HasOne(x => x.Caja).WithMany(x => x.Ventas).HasForeignKey(x => new { x.CajaId, x.SucursalId }).HasPrincipalKey(x => new { x.Id, x.SucursalId }).OnDelete(DeleteBehavior.Restrict);
        b.Entity<VentaDetalle>().HasOne(x => x.Venta).WithMany(x => x.Detalles).HasForeignKey(x => new { x.VentaId, x.SucursalId }).HasPrincipalKey(x => new { x.Id, x.SucursalId }).OnDelete(DeleteBehavior.Cascade);
        b.Entity<Pago>().HasOne(x => x.Venta).WithMany(x => x.Pagos).HasForeignKey(x => new { x.VentaId, x.SucursalId }).HasPrincipalKey(x => new { x.Id, x.SucursalId }).OnDelete(DeleteBehavior.Cascade);
        b.Entity<FacturaArca>().HasOne(x => x.Venta).WithOne(x => x.FacturaArca).HasForeignKey<FacturaArca>(x => new { x.VentaId, x.SucursalId }).HasPrincipalKey<Venta>(x => new { x.Id, x.SucursalId }).OnDelete(DeleteBehavior.Restrict);
        b.Entity<ArqueoCaja>().HasOne(x => x.Caja).WithMany(x => x.Arqueos).HasForeignKey(x => new { x.CajaId, x.SucursalId }).HasPrincipalKey(x => new { x.Id, x.SucursalId }).OnDelete(DeleteBehavior.Restrict);
        b.Entity<MovimientoCaja>().HasOne(x => x.Caja).WithMany(x => x.Movimientos).HasForeignKey(x => new { x.CajaId, x.SucursalId }).HasPrincipalKey(x => new { x.Id, x.SucursalId }).OnDelete(DeleteBehavior.Restrict);
        b.Entity<Compra>().HasOne(x => x.Proveedor).WithMany(x => x.Compras).HasForeignKey(x => new { x.ProveedorId, x.SucursalId }).HasPrincipalKey(x => new { x.Id, x.SucursalId }).OnDelete(DeleteBehavior.Restrict);
        b.Entity<CompraDetalle>().HasOne(x => x.Compra).WithMany(x => x.Detalles).HasForeignKey(x => new { x.CompraId, x.SucursalId }).HasPrincipalKey(x => new { x.Id, x.SucursalId }).OnDelete(DeleteBehavior.Cascade);
        b.Entity<CuentaCorrienteMovimiento>().HasOne(x => x.Cliente).WithMany(x => x.CtaCteMovimientos).HasForeignKey(x => new { x.ClienteId, x.SucursalId }).HasPrincipalKey(x => new { x.Id, x.SucursalId }).OnDelete(DeleteBehavior.Restrict);
        b.Entity<MovimientoStock>().HasOne(x => x.Producto).WithMany().HasForeignKey(x => new { x.ProductoId, x.SucursalId }).HasPrincipalKey(x => new { x.Id, x.SucursalId }).OnDelete(DeleteBehavior.Restrict);
        b.Entity<MovimientoStock>().HasOne(x => x.Variante).WithMany().HasForeignKey(x => x.VarianteId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<MovimientoStock>().HasOne(x => x.Usuario).WithMany().HasForeignKey(x => x.UsuarioId).OnDelete(DeleteBehavior.SetNull);
        b.Entity<RefreshToken>().HasOne(x => x.Usuario).WithMany(x => x.RefreshTokens).HasForeignKey(x => x.UsuarioId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<TotpSecret>().HasOne(x => x.Usuario).WithOne(x => x.TotpSecret).HasForeignKey<TotpSecret>(x => x.UsuarioId).OnDelete(DeleteBehavior.Cascade);
        // ConteoFisico relationships
        b.Entity<ConteoFisicoItem>().HasOne(x => x.ConteoFisico).WithMany(x => x.Items).HasForeignKey(x => new { x.ConteoFisicoId, x.SucursalId }).HasPrincipalKey(x => new { x.Id, x.SucursalId }).OnDelete(DeleteBehavior.Cascade);
        // CambioTalle relationships
        b.Entity<CambioTalle>().HasOne(x => x.VarianteDevuelta).WithMany().HasForeignKey(x => x.VarianteDevueltaId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<CambioTalle>().HasOne(x => x.VarianteVendida).WithMany().HasForeignKey(x => x.VarianteVendidaId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<CambioTalle>().HasOne(x => x.MovimientoDevolucion).WithMany().HasForeignKey(x => new { x.MovimientoDevolucionId, x.SucursalId }).HasPrincipalKey(x => new { x.Id, x.SucursalId }).OnDelete(DeleteBehavior.Restrict);
        b.Entity<CambioTalle>().HasOne(x => x.MovimientoVenta).WithMany().HasForeignKey(x => new { x.MovimientoVentaId, x.SucursalId }).HasPrincipalKey(x => new { x.Id, x.SucursalId }).OnDelete(DeleteBehavior.Restrict);
        // ReservaStock y Pedido no tienen navegaciones de colección en el padre, se accede via FK en ReservaStock

        foreach (var type in b.Model.GetEntityTypes())
        {
            if (typeof(ITenantEntity).IsAssignableFrom(type.ClrType))
            {
                var parameter = System.Linq.Expressions.Expression.Parameter(type.ClrType, "e");
                var tenantId = System.Linq.Expressions.Expression.Property(parameter, nameof(ITenantEntity.SucursalId));
                // IMPORTANTE: la expresión debe nacer en `this` (el DbContext), NO en
                // Expression.Constant(_currentSucursal). EF Core parametriza el acceso a
                // miembros del contexto y lo evalúa en CADA ejecución (por request/scope);
                // si nace en una constante cualquiera, EF la evalúa una sola vez al compilar
                // la query y el valor de SucursalId queda fijo en la query cacheada.
                var currentId = System.Linq.Expressions.Expression.Property(
                    System.Linq.Expressions.Expression.Constant(this),
                    typeof(AppDbContext).GetProperty(nameof(CurrentSucursalId), System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!);
                type.SetQueryFilter(System.Linq.Expressions.Expression.Lambda(System.Linq.Expressions.Expression.Equal(tenantId, currentId), parameter));
            }
        }
    }

    private static void Tenant<TEntity>(Microsoft.EntityFrameworkCore.Metadata.Builders.EntityTypeBuilder<TEntity> e) where TEntity : class, ITenantEntity
        => e.HasIndex(x => x.SucursalId);

    private int CurrentSucursalId => _currentSucursal.SucursalId;

    public override int SaveChanges(bool acceptAllChangesOnSuccess) { ApplyAudit(); return base.SaveChanges(acceptAllChangesOnSuccess); }
    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) { ApplyAudit(); return base.SaveChangesAsync(cancellationToken); }
    private void ApplyAudit()
    {
        foreach (var entry in ChangeTracker.Entries<RefreshToken>().Where(x => x.State == EntityState.Added))
            entry.Entity.SucursalId = entry.Entity.Usuario?.SucursalId ?? _currentSucursal.SucursalId;
        foreach (var entry in ChangeTracker.Entries<TotpSecret>().Where(x => x.State == EntityState.Added))
            entry.Entity.SucursalId = entry.Entity.Usuario?.SucursalId ?? _currentSucursal.SucursalId;
        foreach (var entry in ChangeTracker.Entries<IAuditable>())
        {
            if (entry.State == EntityState.Added) entry.Entity.Creado = DateTime.UtcNow;
            else if (entry.State == EntityState.Modified) entry.Entity.Actualizado = DateTime.UtcNow;
        }
    }
}
