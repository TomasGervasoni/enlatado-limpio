using Ecommerce.Api.Common;
using Ecommerce.Api.Services.Stock;
using Ecommerce.Data;
using Ecommerce.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Ecommerce.Api.Features.Compras;

public sealed class ComprasModule : IEndpointModule
{
    public static void Map(IEndpointRouteBuilder app)
    {
        var p = app.MapGroup("/api/v1/proveedores");
        p.MapGet("", ListProviders).RequireAuthorization("compras.ver");
        p.MapPost("", CreateProvider).RequireAuthorization("compras.editar");
        p.MapGet("/{id:int}", GetProvider).RequireAuthorization("compras.ver");
        p.MapPut("/{id:int}", UpdateProvider).RequireAuthorization("compras.editar");
        p.MapDelete("/{id:int}", DeleteProvider).RequireAuthorization("compras.editar");
        p.MapGet("/{id:int}/cuenta-corriente", ProviderLedger).RequireAuthorization("compras.ver");

        var c = app.MapGroup("/api/v1/compras");
        c.MapGet("", ListPurchases).RequireAuthorization("compras.ver");
        c.MapPost("", CreatePurchase).RequireAuthorization("compras.editar");
        c.MapGet("/{id:int}", GetPurchase).RequireAuthorization("compras.ver");
        c.MapPut("/{id:int}", UpdatePurchase).RequireAuthorization("compras.editar");
        c.MapPost("/{id:int}/recepcion", Receive).RequireAuthorization("compras.editar");
        c.MapPost("/{id:int}/anular-recepcion", ReverseReception).RequireAuthorization("compras.editar");
    }

    private static IQueryable<Proveedor> Providers(AppDbContext db, ITenantContext t) => db.Proveedores.Where(x => x.SucursalId == t.SucursalId);
    private static IQueryable<Compra> Purchases(AppDbContext db, ITenantContext t) => db.Compras.Where(x => x.SucursalId == t.SucursalId);
    private static async Task<IResult> ListProviders(int page = 1, int pageSize = 20, string? q = null, bool? activo = null, AppDbContext db = null!, ITenantContext tenant = null!, CancellationToken ct = default)
    {
        if (!PageValid(page, pageSize) || tenant.SucursalId < 1 || q?.Length > 100) return ApiProblemDetails.Validation("Filtros inválidos.");
        var query = Providers(db, tenant);
        if (!string.IsNullOrWhiteSpace(q)) query = query.Where(x => x.Nombre.Contains(q) || (x.Cuit != null && x.Cuit.Contains(q)));
        if (activo.HasValue) query = query.Where(x => x.Activo == activo);
        var total = await query.CountAsync(ct);
        var rows = await query.OrderBy(x => x.Nombre).Skip((page - 1) * pageSize).Take(pageSize).Select(x => new ProveedorView(x.Id, x.SucursalId, x.Nombre, x.Cuit, x.Email, x.Telefono, x.Direccion, x.Activo)).ToListAsync(ct);
        return Results.Ok(new PageResult<ProveedorView>(rows, page, pageSize, total, (int)Math.Ceiling(total / (double)pageSize)));
    }
    private static async Task<IResult> GetProvider(int id, AppDbContext db, ITenantContext tenant, CancellationToken ct) => id < 1 ? ApiProblemDetails.Validation("ID inválido.") : await Providers(db, tenant).Where(x => x.Id == id).Select(x => new ProveedorView(x.Id, x.SucursalId, x.Nombre, x.Cuit, x.Email, x.Telefono, x.Direccion, x.Activo)).FirstOrDefaultAsync(ct) is { } v ? Results.Ok(v) : Results.NotFound();
    private static async Task<IResult> CreateProvider(ProveedorRequest req, AppDbContext db, ITenantContext tenant, CancellationToken ct)
    {
        var error = ValidateProvider(req); if (error != null || tenant.SucursalId < 1) return ApiProblemDetails.Validation(error ?? "Sucursal inválida.");
        var cuit = NormalizeCuit(req.Cuit);
        if (cuit != null && await Providers(db, tenant).AnyAsync(x => x.Cuit == cuit, ct)) return Results.Conflict("CUIT ya registrado.");
        var entity = new Proveedor { SucursalId = tenant.SucursalId, Nombre = req.Nombre.Trim(), Cuit = cuit, Email = Clean(req.Email), Telefono = Clean(req.Telefono), Direccion = Clean(req.Direccion) };
        db.Proveedores.Add(entity); await db.SaveChangesAsync(ct); return Results.Created($"/api/v1/proveedores/{entity.Id}", ToView(entity));
    }
    private static async Task<IResult> UpdateProvider(int id, ProveedorRequest req, AppDbContext db, ITenantContext tenant, CancellationToken ct)
    {
        var error = ValidateProvider(req); if (id < 1 || error != null) return ApiProblemDetails.Validation(error ?? "ID inválido.");
        var entity = await Providers(db, tenant).FirstOrDefaultAsync(x => x.Id == id, ct); if (entity is null) return Results.NotFound();
        var cuit = NormalizeCuit(req.Cuit); if (cuit != null && await Providers(db, tenant).AnyAsync(x => x.Id != id && x.Cuit == cuit, ct)) return Results.Conflict("CUIT ya registrado.");
        entity.Nombre = req.Nombre.Trim(); entity.Cuit = cuit; entity.Email = Clean(req.Email); entity.Telefono = Clean(req.Telefono); entity.Direccion = Clean(req.Direccion); entity.Actualizado = DateTime.UtcNow;
        await db.SaveChangesAsync(ct); return Results.Ok(ToView(entity));
    }
    private static async Task<IResult> DeleteProvider(int id, AppDbContext db, ITenantContext tenant, CancellationToken ct)
    {
        if (id < 1) return ApiProblemDetails.Validation("ID inválido."); var entity = await Providers(db, tenant).FirstOrDefaultAsync(x => x.Id == id, ct); if (entity is null) return Results.NotFound(); entity.Activo = false; entity.Actualizado = DateTime.UtcNow; await db.SaveChangesAsync(ct); return Results.NoContent();
    }
    private static async Task<IResult> ProviderLedger(int id, AppDbContext db, ITenantContext tenant, CancellationToken ct)
    {
        if (id < 1) return ApiProblemDetails.Validation("ID inválido."); var provider = await Providers(db, tenant).Where(x => x.Id == id).Select(x => new { x.Id, x.Nombre }).FirstOrDefaultAsync(ct); if (provider is null) return Results.NotFound();
        var purchases = await Purchases(db, tenant).Where(x => x.ProveedorId == id && (x.Estado == EstadoCompra.Recibida || x.Estado == EstadoCompra.Facturada)).OrderBy(x => x.Fecha).Select(x => new LedgerRow(x.Id, x.Fecha, "Deuda", x.Total, "Compra recibida")).ToListAsync(ct);
        return Results.Ok(new { proveedorId = provider.Id, proveedorNombre = provider.Nombre, deuda = purchases.Sum(x => x.Monto), pagos = 0m, saldo = purchases.Sum(x => x.Monto), movimientos = purchases });
    }

    private static async Task<IResult> ListPurchases(int page = 1, int pageSize = 20, DateTime? desde = null, DateTime? hasta = null, int? proveedorId = null, EstadoCompra? estado = null, AppDbContext db = null!, ITenantContext tenant = null!, CancellationToken ct = default)
    {
        if (!PageValid(page, pageSize) || tenant.SucursalId < 1 || !DateValid(desde, hasta) || (proveedorId.HasValue && proveedorId < 1)) return ApiProblemDetails.Validation("Filtros inválidos.");
        var q = Purchases(db, tenant).Include(x => x.Detalles).AsQueryable(); if (desde.HasValue) q = q.Where(x => x.Fecha >= desde); if (hasta.HasValue) q = q.Where(x => x.Fecha < hasta.Value.Date.AddDays(1)); if (proveedorId.HasValue) q = q.Where(x => x.ProveedorId == proveedorId); if (estado.HasValue) q = q.Where(x => x.Estado == estado);
        var total = await q.CountAsync(ct); var rows = await q.OrderByDescending(x => x.Fecha).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct); return Results.Ok(new PageResult<Compra>(rows, page, pageSize, total, (int)Math.Ceiling(total / (double)pageSize)));
    }
    private static async Task<IResult> GetPurchase(int id, AppDbContext db, ITenantContext tenant, CancellationToken ct) { if (id < 1) return ApiProblemDetails.Validation("ID inválido."); var item = await Purchases(db, tenant).Include(x => x.Detalles).FirstOrDefaultAsync(x => x.Id == id, ct); return item is null ? Results.NotFound() : Results.Ok(item); }
    private static async Task<IResult> CreatePurchase(PurchaseRequest req, AppDbContext db, ITenantContext tenant, CancellationToken ct)
    {
        var error = ValidatePurchase(req); if (error != null || tenant.SucursalId < 1) return ApiProblemDetails.Validation(error ?? "Sucursal inválida.");
        if (!await Providers(db, tenant).AnyAsync(x => x.Id == req.ProveedorId && x.Activo, ct)) return Results.BadRequest("Proveedor inválido.");
        var ids = req.Detalles.Select(x => x.ProductoId).Distinct().ToList();
        var productList = await db.Productos.Where(x => x.SucursalId == tenant.SucursalId && x.Activo && Enumerable.Contains(ids, x.Id)).ToListAsync(ct);
        var products = productList.ToDictionary(x => x.Id);
        if (products.Count != ids.Count) return Results.BadRequest("Producto inválido.");
        var compra = new Compra { SucursalId = tenant.SucursalId, ProveedorId = req.ProveedorId, Fecha = DateTime.UtcNow, Total = req.Detalles.Sum(x => Math.Round(x.Cantidad * x.PrecioUnitario, 2, MidpointRounding.AwayFromZero)), Estado = EstadoCompra.Pendiente };
        foreach (var d in req.Detalles) { if (!products.TryGetValue(d.ProductoId, out var product)) return Results.BadRequest("Producto inválido."); if (d.VarianteId.HasValue && !await db.Variantes.AnyAsync(v => v.Id == d.VarianteId && v.ProductoId == product.Id && v.Activa, ct)) return Results.BadRequest("Variante inválida."); compra.Detalles.Add(new CompraDetalle { SucursalId = tenant.SucursalId, ProductoId = d.ProductoId, VarianteId = d.VarianteId, Cantidad = d.Cantidad, CantidadSolicitada = d.Cantidad, CantidadRecibida = 0, PrecioUnitario = d.PrecioUnitario, Subtotal = Math.Round(d.Cantidad * d.PrecioUnitario, 2, MidpointRounding.AwayFromZero) }); }
        db.Compras.Add(compra); await db.SaveChangesAsync(ct); return Results.Created($"/api/v1/compras/{compra.Id}", compra);
    }
    private static async Task<IResult> UpdatePurchase(int id, PurchaseUpdate req, AppDbContext db, ITenantContext tenant, CancellationToken ct)
    {
        if (id < 1 || req.ProveedorId < 1) return ApiProblemDetails.Validation("Datos inválidos."); var entity = await Purchases(db, tenant).FirstOrDefaultAsync(x => x.Id == id, ct); if (entity is null) return Results.NotFound(); if (entity.Estado != EstadoCompra.Pendiente) return Results.Conflict("Solo se actualizan órdenes pendientes."); if (!await Providers(db, tenant).AnyAsync(x => x.Id == req.ProveedorId && x.Activo, ct)) return Results.BadRequest("Proveedor inválido."); entity.ProveedorId = req.ProveedorId; await db.SaveChangesAsync(ct); return Results.Ok(entity);
    }
    private static async Task<IResult> Receive(int id, ReceptionRequest req, AppDbContext db, ITenantContext tenant, System.Security.Claims.ClaimsPrincipal user, StockService stockService, CancellationToken ct)
    {
        if (id < 1 || req.Detalles is null || req.Detalles.Count is < 1 or > 200 || req.ActualizarCosto && req.Detalles.Any(x => x.PrecioUnitario < 0)) return ApiProblemDetails.Validation("Recepción inválida.");
        if (req.Detalles.Any(x => x.ProductoId < 1 || x.Cantidad <= 0 || decimal.Round(x.Cantidad, 3) != x.Cantidad || x.PrecioUnitario < 0)) return ApiProblemDetails.Validation("Detalle de recepción inválido.");
        var uid = int.TryParse(user.FindFirst("sub")?.Value, out var parsed) ? parsed : 0; if (uid < 1) return ApiProblemDetails.Validation("Usuario inválido.");
        await using var tx = await db.Database.BeginTransactionAsync(ct); 
        var compra = await Purchases(db, tenant).Include(x => x.Detalles).FirstOrDefaultAsync(x => x.Id == id, ct); 
        if (compra is null) return Results.NotFound(); 
        if (compra.Estado is EstadoCompra.Cancelada or EstadoCompra.Facturada) return Results.Conflict("Compra no recepcionable.");
        
        var sucursal = tenant.SucursalId;
        
        foreach (var rec in req.Detalles.GroupBy(x => (x.ProductoId, x.VarianteId)).Select(g => g.Last() with { Cantidad = g.Sum(x => x.Cantidad) }))
        {
            var detail = compra.Detalles.FirstOrDefault(x => x.ProductoId == rec.ProductoId && x.VarianteId == rec.VarianteId); 
            if (detail is null || detail.CantidadSolicitada - detail.CantidadRecibida < rec.Cantidad) 
                return ApiProblemDetails.Validation("La cantidad excede la orden.");
            
            var prod = await db.Productos.FirstOrDefaultAsync(x => x.Id == rec.ProductoId && x.SucursalId == sucursal, ct); 
            if (prod is null) return Results.BadRequest("Producto inválido.");
            
            if (rec.VarianteId.HasValue) 
            { 
                var variant = await db.Variantes.FirstOrDefaultAsync(x => x.Id == rec.VarianteId && x.ProductoId == prod.Id, ct); 
                if (variant is null) return Results.BadRequest("Variante inválida."); 
            }
            
            if (req.ActualizarCosto) prod.PrecioCosto = rec.PrecioUnitario;
            
            // Usar StockService para ingresar stock
            try
            {
                await stockService.AplicarAsync(
                    sucursalId: sucursal,
                    productoId: prod.Id,
                    varianteId: rec.VarianteId,
                    cantidad: rec.Cantidad, // Positivo = ingreso
                    tipo: TipoMovimientoStock.Ingreso,
                    usuarioId: uid,
                    motivo: null, // Ingreso no requiere motivo
                    referencia: $"Compra:{id}",
                    ct: ct);
            }
            catch (InvalidOperationException ex)
            {
                return Results.Conflict($"Error ingresando stock: {ex.Message}");
            }
            
            detail.CantidadRecibida += rec.Cantidad; 
            detail.Cantidad = detail.CantidadSolicitada - detail.CantidadRecibida;
        }
        
        compra.Estado = compra.Detalles.All(x => x.CantidadRecibida >= x.CantidadSolicitada) ? EstadoCompra.Recibida : EstadoCompra.Pendiente; 
        compra.Actualizado = DateTime.UtcNow; 
        await db.SaveChangesAsync(ct); 
        await tx.CommitAsync(ct); 
        return Results.Ok(compra);
    }
    private static async Task<IResult> ReverseReception(int id, ReceptionRequest req, AppDbContext db, ITenantContext tenant, System.Security.Claims.ClaimsPrincipal user, StockService stockService, CancellationToken ct)
    {
        if (id < 1 || string.IsNullOrWhiteSpace(req.Motivo) || req.Motivo.Length > 200) return ApiProblemDetails.Validation("Motivo inválido."); 
        var uid = int.TryParse(user.FindFirst("sub")?.Value, out var parsed) ? parsed : 0; 
        if (uid < 1) return ApiProblemDetails.Validation("Usuario inválido.");
        
        await using var tx = await db.Database.BeginTransactionAsync(ct); 
        var sucursal = tenant.SucursalId;
        
        // Buscar los movimientos de ingreso de esta compra para saber qué revertir
        var movements = await db.MovimientosStock
            .Where(x => x.SucursalId == sucursal && x.Tipo == TipoMovimientoStock.Ingreso && x.Referencia == $"Compra:{id}")
            .ToListAsync(ct); 
        
        if (movements.Count == 0) return Results.NotFound();
        
        foreach (var m in movements)
        {
            try
            {
                await stockService.AplicarAsync(
                    sucursalId: sucursal,
                    productoId: m.ProductoId,
                    varianteId: m.VarianteId,
                    cantidad: -m.Cantidad, // Negativo = salida (reversión del ingreso)
                    tipo: TipoMovimientoStock.Ajuste, // Usamos Ajuste para reversión
                    usuarioId: uid,
                    motivo: $"Reversión recepción compra #{id}: {req.Motivo.Trim()}",
                    referencia: $"Compra:{id}",
                    ct: ct);
            }
            catch (InvalidOperationException ex)
            {
                return Results.Conflict($"Stock insuficiente para revertir recepción: {ex.Message}");
            }
        }
        
        await db.SaveChangesAsync(ct); 
        await tx.CommitAsync(ct); 
        return Results.Ok(new { compraId = id, anulada = true });
    }

    private static bool PageValid(int p, int s) => p is >= 1 and <= 1_000_000 && s is >= 1 and <= 100;
    private static bool DateValid(DateTime? d, DateTime? h) => (!d.HasValue || d.Value.Year is >= 2000 and <= 2200) && (!h.HasValue || h.Value.Year is >= 2000 and <= 2200) && (!d.HasValue || !h.HasValue || d <= h);
    private static string? ValidateProvider(ProveedorRequest r) => string.IsNullOrWhiteSpace(r.Nombre) || r.Nombre.Trim().Length > 150 || r.Email?.Length > 254 || r.Telefono?.Length > 30 || r.Direccion?.Length > 300 || (r.Cuit != null && !ValidCuit(r.Cuit)) ? "Proveedor inválido o CUIT inválido." : null;
    private static string? NormalizeCuit(string? v) { if (string.IsNullOrWhiteSpace(v)) return null; var digits = new string(v.Where(char.IsDigit).ToArray()); return digits; }
    public static bool ValidCuit(string value) { var d = new string(value.Where(char.IsDigit).ToArray()); if (d.Length != 11) return false; int[] w = [5,4,3,2,7,6,5,4,3,2]; var sum = 0; for (var i=0;i<10;i++) sum += (d[i]-'0')*w[i]; var check = 11 - sum % 11; if (check == 11) check = 0; if (check == 10) check = 9; return d[10]-'0' == check; }
    private static string? ValidatePurchase(PurchaseRequest r) => r.ProveedorId < 1 || r.Detalles is null || r.Detalles.Count is < 1 or > 200 || r.Detalles.Any(x => x.ProductoId < 1 || x.Cantidad <= 0 || decimal.Round(x.Cantidad,3) != x.Cantidad || x.PrecioUnitario < 0 || x.PrecioUnitario > 100_000_000m || x.VarianteId is < 1) ? "Orden de compra inválida." : null;
    private static ProveedorView ToView(Proveedor x) => new(x.Id,x.SucursalId,x.Nombre,x.Cuit,x.Email,x.Telefono,x.Direccion,x.Activo);
    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    private static bool ValidateCuitExact(string? v) => v is null || ValidCuit(v);
}

public sealed record ProveedorRequest(string Nombre, string? Cuit, string? Email, string? Telefono, string? Direccion);
public sealed record ProveedorView(int Id, int SucursalId, string Nombre, string? Cuit, string? Email, string? Telefono, string? Direccion, bool Activo);
public sealed record PurchaseItem(int ProductoId, decimal Cantidad, decimal PrecioUnitario, int? VarianteId = null);
public sealed record PurchaseRequest(int ProveedorId, List<PurchaseItem> Detalles);
public sealed record PurchaseUpdate(int ProveedorId, string? Observaciones = null);
public sealed record ReceptionItem(int ProductoId, decimal Cantidad, decimal PrecioUnitario = 0, int? VarianteId = null);
public sealed record ReceptionRequest(List<ReceptionItem>? Detalles = null, bool ActualizarCosto = false, string? Motivo = null);
public sealed record PageResult<T>(IReadOnlyList<T> Data, int Page, int PageSize, int TotalItems, int TotalPages);
public sealed record LedgerRow(int CompraId, DateTime Fecha, string Tipo, decimal Monto, string Descripcion);
