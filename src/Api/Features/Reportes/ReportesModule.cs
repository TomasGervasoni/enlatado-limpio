using Ecommerce.Api.Common;
using Ecommerce.Data;
using Ecommerce.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Ecommerce.Api.Features.Reportes;

public sealed class ReportesModule : IEndpointModule
{
    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/reportes").RequireAuthorization("reportes.ver");
        g.MapGet("/ventas-diarias", DailySales);
        g.MapGet("/ventas-medios-pago", SalesByPayment);
        g.MapGet("/ventas-vendedores", SalesBySeller);
        g.MapGet("/top-productos", TopProducts);
        g.MapGet("/stock-valorizado", ValuedStock);
        g.MapGet("/stock-bajo", LowStock);
        g.MapGet("/margen-bruto", GrossMargin);
    }
    private static bool Valid(ITenantContext t, DateTime d, DateTime h) => t.SucursalId > 0 && d.Year is >= 2000 and <= 2200 && h.Year is >= 2000 and <= 2200 && d.Date <= h.Date && (h.Date - d.Date).TotalDays <= 3660;
    private static IQueryable<Venta> Sales(AppDbContext db, ITenantContext t, DateTime d, DateTime h) => db.Ventas.Where(x => x.SucursalId == t.SucursalId && x.Fecha >= d.Date && x.Fecha < h.Date.AddDays(1) && x.Estado == EstadoVenta.Confirmada);
    private static IResult Invalid() => ApiProblemDetails.Validation("Sucursal o rango de fechas inválido.");

    private static async Task<IResult> DailySales(DateTime desde, DateTime hasta, AppDbContext db, ITenantContext tenant, CancellationToken ct)
    {
        if (!Valid(tenant, desde, hasta)) return Invalid();
        var rows = await Sales(db, tenant, desde, hasta).GroupBy(x => x.Fecha.Date).Select(g => new { Fecha = g.Key, TotalVentas = g.Sum(x => x.Total), CantidadVentas = g.Count(), TicketPromedio = g.Average(x => x.Total) }).OrderBy(x => x.Fecha).ToListAsync(ct); return Results.Ok(rows);
    }
    private static async Task<IResult> SalesByPayment(DateTime desde, DateTime hasta, AppDbContext db, ITenantContext tenant, CancellationToken ct)
    {
        if (!Valid(tenant, desde, hasta)) return Invalid(); var sales = Sales(db, tenant, desde, hasta).Select(x => x.Id); var rows = await db.Pagos.Where(x => x.SucursalId == tenant.SucursalId && x.VentaId.HasValue && sales.Contains(x.VentaId.Value) && x.Estado == EstadoPago.Aprobado).GroupBy(x => x.Medio).Select(g => new { MedioPago = g.Key.ToString(), Total = g.Sum(x => x.Monto), CantidadPagos = g.Count() }).OrderBy(x => x.MedioPago).ToListAsync(ct); return Results.Ok(rows);
    }
    private static async Task<IResult> SalesBySeller(DateTime desde, DateTime hasta, AppDbContext db, ITenantContext tenant, CancellationToken ct)
    {
        if (!Valid(tenant, desde, hasta)) return Invalid(); var rows = await Sales(db, tenant, desde, hasta).GroupBy(x => new { x.UsuarioId, x.Usuario.NombreCompleto }).Select(g => new { UsuarioId = g.Key.UsuarioId, Vendedor = g.Key.NombreCompleto, TotalVentas = g.Sum(x => x.Total), CantidadVentas = g.Count() }).OrderByDescending(x => x.TotalVentas).ToListAsync(ct); return Results.Ok(rows);
    }
    private static async Task<IResult> TopProducts(DateTime desde, DateTime hasta, int limite = 10, AppDbContext db = null!, ITenantContext tenant = null!, CancellationToken ct = default)
    {
        if (!Valid(tenant, desde, hasta) || limite is < 1 or > 100) return Invalid(); var sales = Sales(db, tenant, desde, hasta).Select(x => x.Id); var rows = await db.VentasDetalle.Where(x => x.SucursalId == tenant.SucursalId && sales.Contains(x.VentaId)).GroupBy(x => new { x.ProductoId, x.Producto.Nombre }).Select(g => new { ProductoId = g.Key.ProductoId, ProductoNombre = g.Key.Nombre, CantidadVendida = g.Sum(x => x.Cantidad), TotalVendido = g.Sum(x => x.Subtotal) }).OrderByDescending(x => x.CantidadVendida).Take(limite).ToListAsync(ct); return Results.Ok(rows);
    }
    private static async Task<IResult> ValuedStock(AppDbContext db, ITenantContext tenant, CancellationToken ct)
    {
        if (tenant.SucursalId < 1) return Invalid(); var regular = await db.Productos.Where(x => x.SucursalId == tenant.SucursalId && x.Activo && !x.TieneVariantes).Select(x => new { x.Id, x.Codigo, x.Nombre, x.StockActual, x.PrecioCosto, Valor = x.StockActual * x.PrecioCosto }).ToListAsync(ct); var variants = await db.Variantes.Where(x => x.Producto.SucursalId == tenant.SucursalId && x.Producto.Activo && x.Activa).Select(x => new { ProductoId = x.ProductoId, Codigo = x.Sku, Nombre = x.Producto.Nombre + " - " + x.Nombre, x.StockActual, x.Producto.PrecioCosto, Valor = x.StockActual * x.Producto.PrecioCosto }).ToListAsync(ct); return Results.Ok(new { total = regular.Sum(x => x.Valor) + variants.Sum(x => x.Valor), productos = regular.Cast<object>().Concat(variants).ToArray() });
    }
    private static async Task<IResult> LowStock(AppDbContext db, ITenantContext tenant, CancellationToken ct)
    {
        if (tenant.SucursalId < 1) return Invalid(); var regular = await db.Productos.Where(x => x.SucursalId == tenant.SucursalId && x.Activo && !x.TieneVariantes && x.StockActual <= x.StockMinimo).Select(x => new { ProductoId = x.Id, x.Codigo, x.Nombre, x.StockActual, x.StockMinimo, Unidad = x.Unidad.ToString() }).ToListAsync(ct); var variants = await db.Variantes.Where(x => x.Producto.SucursalId == tenant.SucursalId && x.Producto.Activo && x.Activa && x.StockActual <= x.StockMinimo).Select(x => new { ProductoId = x.ProductoId, Codigo = x.Sku, Nombre = x.Producto.Nombre + " - " + x.Nombre, x.StockActual, x.StockMinimo, Unidad = x.Producto.Unidad.ToString() }).ToListAsync(ct); return Results.Ok(regular.Cast<object>().Concat(variants));
    }
    private static async Task<IResult> GrossMargin(DateTime desde, DateTime hasta, AppDbContext db, ITenantContext tenant, CancellationToken ct)
    {
        if (!Valid(tenant, desde, hasta)) return Invalid(); var sales = Sales(db, tenant, desde, hasta).Select(x => x.Id); var rows = await db.VentasDetalle.Where(x => x.SucursalId == tenant.SucursalId && sales.Contains(x.VentaId)).Select(x => new { x.Subtotal, Costo = x.Cantidad * x.CostoUnitario }).ToListAsync(ct); var revenue = rows.Sum(x => x.Subtotal); var cost = rows.Sum(x => x.Costo); return Results.Ok(new { ventas = revenue, costo = cost, margenBruto = revenue - cost, porcentajeMargen = revenue == 0 ? 0 : Math.Round((revenue - cost) / revenue * 100m, 2) });
    }
}
