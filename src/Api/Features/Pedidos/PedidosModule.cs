using System.Text.Json;
using Ecommerce.Api.Common;
using Ecommerce.Api.Services.Stock;
using Ecommerce.Data;
using Ecommerce.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Ecommerce.Api.Features.Pedidos;

public sealed record PedidoItemRequest(int ProductoId, decimal Cantidad, decimal PrecioUnitario, int? VarianteId = null);
public sealed record IniciarCheckoutRequest(IReadOnlyList<PedidoItemRequest> Items, int? ClienteId = null, string? ReferenciaPago = null);
public sealed record IniciarCheckoutResponse(int PedidoId, List<ReservaInfo> Reservas, DateTime VenceUtc, decimal Total);
public sealed record ReservaInfo(int ReservaId, int ProductoId, int? VarianteId, decimal Cantidad, string ProductoNombre, string? VarianteNombre);
public sealed record PedidoEstadoResponse(int PedidoId, EstadoPedido Estado, decimal Total, DateTime Creado, DateTime? Actualizado, List<ReservaInfo> Reservas, int? PagoId, string? Observaciones);

public sealed class PedidosModule : IEndpointModule
{
    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/pedidos").WithTags("Pedidos");
        
        // POST /api/v1/pedidos/checkout - Iniciar checkout (crea reservas de stock)
        g.MapPost("/checkout", IniciarCheckout)
            .AllowAnonymous() // Checkout público para e-commerce
            .WithName("Pedidos_IniciarCheckout");
        
        // GET /api/v1/pedidos/{id} - Consultar estado del pedido
        g.MapGet("/{id:int}", ObtenerPedido)
            .AllowAnonymous()
            .WithName("Pedidos_ObtenerPedido");
        
        // POST /api/v1/pedidos/{id}/cancelar - Cancelar pedido (libera reservas)
        g.MapPost("/{id:int}/cancelar", CancelarPedido)
            .AllowAnonymous()
            .WithName("Pedidos_CancelarPedido");
    }

    /// <summary>
    /// Inicia el checkout de un pedido online.
    /// Crea Pedido (Pendiente) + ReservaStock (Activa) por cada variante.
    /// Las reservas vencen en Stock:MinutosReserva (default 15 min).
    /// </summary>
    private static async Task<IResult> IniciarCheckout(
        IniciarCheckoutRequest req,
        AppDbContext db,
        ITenantContext tenant,
        StockService stockService,
        ILogger<PedidosModule> logger,
        CancellationToken ct)
    {
        var sucursalId = tenant.SucursalId;
        
        // En desarrollo sin autenticación, permitir sucursal por header o default 1
        if (sucursalId < 1)
        {
            // En producción esto no debería pasar (ITenantContext viene del JWT)
            // Para desarrollo/testing, usamos sucursal 1
            sucursalId = 1;
        }

        if (req.Items is null || req.Items.Count == 0)
            return ApiProblemDetails.Validation("El pedido debe tener al menos un ítem.");

        if (req.Items.Count > 50)
            return ApiProblemDetails.Validation("Máximo 50 ítems por pedido.");

        // Usuario de sistema para auditoría (checkout anónimo)
        const int usuarioSistemaId = 0;

        var errores = new List<string>();
        var itemsValidados = new List<(PedidoItemRequest Item, Producto Producto, Variante? Variante)>();

        // Validar todos los items primero
        foreach (var item in req.Items)
        {
            if (item.ProductoId < 1)
            {
                errores.Add($"ProductoId inválido en ítem.");
                continue;
            }
            if (item.Cantidad <= 0 || decimal.Round(item.Cantidad, 3) != item.Cantidad)
            {
                errores.Add($"Cantidad inválida para producto {item.ProductoId}.");
                continue;
            }
            if (item.PrecioUnitario < 0)
            {
                errores.Add($"Precio inválido para producto {item.ProductoId}.");
                continue;
            }

            var producto = await db.Productos
                .FirstOrDefaultAsync(p => p.Id == item.ProductoId && p.SucursalId == sucursalId && p.Activo, ct);

            if (producto is null)
            {
                errores.Add($"Producto {item.ProductoId} no encontrado o inactivo.");
                continue;
            }

            Variante? variante = null;
            if (item.VarianteId.HasValue)
            {
                variante = await db.Variantes
                    .FirstOrDefaultAsync(v => v.Id == item.VarianteId.Value && v.ProductoId == producto.Id && v.Activa, ct);
                
                if (variante is null)
                {
                    errores.Add($"Variante {item.VarianteId} no encontrada o inactiva para producto {producto.Nombre}.");
                    continue;
                }
            }
            else if (producto.TieneVariantes)
            {
                errores.Add($"El producto {producto.Nombre} requiere especificar una variante.");
                continue;
            }

            itemsValidados.Add((item, producto, variante));
        }

        if (errores.Count > 0)
            return ApiProblemDetails.Validation(string.Join("; ", errores));

        // Calcular total
        var total = itemsValidados.Sum(x => Math.Round(x.Item.Cantidad * x.Item.PrecioUnitario, 2, MidpointRounding.AwayFromZero));

        // Crear Pedido (Pendiente)
        var pedido = new Pedido
        {
            SucursalId = sucursalId,
            ClienteId = req.ClienteId,
            Estado = EstadoPedido.Pendiente,
            Total = total,
            ItemsJson = JsonSerializer.Serialize(itemsValidados.Select(x => new
            {
                x.Item.ProductoId,
                x.Item.VarianteId,
                x.Item.Cantidad,
                x.Item.PrecioUnitario,
                ProductoNombre = x.Producto.Nombre,
                VarianteNombre = x.Variante?.Nombre
            })),
            ReservaStockIds = new List<int>(),
            Observaciones = req.ReferenciaPago != null ? $"RefPago: {req.ReferenciaPago}" : null,
            Creado = DateTime.UtcNow
        };

        // UNA sola transacción para pedido + reservas: si falla el stock de cualquier ítem,
        // se hace rollback completo (no queda pedido huérfano ni stock a medio descontar).
        var reservasCreadas = new List<ReservaInfo>();

        await using var tx = await db.Database.BeginTransactionAsync(ct);

        try
        {
            db.Pedidos.Add(pedido);
            await db.SaveChangesAsync(ct); // Guardar para obtener Pedido.Id

            foreach (var (item, producto, variante) in itemsValidados)
            {
                var (reserva, stockResultante) = await stockService.CrearReservaAsync(
                    sucursalId: sucursalId,
                    productoId: producto.Id,
                    varianteId: variante?.Id,
                    cantidad: item.Cantidad,
                    usuarioId: usuarioSistemaId,
                    pedidoId: pedido.Id,
                    referenciaPago: req.ReferenciaPago,
                    ct: ct);

                pedido.ReservaStockIds.Add(reserva.Id);
                reservasCreadas.Add(new ReservaInfo(
                    reserva.Id, producto.Id, variante?.Id, item.Cantidad, producto.Nombre, variante?.Nombre));
            }

            // Actualizar pedido con IDs de reservas
            pedido.Actualizado = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        catch (InvalidOperationException ex)
        {
            // Stock insuficiente (el UPDATE condicional de StockService no tocó nada):
            // el otro proceso (venta local u otro checkout) se llevó la última unidad.
            await tx.RollbackAsync(ct);
            logger.LogWarning("Checkout falló por stock: {Error}", ex.Message);
            return Results.Conflict($"Stock insuficiente: {ex.Message}");
        }
        catch (Exception ex)
        {
            await tx.RollbackAsync(ct);
            logger.LogError(ex, "Error inesperado en checkout");
            return Results.Problem("Error interno procesando el checkout");
        }

        var venceUtc = reservasCreadas.Count > 0 
            ? DateTime.UtcNow.AddMinutes(15) // Valor default, el real está en cada reserva
            : DateTime.UtcNow;

        // Tomar el VenceUtc real de la primera reserva (todas tienen el mismo)
        var primeraReserva = await db.ReservasStock
            .FirstOrDefaultAsync(r => r.PedidoId == pedido.Id, ct);
        if (primeraReserva is not null)
            venceUtc = primeraReserva.VenceUtc;

        return Results.Ok(new IniciarCheckoutResponse(pedido.Id, reservasCreadas, venceUtc, total));
    }

    /// <summary>
    /// Obtiene el estado de un pedido online.
    /// </summary>
    private static async Task<IResult> ObtenerPedido(
        int id,
        AppDbContext db,
        ITenantContext tenant,
        CancellationToken ct)
    {
        var sucursalId = tenant.SucursalId;
        if (sucursalId < 1) sucursalId = 1; // Dev fallback

        var pedido = await db.Pedidos
            .Include(p => p.Cliente)
            .FirstOrDefaultAsync(p => p.Id == id && p.SucursalId == sucursalId, ct);

        if (pedido is null)
            return Results.NotFound();

        // Cargar reservas asociadas
        var reservas = await db.ReservasStock
            .Where(r => r.PedidoId == pedido.Id)
            .Include(r => r.Producto)
            .Include(r => r.Variante)
            .Select(r => new ReservaInfo(
                r.Id, r.ProductoId, r.VarianteId, r.Cantidad, r.Producto.Nombre, r.Variante != null ? r.Variante.Nombre : null))
            .ToListAsync(ct);

        return Results.Ok(new PedidoEstadoResponse(
            pedido.Id, pedido.Estado, pedido.Total, pedido.Creado, pedido.Actualizado, 
            reservas, pedido.PagoId, pedido.Observaciones));
    }

    /// <summary>
    /// Cancela un pedido online (libera sus reservas).
    /// Solo permite cancelar pedidos Pendiente.
    /// </summary>
    private static async Task<IResult> CancelarPedido(
        int id,
        AppDbContext db,
        ITenantContext tenant,
        StockService stockService,
        ILogger<PedidosModule> logger,
        CancellationToken ct)
    {
        var sucursalId = tenant.SucursalId;
        if (sucursalId < 1) sucursalId = 1;

        var pedido = await db.Pedidos
            .FirstOrDefaultAsync(p => p.Id == id && p.SucursalId == sucursalId, ct);

        if (pedido is null)
            return Results.NotFound();

        if (pedido.Estado != EstadoPedido.Pendiente)
            return Results.Conflict($"El pedido no se puede cancelar en estado {pedido.Estado}.");

        const int usuarioSistemaId = 0;

        // Liberar todas las reservas del pedido
        var reservas = await db.ReservasStock
            .Where(r => r.PedidoId == pedido.Id && r.Estado == EstadoReservaStock.Activa)
            .ToListAsync(ct);

        foreach (var reserva in reservas)
        {
            await stockService.LiberarReservaAsync(
                reserva.Id,
                "Cancelado por usuario",
                usuarioSistemaId,
                ct);
        }

        pedido.Estado = EstadoPedido.Cancelado;
        pedido.Actualizado = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);

        logger.LogInformation("Pedido cancelado: PedidoId={PedidoId}, ReservasLiberadas={Count}", id, reservas.Count);

        return Results.Ok(new { mensaje = "Pedido cancelado y reservas liberadas", pedidoId = id });
    }
}