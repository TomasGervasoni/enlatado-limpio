using Ecommerce.Api.Common;
using Ecommerce.Api.Services.Notificaciones;
using Ecommerce.Api.Services.Stock;
using Ecommerce.Data;
using Ecommerce.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Ecommerce.Api.Features.Ventas;

public sealed record VentaItemRequest(int ProductoId, decimal Cantidad, decimal PrecioUnitario, decimal Descuento = 0, int? VarianteId = null);
public sealed record VentaPagoRequest(string Medio, decimal Monto, string? ReferenciaExterna = null, Dictionary<string, string>? Metadatos = null);
public sealed record CrearVentaRequest(IReadOnlyList<VentaItemRequest> Detalles, IReadOnlyList<VentaPagoRequest> Pagos, int? ClienteId = null, string? Observaciones = null, decimal Descuento = 0);
public sealed record AnularVentaRequest(string Motivo);
public sealed record VentaPagina<T>(IReadOnlyList<T> Data, int Page, int PageSize, int TotalItems, int TotalPages);

public sealed class VentasModule : IEndpointModule
{
    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/ventas").WithTags("Ventas");
        g.MapGet("", List).RequireAuthorization("ventas.crear");
        g.MapPost("", Create).RequireAuthorization("ventas.crear");
        g.MapGet("/{id:int}", Get).RequireAuthorization("ventas.crear");
        g.MapPost("/{id:int}/anular", Cancel).RequireAuthorization("ventas.anular");
    }

    private static IQueryable<Venta> Base(AppDbContext db, ITenantContext tenant) => db.Ventas.Where(v => v.SucursalId == tenant.SucursalId);
    private static async Task<IResult> List(AppDbContext db, ITenantContext tenant, int page = 1, int pageSize = 20, DateTime? desde = null, DateTime? hasta = null, int? clienteId = null, EstadoVenta? estado = null, int? usuarioId = null, int? cajaId = null, CancellationToken ct = default)
    {
        if (!PageValid(page, pageSize) || tenant.SucursalId < 1 || desde > hasta) return ApiProblemDetails.Validation("Filtros inválidos.");
        var q = Base(db, tenant);
        if (desde.HasValue) q = q.Where(x => x.Fecha >= desde.Value);
        if (hasta.HasValue) q = q.Where(x => x.Fecha <= hasta.Value);
        if (clienteId.HasValue) q = q.Where(x => x.ClienteId == clienteId);
        if (estado.HasValue) q = q.Where(x => x.Estado == estado);
        if (usuarioId.HasValue) q = q.Where(x => x.UsuarioId == usuarioId);
        if (cajaId.HasValue) q = q.Where(x => x.CajaId == cajaId);
        var count = await q.CountAsync(ct); var rows = await q.OrderByDescending(x => x.Fecha).Skip((page - 1) * pageSize).Take(pageSize).Select(v => new { v.Id, v.Fecha, v.Total, v.Estado, ClienteNombre = v.Cliente == null ? null : v.Cliente.Nombre, UsuarioNombre = v.Usuario != null ? v.Usuario.NombreCompleto : "Online", CantidadItems = v.Detalles.Count, TieneFactura = v.FacturaArca != null }).ToListAsync(ct);
        return Results.Ok(new VentaPagina<object>(rows.Cast<object>().ToArray(), page, pageSize, count, (int)Math.Ceiling(count / (double)pageSize)));
    }
    private static async Task<IResult> Get(int id, AppDbContext db, ITenantContext tenant, CancellationToken ct) { if (id < 1) return ApiProblemDetails.Validation("ID inválido."); var v = await Base(db, tenant).Include(x => x.Detalles).Include(x => x.Pagos).Include(x => x.FacturaArca).FirstOrDefaultAsync(x => x.Id == id, ct); return v is null ? Results.NotFound() : Results.Ok(v); }

    private static async Task<IResult> Create(
        CrearVentaRequest req, 
        AppDbContext db, 
        ITenantContext tenant, 
        System.Security.Claims.ClaimsPrincipal user, 
        StockService stockService,
        NotificationService notificationService,
        CancellationToken ct)
    {
        var error = Validate(req); 
        var sucursal = tenant.SucursalId; 
        var userId = int.TryParse(user.FindFirst("sub")?.Value, out var uid) ? uid : 0;
        if (error is not null || sucursal < 1 || userId < 1 || req.Detalles is null || req.Pagos is null) 
            return ApiProblemDetails.Validation(error ?? "Contexto de venta inválido.");
        
        var caja = await db.Cajas.FirstOrDefaultAsync(c => c.SucursalId == sucursal && c.Activa, ct); 
        if (caja is null) return Results.Conflict("No hay caja activa para la sucursal.");
        
        // Verificar si hay pagos en efectivo
        var tieneEfectivo = req.Pagos.Any(p => string.Equals(p.Medio, "Efectivo", StringComparison.OrdinalIgnoreCase));
        
        // Si hay efectivo, verificar que exista un arqueo abierto en esa caja
        if (tieneEfectivo)
        {
            var arqueoAbierto = await db.ArqueosCaja
                .FirstOrDefaultAsync(a => a.SucursalId == sucursal && a.CajaId == caja.Id && a.Estado == EstadoArqueo.Abierto, ct);
            if (arqueoAbierto is null)
                return Results.Conflict("No hay arqueo abierto en la caja activa. No se pueden registrar ventas en efectivo sin arqueo abierto.");
        }
        
        if (req.ClienteId.HasValue && !await db.Clientes.AnyAsync(c => c.Id == req.ClienteId && c.SucursalId == sucursal && c.Activo, ct)) 
            return Results.BadRequest("Cliente inválido.");
        var subtotalBruto = req.Detalles.Sum(d => Math.Round(d.Cantidad * d.PrecioUnitario, 2, MidpointRounding.AwayFromZero));
        var totalDescuentos = req.Detalles.Sum(d => d.Descuento) + req.Descuento; 
        var total = Math.Round(subtotalBruto - totalDescuentos, 2, MidpointRounding.AwayFromZero);
        if (total < 0 || Math.Abs(req.Pagos.Sum(p => p.Monto) - total) > 0.01m) 
            return ApiProblemDetails.Validation("Los pagos deben cubrir exactamente el total de la venta.");
        
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted, ct);
        var venta = new Venta 
        { 
            SucursalId = sucursal, 
            UsuarioId = userId, 
            CajaId = caja.Id, 
            ClienteId = req.ClienteId, 
            Fecha = DateTime.UtcNow, 
            Subtotal = subtotalBruto, 
            Descuento = totalDescuentos, 
            Total = total, 
            Estado = EstadoVenta.Confirmada, 
            Observaciones = req.Observaciones?.Trim() 
        };
        
        foreach (var item in req.Detalles.GroupBy(i => (i.ProductoId, i.VarianteId)).Select(g => new VentaItemRequest(g.Key.ProductoId, g.Sum(i => i.Cantidad), g.First().PrecioUnitario, g.Sum(i => i.Descuento), g.Key.VarianteId)))
        {
            var product = await db.Productos.FirstOrDefaultAsync(p => p.Id == item.ProductoId && p.SucursalId == sucursal && p.Activo, ct); 
            if (product is null) return Results.BadRequest("Producto inválido o inactivo.");
            
            Variante? variant = null;
            if (item.VarianteId.HasValue) 
            { 
                variant = await db.Variantes.FirstOrDefaultAsync(v => v.Id == item.VarianteId && v.ProductoId == product.Id && v.Activa, ct); 
                if (variant is null) return Results.BadRequest("Variante inválida."); 
            }
            else if (product.TieneVariantes) 
                return ApiProblemDetails.Validation("El producto requiere una variante.");
            
            // Verificar permiteSinStock
            var allowNegative = product.Atributos.TryGetValue("permiteSinStock", out var allow) && bool.TryParse(allow, out var enabled) && enabled;
            if (!allowNegative)
            {
                // Usar StockService para descontar stock (lanza excepción si no hay stock)
                try
                {
                    await stockService.AplicarAsync(
                        sucursalId: sucursal,
                        productoId: product.Id,
                        varianteId: variant?.Id,
                        cantidad: -item.Cantidad, // Negativo = salida
                        tipo: TipoMovimientoStock.Venta,
                        usuarioId: userId,
                        motivo: null, // Venta no requiere motivo
                        referencia: $"Venta:{venta.Id}",
                        ct: ct);
                }
                catch (InvalidOperationException ex) when (!ex.Message.StartsWith("DEBUG"))
                {
                    return Results.Conflict($"Stock insuficiente para {product.Nombre}: {ex.Message}");
                }
            }
            
            venta.Detalles.Add(new VentaDetalle 
            { 
                SucursalId = sucursal, 
                ProductoId = product.Id, 
                VarianteId = variant?.Id, 
                Cantidad = item.Cantidad, 
                PrecioUnitario = item.PrecioUnitario, 
                CostoUnitario = product.PrecioCosto, 
                AlicuotaIva = product.AlicuotaIva, 
                Descuento = item.Descuento, 
                Subtotal = Math.Round(item.Cantidad * item.PrecioUnitario - item.Descuento, 2, MidpointRounding.AwayFromZero) 
            });
        }
        
        foreach (var payment in req.Pagos) 
            venta.Pagos.Add(new Pago 
            { 
                SucursalId = sucursal, 
                Medio = Enum.Parse<MedioPago>(payment.Medio, true), 
                Monto = payment.Monto, 
                ReferenciaExterna = payment.ReferenciaExterna?.Trim(), 
                Metadatos = payment.Metadatos ?? new(), 
                Estado = EstadoPago.Aprobado 
            });
        
        db.Ventas.Add(venta); 
        await db.SaveChangesAsync(ct);
        
        // Registrar MovimientoCaja si hay pagos en efectivo (misma transacción)
        if (tieneEfectivo)
        {
            var totalEfectivo = req.Pagos
                .Where(p => string.Equals(p.Medio, "Efectivo", StringComparison.OrdinalIgnoreCase))
                .Sum(p => p.Monto);
            
            db.MovimientosCaja.Add(new MovimientoCaja
            {
                SucursalId = sucursal,
                CajaId = caja.Id,
                UsuarioId = userId,
                Tipo = "Entrada",
                Descripcion = $"Venta #{venta.Id}",
                MedioPago = MedioPago.Efectivo,
                Monto = totalEfectivo,
                Fecha = DateTime.UtcNow
            });
            await db.SaveChangesAsync(ct);
        }
        
        await tx.CommitAsync(ct);
        
        // Notificar venta confirmada (fuera de la transacción, async fire-and-forget)
        var cantidadItems = venta.Detalles.Sum(d => (int)d.Cantidad);
        _ = notificationService.EnqueueVentaConfirmadaAsync(sucursal, venta.Id, total, cantidadItems, ct);
        
        return Results.Created($"/api/v1/ventas/{venta.Id}", venta);
    }

    private static async Task<IResult> Cancel(int id, AnularVentaRequest req, AppDbContext db, ITenantContext tenant, System.Security.Claims.ClaimsPrincipal user, StockService stockService, CancellationToken ct)
    {
        if (id < 1 || string.IsNullOrWhiteSpace(req.Motivo) || req.Motivo.Length > 200 || tenant.SucursalId < 1) return ApiProblemDetails.Validation("Motivo o venta inválidos.");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var sale = await Base(db, tenant).Include(v => v.Detalles).Include(v => v.Pagos).FirstOrDefaultAsync(v => v.Id == id, ct); 
        if (sale is null) return Results.NotFound();
        if (sale.Estado != EstadoVenta.Confirmada || await db.FacturasArca.AnyAsync(f => f.VentaId == id && f.SucursalId == tenant.SucursalId, ct)) 
            return Results.Conflict("La venta no se puede anular en su estado actual.");
        
        var userId = int.TryParse(user.FindFirst("sub")?.Value, out var uid) ? uid : 0;
        var sucursal = tenant.SucursalId;
        
        foreach (var d in sale.Detalles)
        {
            try
            {
                await stockService.AplicarAsync(
                    sucursalId: sucursal,
                    productoId: d.ProductoId,
                    varianteId: d.VarianteId,
                    cantidad: d.Cantidad, // Positivo = devolución/ingreso
                    tipo: TipoMovimientoStock.Devolucion,
                    usuarioId: userId,
                    motivo: $"Anulación venta #{id}: {req.Motivo.Trim()}",
                    referencia: $"Venta:{id}",
                    ct: ct);
            }
            catch (InvalidOperationException ex)
            {
                return Results.Conflict($"Error restaurando stock: {ex.Message}");
            }
        }
        
        foreach (var payment in sale.Pagos) payment.Estado = EstadoPago.Devuelto;
        sale.Estado = EstadoVenta.Cancelada; 
        sale.Observaciones = string.IsNullOrWhiteSpace(sale.Observaciones) ? $"Anulada: {req.Motivo.Trim()}" : $"{sale.Observaciones} | Anulada: {req.Motivo.Trim()}";
        
        await db.SaveChangesAsync(ct); 
        await tx.CommitAsync(ct); 
        return Results.Ok(sale);
    }

    private static string? Validate(CrearVentaRequest r)
    {
        if (r.Detalles is null || r.Detalles.Count is < 1 or > 200 || r.Pagos is null || r.Pagos.Count is < 1 or > 20 || r.Descuento < 0 || (r.Observaciones?.Length > 500)) return "La venta debe incluir ítems y pagos válidos.";
        foreach (var d in r.Detalles) if (d.ProductoId < 1 || d.Cantidad <= 0 || decimal.Round(d.Cantidad, 3) != d.Cantidad || d.PrecioUnitario < 0 || d.Descuento < 0 || d.Descuento > d.Cantidad * d.PrecioUnitario || (d.VarianteId.HasValue && d.VarianteId < 1)) return "Hay un ítem inválido.";
        foreach (var p in r.Pagos) if (!Enum.TryParse<MedioPago>(p.Medio, true, out _) || p.Monto <= 0 || p.Monto > 100_000_000m || p.ReferenciaExterna?.Length > 200 || p.Metadatos?.Any(kv => kv.Key.Length > 100 || kv.Value.Length > 500) == true) return "Hay un pago inválido.";
        return null;
    }
    private static bool PageValid(int page, int size) => page is >= 1 and <= 1_000_000 && size is >= 1 and <= 100;
}