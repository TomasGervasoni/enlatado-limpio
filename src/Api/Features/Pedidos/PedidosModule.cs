using System.Text.Json;
using Ecommerce.Api.Common;
using Ecommerce.Api.Services.Pagos;
using Ecommerce.Api.Services.Stock;
using Ecommerce.Data;
using Ecommerce.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace Ecommerce.Api.Features.Pedidos;

public sealed record PedidoItemRequest(int ProductoId, decimal Cantidad, decimal PrecioUnitario, int? VarianteId = null);
public sealed record IniciarCheckoutRequest(IReadOnlyList<PedidoItemRequest> Items, int? ClienteId = null, string? ReferenciaPago = null);
public sealed record IniciarCheckoutResponse(int PedidoId, List<ReservaInfo> Reservas, DateTime VenceUtc, decimal Total);
public sealed record ReservaInfo(int ReservaId, int ProductoId, int? VarianteId, decimal Cantidad, string ProductoNombre, string? VarianteNombre);
public sealed record PedidoEstadoResponse(int PedidoId, EstadoPedido Estado, decimal Total, DateTime Creado, DateTime? Actualizado, List<ReservaInfo> Reservas, int? PagoId, string? Observaciones);

// === Catálogo público (AllowAnonymous) ===
public sealed record CatalogoProductoResponse(int Id, string Codigo, string Nombre, string? Descripcion, string? ImagenUrl, decimal PrecioLista, bool TieneVariantes, decimal StockActual, string Unidad);
public sealed record CatalogoVarianteResponse(int Id, string Sku, string Nombre, string? Talle, string? Color, decimal PrecioExtra, decimal StockActual);
public sealed record CatalogoDetalleResponse(int Id, string Codigo, string Nombre, string? Descripcion, string? ImagenUrl, decimal PrecioLista, bool TieneVariantes, string Unidad, List<CatalogoVarianteResponse> Variantes);
public sealed record CatalogoPaginaResponse(IReadOnlyList<CatalogoProductoResponse> Data, int Page, int PageSize, int TotalItems, int TotalPages);

// === Preferencia MercadoPago para pedido ===
public sealed record PreferenciaMPResponse(string InitPoint, string SandboxInitPoint, string PreferenceId);

public sealed class PedidosModule : IEndpointModule
{
    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/pedidos").WithTags("Pedidos");
        
        // === Catálogo público (AllowAnonymous) ===
        g.MapGet("/catalogo", ListarCatalogo)
            .AllowAnonymous()
            .WithName("Pedidos_ListarCatalogo");
        
        g.MapGet("/catalogo/buscar", BuscarCatalogo)
            .AllowAnonymous()
            .WithName("Pedidos_BuscarCatalogo");
        
        g.MapGet("/catalogo/{id:int}", ObtenerCatalogoDetalle)
            .AllowAnonymous()
            .WithName("Pedidos_ObtenerCatalogoDetalle");
        
        // === Checkout y pedidos ===
        // POST /api/v1/pedidos/checkout - Iniciar checkout (crea reservas de stock)
        g.MapPost("/checkout", IniciarCheckout)
            .AllowAnonymous() // Checkout público para e-commerce
            .WithName("Pedidos_IniciarCheckout");
        
        // POST /api/v1/pedidos/{id}/preferencia-mp - Crear preferencia MercadoPago para el pedido
        g.MapPost("/{id:int}/preferencia-mp", CrearPreferenciaMP)
            .AllowAnonymous()
            .WithName("Pedidos_CrearPreferenciaMP");
        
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

            // El precio lo pone el servidor (lista + extra de variante): el que manda el navegador se ignora,
            // si no cualquiera podría comprar a $0 desde la consola del navegador.
            var precioServidor = producto.PrecioLista + (variante?.PrecioExtra ?? 0m);
            itemsValidados.Add((item with { PrecioUnitario = precioServidor }, producto, variante));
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

    // ============================================================
    // CATÁLOGO PÚBLICO (AllowAnonymous)
    // ============================================================

    /// <summary>
    /// Lista productos activos para el catálogo público.
    /// Paginado, con búsqueda simple por nombre/código.
    /// </summary>
    private static async Task<IResult> ListarCatalogo(
        AppDbContext db,
        ITenantContext tenant,
        int page = 1,
        int pageSize = 20,
        string? q = null,
        CancellationToken ct = default)
    {
        var sucursalId = tenant.SucursalId;
        if (sucursalId < 1) sucursalId = 1; // Dev fallback

        if (page < 1 || page > 1_000_000 || pageSize < 1 || pageSize > 100)
            return ApiProblemDetails.Validation("Paginación inválida.");

        var query = db.Productos
            .Where(p => p.SucursalId == sucursalId && p.Activo);

        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            query = query.Where(p => EF.Functions.ILike(p.Nombre, $"%{term}%") || EF.Functions.ILike(p.Codigo, $"%{term}%"));
        }

        var total = await query.CountAsync(ct);
        var rows = await query
            .OrderBy(p => p.Nombre)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(p => new CatalogoProductoResponse(
                p.Id, p.Codigo, p.Nombre, p.Descripcion, p.ImagenUrl, p.PrecioLista, p.TieneVariantes,
                p.TieneVariantes ? 0 : p.StockActual, // Si tiene variantes, el stock está en ellas
                p.Unidad.ToString()))
            .ToListAsync(ct);

        return Results.Ok(new CatalogoPaginaResponse(rows, page, pageSize, total, (int)Math.Ceiling(total / (double)pageSize)));
    }

    /// <summary>
    /// Búsqueda simple para autocomplete/sugerencias (máx 10 resultados).
    /// </summary>
    private static async Task<IResult> BuscarCatalogo(
        AppDbContext db,
        ITenantContext tenant,
        string q,
        int limite = 10,
        CancellationToken ct = default)
    {
        var sucursalId = tenant.SucursalId;
        if (sucursalId < 1) sucursalId = 1;

        if (string.IsNullOrWhiteSpace(q) || q.Length > 100 || limite < 1 || limite > 50)
            return ApiProblemDetails.Validation("Búsqueda inválida.");

        var term = q.Trim();
        var rows = await db.Productos
            .Where(p => p.SucursalId == sucursalId && p.Activo &&
                (EF.Functions.ILike(p.Nombre, $"%{term}%") || EF.Functions.ILike(p.Codigo, $"%{term}%")))
            .OrderBy(p => p.Nombre)
            .Take(limite)
            .Select(p => new CatalogoProductoResponse(
                p.Id, p.Codigo, p.Nombre, p.Descripcion, p.ImagenUrl, p.PrecioLista, p.TieneVariantes,
                p.TieneVariantes ? 0 : p.StockActual, p.Unidad.ToString()))
            .ToListAsync(ct);

        return Results.Ok(rows);
    }

    /// <summary>
    /// Detalle de producto para catálogo público: incluye variantes activas con stock disponible.
    /// Solo variantes con StockActual > 0 se muestran como disponibles; las demás se marcan sin stock.
    /// </summary>
    private static async Task<IResult> ObtenerCatalogoDetalle(
        int id,
        AppDbContext db,
        ITenantContext tenant,
        CancellationToken ct = default)
    {
        var sucursalId = tenant.SucursalId;
        if (sucursalId < 1) sucursalId = 1;
        if (id < 1) return ApiProblemDetails.Validation("ID inválido.");

        var producto = await db.Productos
            .Where(p => p.Id == id && p.SucursalId == sucursalId && p.Activo)
            .Select(p => new
            {
                p.Id, p.Codigo, p.Nombre, p.Descripcion, p.ImagenUrl, p.PrecioLista,
                p.TieneVariantes, p.Unidad, p.StockActual,
                Variantes = p.Variantes
                    .Where(v => v.Activa)
                    .Select(v => new CatalogoVarianteResponse(
                        v.Id, v.Sku, v.Nombre, v.Talle, v.Color, v.PrecioExtra, v.StockActual))
                    .ToList()
            })
            .FirstOrDefaultAsync(ct);

        if (producto is null)
            return Results.NotFound();

        return Results.Ok(new CatalogoDetalleResponse(
            producto.Id, producto.Codigo, producto.Nombre, producto.Descripcion, producto.ImagenUrl,
            producto.PrecioLista, producto.TieneVariantes, producto.Unidad.ToString(), producto.Variantes));
    }

    // ============================================================
    // PREFERENCIA MERCADOPAGO PARA PEDIDO
    // ============================================================

    /// <summary>
    /// Crea una preferencia de MercadoPago Checkout Pro para un pedido pendiente.
    /// Devuelve init_point para redirigir al comprador.
    /// </summary>
    private static async Task<IResult> CrearPreferenciaMP(
        int id,
        AppDbContext db,
        ITenantContext tenant,
        ProcesadorPagoFactory factory,
        IConfiguration configuration,
        ILogger<PedidosModule> logger,
        CancellationToken ct = default)
    {
        var sucursalId = tenant.SucursalId;
        if (sucursalId < 1) sucursalId = 1;

        var pedido = await db.Pedidos
            .FirstOrDefaultAsync(p => p.Id == id && p.SucursalId == sucursalId, ct);

        if (pedido is null)
            return Results.NotFound();

        if (pedido.Estado != EstadoPedido.Pendiente)
            return Results.Conflict($"El pedido no está en estado Pendiente (actual: {pedido.Estado}).");

        // Obtener procesador MercadoPago
        var procesador = factory.TryObtenerProcesador(MedioPago.MercadoPago);
        if (procesador is null)
            return Results.Problem(statusCode: 503, title: "Servicio no disponible", detail: "MercadoPago no configurado.");

        // URLs de retorno (configurables, con fallback a mismo origen)
        var webhookBaseUrl = configuration["MercadoPago:WebhookBaseUrl"]?.TrimEnd('/');
        var frontBaseUrl = configuration["Frontend:BaseUrl"]?.TrimEnd('/') ?? ""; // ej: https://mitienda.com
        var successUrl = !string.IsNullOrEmpty(frontBaseUrl) ? $"{frontBaseUrl}/tienda/aprobado" : $"/tienda/aprobado";
        var failureUrl = !string.IsNullOrEmpty(frontBaseUrl) ? $"{frontBaseUrl}/tienda/rechazado" : $"/tienda/rechazado";
        var pendingUrl = !string.IsNullOrEmpty(frontBaseUrl) ? $"{frontBaseUrl}/tienda/pendiente" : $"/tienda/pendiente";

        // Referencia que lleva el pedidoId y sucursal para el webhook
        var externalRef = $"pedido-{pedido.Id}-suc-{sucursalId}";

        var items = JsonSerializer.Deserialize<List<PedidoItemJson>>(pedido.ItemsJson) ?? new();
        var descripcion = items.Count == 1 
            ? items[0].ProductoNombre + (items[0].VarianteNombre != null ? $" - {items[0].VarianteNombre}" : "")
            : $"Pedido #{pedido.Id} ({items.Count} productos)";

        var contexto = new ContextoPago(
            VentaId: 0, // No hay venta aún, se crea en webhook al aprobar
            SucursalId: sucursalId,
            Monto: pedido.Total,
            Descripcion: descripcion,
            ExternalReference: externalRef,
            Metadatos: new Dictionary<string, string>
            {
                ["pedido"] = pedido.Id.ToString(),
                ["tipo"] = "checkout_online"
            }
        );

        var resultado = await procesador.CrearPagoAsync(contexto, ct);
        if (!resultado.Exito)
            return Results.Problem(statusCode: 502, title: "Error proveedor", detail: resultado.Error ?? "Error creando preferencia MP");

        // Registrar pago pendiente vinculado al pedido (se confirmará en webhook)
        var pago = new Pago
        {
            SucursalId = sucursalId,
            VentaId = null, // Se setea en webhook cuando se cree la venta
            Medio = MedioPago.MercadoPago,
            Monto = pedido.Total,
            ReferenciaExterna = resultado.ReferenciaExterna,
            Estado = EstadoPago.Pendiente,
            Metadatos = new Dictionary<string, string>
            {
                ["pedido"] = pedido.Id.ToString(),
                ["tipo"] = "checkout_online"
            }
        };
        db.Pagos.Add(pago);
        pedido.PagoId = pago.Id;
        await db.SaveChangesAsync(ct);

        // Construir URLs de retorno con preference_id o payment_id para que la página de vuelta sepa qué consultar
        var initPoint = resultado.InitPoint ?? "";
        var sandboxInitPoint = resultado.SandboxInitPoint ?? "";

        // Agregar back_urls si MP lo permite (Checkout Pro las acepta en la preferencia)
        // Nota: La preferencia ya se creó; las back_urls se configuran en la preferencia.
        // Si el procesador no las incluyó, el comprador vuelve a la URL por defecto de MP.
        // Aquí devolvemos el init_point y las URLs nuestras para que el frontend las use si MP redirige.

        logger.LogInformation("Preferencia MP creada para PedidoId={PedidoId}: PreferenceId={PreferenceId}", pedido.Id, resultado.ReferenciaExterna);

        return Results.Ok(new PreferenciaMPResponse(
            InitPoint: initPoint,
            SandboxInitPoint: sandboxInitPoint,
            PreferenceId: resultado.ReferenciaExterna ?? ""));
    }

    private sealed record PedidoItemJson(int ProductoId, int? VarianteId, decimal Cantidad, decimal PrecioUnitario, string ProductoNombre, string? VarianteNombre);
}