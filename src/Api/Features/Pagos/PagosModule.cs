using System.Security.Claims;
using System.Text.Json;
using Ecommerce.Api.Common;
using Ecommerce.Api.Services.Pagos;
using Ecommerce.Api.Services.Stock;
using Ecommerce.Data;
using Ecommerce.Domain.Entities;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace Ecommerce.Api.Features.Pagos;

public sealed class PagosModule : IEndpointModule
{
    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/pagos").WithTags("Pagos");

        // POST /pagos/mercadopago/preferencia - Crear preferencia MP (Checkout Pro)
        g.MapPost("/mercadopago/preferencia", CrearPreferenciaMP)
            .RequireAuthorization("pagos.crear")
            .WithName("Pagos_CrearPreferenciaMP");

        // POST /pagos/qr - Generar QR (MP, Toque, Transferencia)
        g.MapPost("/qr", GenerarQR)
            .RequireAuthorization("pagos.crear")
            .WithName("Pagos_GenerarQR");

        // POST /pagos/webhook/mercadopago - Webhook de MercadoPago (AllowAnonymous, firma obligatoria)
        // Es la URL que hay que configurar en MercadoPago:WebhookBaseUrl.
        g.MapPost("/webhook/mercadopago", Webhook)
            .AllowAnonymous()
            .WithName("Pagos_WebhookMercadoPago");

        // POST /pagos/webhook - ruta vieja, mismo manejador y misma firma obligatoria (compatibilidad)
        g.MapPost("/webhook", Webhook)
            .AllowAnonymous()
            .WithName("Pagos_Webhook");

        // GET /pagos/reconciliacion - Reporte de reconciliación
        g.MapGet("/reconciliacion", Reconciliacion)
            .RequireAuthorization("pagos.reconciliar")
            .WithName("Pagos_Reconciliacion");

        // GET /pagos/{ventaId}/estado - Estado de pagos por venta
        g.MapGet("/{ventaId:int}/estado", ObtenerEstadoVenta)
            .RequireAuthorization("pagos.leer")
            .WithName("Pagos_EstadoVenta");
    }

    // ============================================================
    // POST /pagos/mercadopago/preferencia
    // ============================================================
    public sealed record CrearPreferenciaMPRequest(
        int VentaId,
        decimal Monto,
        string Descripcion,
        string? PayerEmail = null,
        Dictionary<string, string>? BackUrls = null,
        string? NotificationUrl = null
    );

    public sealed record CrearPreferenciaMPResponse(
        string Id,
        string InitPoint,
        string SandboxInitPoint
    );

    private static async Task<IResult> CrearPreferenciaMP(
        CrearPreferenciaMPRequest req,
        AppDbContext db,
        ITenantContext tenant,
        ProcesadorPagoFactory factory,
        ClaimsPrincipal user,
        CancellationToken ct)
    {
        // Validaciones básicas
        if (req.VentaId < 1 || req.Monto <= 0 || string.IsNullOrWhiteSpace(req.Descripcion))
            return ApiProblemDetails.Validation("ventaId, monto y descripcion son obligatorios.");

        var sucursalId = tenant.SucursalId;
        if (sucursalId < 1) return ApiProblemDetails.Validation("Contexto de sucursal inválido.");

        // Verificar que la venta existe y pertenece a la sucursal
        var venta = await db.Ventas
            .AsNoTracking()
            .FirstOrDefaultAsync(v => v.Id == req.VentaId && v.SucursalId == sucursalId, ct);

        if (venta is null)
            return Results.NotFound($"Venta {req.VentaId} no encontrada en esta sucursal.");

        // Obtener procesador MercadoPago
        var procesador = factory.TryObtenerProcesador(MedioPago.MercadoPago);
        if (procesador is null)
            return Results.Problem(statusCode: 503, title: "Servicio no disponible", detail: "Procesador MercadoPago no configurado.");

        // Preparar contexto de pago
        // La referencia la arma SIEMPRE el servidor (antes el cliente la podía mandar y elegir otra venta).
        // Lleva la sucursal para que el webhook (sin login) pueda fijar el contexto de RLS.
        var externalRef = ReferenciaPago.Crear(req.VentaId, sucursalId);
        var contexto = new ContextoPago(
            VentaId: req.VentaId,
            SucursalId: sucursalId,
            Monto: req.Monto,
            Descripcion: req.Descripcion,
            ExternalReference: externalRef,
            PayerEmail: req.PayerEmail,
            Metadatos: new Dictionary<string, string> { ["tipo"] = "checkout" }
        );

        var resultado = await procesador.CrearPagoAsync(contexto, ct);
        if (!resultado.Exito)
            return Results.Problem(statusCode: 502, title: "Error proveedor", detail: resultado.Error ?? "Error creando preferencia MP");

        // Registrar pago en BD como Pendiente (se actualizará por webhook)
        var pago = new Pago
        {
            SucursalId = sucursalId,
            VentaId = req.VentaId,
            Medio = MedioPago.MercadoPago,
            Monto = req.Monto,
            ReferenciaExterna = resultado.ReferenciaExterna,
            Estado = EstadoPago.Pendiente,
            Metadatos = resultado.Metadatos ?? new()
        };
        db.Pagos.Add(pago);
        await db.SaveChangesAsync(ct);

        return Results.Ok(new CrearPreferenciaMPResponse(
            Id: resultado.ReferenciaExterna ?? "",
            InitPoint: resultado.InitPoint ?? "",
            SandboxInitPoint: resultado.SandboxInitPoint ?? ""
        ));
    }

    // ============================================================
    // POST /pagos/qr
    // ============================================================
    public sealed record GenerarQRRequest(
        int VentaId,
        decimal Monto,
        string Proveedor, // "MercadoPago" | "Toque" | "Transferencia"
        string? Descripcion = null,
        int ExpiracionMinutos = 15
    );

    public sealed record GenerarQRResponse(
        string QrData,
        string QrImageBase64,
        DateTime Expiracion
    );

    private static async Task<IResult> GenerarQR(
        GenerarQRRequest req,
        AppDbContext db,
        ITenantContext tenant,
        ProcesadorPagoFactory factory,
        CancellationToken ct)
    {
        if (req.VentaId < 1 || req.Monto <= 0)
            return ApiProblemDetails.Validation("ventaId y monto son obligatorios.");

        if (!Enum.TryParse<MedioPago>(req.Proveedor, true, out var medio) ||
            medio is not (MedioPago.MercadoPago or MedioPago.Toque or MedioPago.Transferencia))
            return ApiProblemDetails.Validation("Proveedor debe ser MercadoPago, Toque o Transferencia.");

        var sucursalId = tenant.SucursalId;
        if (sucursalId < 1) return ApiProblemDetails.Validation("Contexto de sucursal inválido.");

        var venta = await db.Ventas
            .AsNoTracking()
            .FirstOrDefaultAsync(v => v.Id == req.VentaId && v.SucursalId == sucursalId, ct);

        if (venta is null)
            return Results.NotFound($"Venta {req.VentaId} no encontrada.");

        var procesador = factory.TryObtenerProcesador(medio);
        if (procesador is null)
            return Results.Problem(statusCode: 503, title: "Servicio no disponible", detail: $"Procesador {medio} no configurado.");

        var contexto = new ContextoPago(
            VentaId: req.VentaId,
            SucursalId: sucursalId,
            Monto: req.Monto,
            Descripcion: req.Descripcion ?? $"Venta #{req.VentaId}",
            ExternalReference: ReferenciaPago.Crear(req.VentaId, sucursalId),
            Metadatos: new Dictionary<string, string> { ["tipo"] = "qr" },
            ExpiracionMinutos: req.ExpiracionMinutos
        );

        var resultado = await procesador.CrearPagoAsync(contexto, ct);
        if (!resultado.Exito)
        {
            // Para Toque devolvemos 501 (NotImplemented) si es NotSupported
            if (resultado.Error?.Contains("no implementado", StringComparison.OrdinalIgnoreCase) == true)
                return Results.Problem(statusCode: 501, title: "No implementado", detail: resultado.Error);
            return Results.Problem(statusCode: 502, title: "Error proveedor", detail: resultado.Error);
        }

        // Registrar pago pendiente
        var pago = new Pago
        {
            SucursalId = sucursalId,
            VentaId = req.VentaId,
            Medio = medio,
            Monto = req.Monto,
            ReferenciaExterna = resultado.ReferenciaExterna,
            Estado = EstadoPago.Pendiente,
            Metadatos = resultado.Metadatos ?? new()
        };
        db.Pagos.Add(pago);
        await db.SaveChangesAsync(ct);

        return Results.Ok(new GenerarQRResponse(
            QrData: resultado.QrData ?? "",
            QrImageBase64: resultado.QrImageBase64 ?? "",
            Expiracion: resultado.Expiracion ?? DateTime.UtcNow.AddMinutes(req.ExpiracionMinutos)
        ));
    }

    // ============================================================
    // POST /pagos/webhook/mercadopago (y la ruta vieja /pagos/webhook)
    // ============================================================
    // MercadoPago avisa con: POST <url>?data.id=123&type=payment, body {"action":"payment.updated","data":{"id":"123"}}
    // y headers x-signature ("ts=...,v1=...") / x-request-id.
    private static async Task<IResult> Webhook(
        HttpRequest request,
        HttpContext httpContext,
        AppDbContext db,
        ProcesadorPagoFactory factory,
        MercadoPagoWebhookValidator mpValidator,
        StockService stockService,
        ILogger<PagosModule> logger,
        CancellationToken ct)
    {
        // 0) data.id sale del query string (así lo firma MercadoPago). Si no viene, se toma del body.
        var dataId = request.Query["data.id"].FirstOrDefault();
        var tipo = request.Query["type"].FirstOrDefault() ?? request.Query["topic"].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(dataId) || string.IsNullOrWhiteSpace(tipo))
        {
            request.EnableBuffering();
            var body = await new StreamReader(request.Body).ReadToEndAsync(ct);
            request.Body.Position = 0;
            try
            {
                using var doc = JsonDocument.Parse(body);
                var root = doc.RootElement;
                if (string.IsNullOrWhiteSpace(dataId) && root.TryGetProperty("data", out var data) && data.TryGetProperty("id", out var idElem))
                    dataId = idElem.ValueKind == JsonValueKind.Number ? idElem.GetRawText() : idElem.GetString();
                if (string.IsNullOrWhiteSpace(tipo) && root.TryGetProperty("type", out var t) && t.ValueKind == JsonValueKind.String)
                    tipo = t.GetString();
            }
            catch (JsonException) { /* sin body válido: la firma va a fallar abajo */ }
        }

        // 1) Firma obligatoria (HMAC-SHA256 de "id:{data.id};request-id:{x-request-id};ts:{ts};").
        //    Firma inválida → 401 SIN tocar stock ni pagos.
        var signature = request.Headers[MercadoPagoWebhookValidator.SignatureHeader].FirstOrDefault();
        var requestId = request.Headers[MercadoPagoWebhookValidator.RequestIdHeader].FirstOrDefault();
        if (!mpValidator.ValidarFirma(dataId, signature, requestId))
        {
            logger.LogWarning("Webhook MP: firma inválida o fuera de ventana. RequestId: {RequestId}", requestId);
            return Results.Problem(statusCode: 401, title: "Firma inválida", detail: "La firma del webhook no es válida o expiró.");
        }

        // Solo nos interesan los pagos: otros avisos (merchant_order, etc.) se confirman con 200 y se ignoran.
        if (!string.IsNullOrWhiteSpace(tipo) && !string.Equals(tipo, "payment", StringComparison.OrdinalIgnoreCase))
            return Results.Ok();
        if (!long.TryParse(dataId, out var paymentId) || paymentId <= 0)
        {
            logger.LogWarning("Webhook MP: data.id no es un id de pago: {DataId}", dataId);
            return Results.Ok();
        }

        var procesador = factory.TryObtenerProcesador(MedioPago.MercadoPago);
        if (procesador is null)
            return Results.Problem(statusCode: 503, title: "Servicio no disponible", detail: "Procesador MercadoPago no configurado.");

        // 2) NUNCA confiar en el body: consultar el pago a la API de MP por id (GET /v1/payments/{id})
        var paymentIdStr = paymentId.ToString();
        var estadoProveedor = await procesador.ConsultarEstadoAsync(paymentIdStr, ct);

        if (estadoProveedor.Estado == EstadoPago.Pendiente && !estadoProveedor.MontoConfirmado.HasValue)
        {
            logger.LogInformation("Webhook MP: pago {PaymentId} sigue pendiente", paymentId);
            return Results.Ok();
        }

        logger.LogInformation("Webhook MP: pago {PaymentId} estado={Estado} monto={Monto}",
            paymentId, estadoProveedor.Estado, estadoProveedor.MontoConfirmado);

        // RLS: el webhook no tiene usuario logueado. Si la referencia es nuestra ("venta-{v}-suc-{s}-{código}"),
        // fijamos esa sucursal ANTES de abrir la conexión. Es seguro: la referencia vino de la API de MercadoPago
        // (después de validar la firma), no del aviso.
        if (ReferenciaPago.TryParse(estadoProveedor.ReferenciaExterna, out _, out var sucursalWebhook))
            httpContext.Items[HttpTenantContext.SucursalWebhookKey] = sucursalWebhook;

        await using var tx = await db.Database.BeginTransactionAsync(ct);

        try
        {
            // 3) Idempotencia + concurrencia: lock advisory de Postgres por payment id.
            //    Serializa webhooks repetidos del mismo pago (lleguen juntos o no):
            //    el segundo espera a que el primero commitee y ya encuentra el Pago.
            await using (var lockCmd = db.Database.GetDbConnection().CreateCommand())
            {
                lockCmd.Transaction = db.Database.CurrentTransaction!.GetDbTransaction() as NpgsqlTransaction;
                lockCmd.CommandText = "SELECT pg_advisory_xact_lock(hashtext(@pid));";
                var lp = lockCmd.CreateParameter();
                lp.ParameterName = "@pid";
                lp.Value = paymentIdStr;
                lockCmd.Parameters.Add(lp);
                await lockCmd.ExecuteNonQueryAsync(ct);
            }

            // 4) ¿Ya procesamos este payment id? (chequeo en transacción)
            var pagoExistente = await db.Pagos
                .IgnoreQueryFilters()
                .FirstOrDefaultAsync(p => p.Medio == MedioPago.MercadoPago && p.ReferenciaExterna == paymentIdStr, ct);

            if (pagoExistente is not null && pagoExistente.Estado != EstadoPago.Pendiente)
            {
                await tx.CommitAsync(ct);
                logger.LogInformation("Webhook MP: pago {PaymentId} ya procesado (idempotente), estado={Estado}", paymentId, pagoExistente.Estado);
                return Results.Ok();
            }

            // 5) Buscar la reserva asociada: por ReferenciaPago = payment id, o vía metadata["pedido"]
            var reserva = await db.ReservasStock
                .IgnoreQueryFilters()
                .FirstOrDefaultAsync(r => r.ReferenciaPago == paymentIdStr, ct);

            Pedido? pedido = null;
            if (reserva is null
                && estadoProveedor.Metadatos is not null
                && estadoProveedor.Metadatos.TryGetValue("pedido", out var pedidoMeta)
                && int.TryParse(pedidoMeta, out var pedidoMetaId))
            {
                pedido = await db.Pedidos.IgnoreQueryFilters().FirstOrDefaultAsync(p => p.Id == pedidoMetaId, ct);
                if (pedido is not null)
                {
                    reserva = await db.ReservasStock
                        .IgnoreQueryFilters()
                        .Where(r => r.PedidoId == pedido.Id)
                        .OrderByDescending(r => r.Id)
                        .FirstOrDefaultAsync(ct);
                }
            }
            else if (reserva?.PedidoId is int pid)
            {
                pedido = await db.Pedidos.IgnoreQueryFilters().FirstOrDefaultAsync(p => p.Id == pid, ct);
            }

            var estadoNuevo = estadoProveedor.Estado;
            var montoConfirmado = estadoProveedor.MontoConfirmado ?? 0;
            var sucursalId = reserva?.SucursalId ?? pagoExistente?.SucursalId ?? 0;
            Venta? ventaCreada = null;

            if (estadoNuevo == EstadoPago.Aprobado)
            {
                if (reserva is not null && reserva.Estado == EstadoReservaStock.Activa)
                {
                    // ===== PAGO APROBADO CON RESERVA ACTIVA =====
                    // Confirmar reserva (claim atómico Activa→Confirmada; el stock YA se descontó
                    // al reservar, acá solo se reclasifica el movimiento ReservaOnline→Venta).
                    var confirmado = await stockService.ConfirmarReservaAsync(reserva.Id, paymentIdStr, 0, ct);

                    if (confirmado && pedido is not null && pedido.Estado == EstadoPedido.Pendiente)
                    {
                        var caja = await db.Cajas
                            .IgnoreQueryFilters()
                            .FirstOrDefaultAsync(c => c.SucursalId == reserva.SucursalId && c.Activa, ct);

                        if (caja is not null)
                        {
                            var venta = new Venta
                            {
                                SucursalId = reserva.SucursalId,
                                ClienteId = pedido.ClienteId,
                                UsuarioId = null, // Ventas online no tienen vendedor asignado
                                CajaId = caja.Id,
                                Fecha = DateTime.UtcNow,
                                Subtotal = pedido.Total,
                                Descuento = 0,
                                Total = pedido.Total,
                                Estado = EstadoVenta.Confirmada,
                                Observaciones = $"Pedido online #{pedido.Id} - Pago MP {paymentId}"
                                    + (string.IsNullOrWhiteSpace(pedido.Observaciones) ? "" : $" - {pedido.Observaciones}"),
                                Creado = DateTime.UtcNow
                            };

                            var items = JsonSerializer.Deserialize<List<PedidoItemJson>>(pedido.ItemsJson) ?? new();
                            foreach (var item in items)
                            {
                                venta.Detalles.Add(new VentaDetalle
                                {
                                    SucursalId = reserva.SucursalId,
                                    ProductoId = item.ProductoId,
                                    VarianteId = item.VarianteId,
                                    Cantidad = item.Cantidad,
                                    PrecioUnitario = item.PrecioUnitario,
                                    CostoUnitario = 0,
                                    AlicuotaIva = 21m,
                                    Descuento = 0,
                                    Subtotal = Math.Round(item.Cantidad * item.PrecioUnitario, 2, MidpointRounding.AwayFromZero)
                                });
                            }

                            foreach (var detalle in venta.Detalles)
                            {
                                var prod = await db.Productos
                                    .IgnoreQueryFilters()
                                    .FirstOrDefaultAsync(p => p.Id == detalle.ProductoId && p.SucursalId == reserva.SucursalId, ct);
                                if (prod is not null)
                                    detalle.CostoUnitario = prod.PrecioCosto;
                            }

                            db.Ventas.Add(venta);
                            await db.SaveChangesAsync(ct);

                            pedido.Estado = EstadoPedido.Confirmado;
                            pedido.Actualizado = DateTime.UtcNow;
                            ventaCreada = venta;

                            logger.LogInformation("Webhook MP: venta {VentaId} creada desde pedido {PedidoId}", venta.Id, pedido.Id);
                        }
                        else
                        {
                            logger.LogError("Webhook MP: no hay caja activa en sucursal {SucursalId} para el pedido {PedidoId}", reserva.SucursalId, pedido.Id);
                        }
                    }
                }
                else if (reserva is not null)
                {
                    // ===== PAGO TARDÍO: reserva ya vencida/liberada =====
                    // No hay stock reservado para este pago → Alerta al dueño y pedido "ADevolver".
                    // NUNCA stock negativo: no se vende ni se descuenta.
                    sucursalId = reserva.SucursalId;

                    if (pedido is not null && pedido.Estado != EstadoPedido.ADevolver)
                    {
                        pedido.Estado = EstadoPedido.ADevolver;
                        pedido.Actualizado = DateTime.UtcNow;

                        db.Alertas.Add(new Alerta
                        {
                            SucursalId = reserva.SucursalId,
                            Tipo = "PagoTardioSinStock",
                            Mensaje = $"Pago {paymentIdStr} aprobado llegó para la reserva #{reserva.Id} ya vencida/liberada (Pedido #{pedido.Id}) sin stock reservado. Pedido marcado ADevolver.",
                            FechaUtc = DateTime.UtcNow,
                            Leida = false,
                            Creado = DateTime.UtcNow
                        });

                        logger.LogWarning("Webhook MP: pago tardío sin stock. Pago={PaymentId}, Reserva={ReservaId}, Pedido={PedidoId} → ADevolver",
                            paymentId, reserva.Id, pedido.Id);
                    }
                }
                else
                {
                    // Pago sin reserva (POS/QR presencial): ubicar sucursal por external_reference "venta-{id}"
                    if (pagoExistente is not null)
                    {
                        sucursalId = pagoExistente.SucursalId;
                    }
                    else if (estadoProveedor.Metadatos is not null
                        && estadoProveedor.Metadatos.TryGetValue("venta", out var ventaMeta)
                        && int.TryParse(ventaMeta, out var vMetaId))
                    {
                        var venta = await db.Ventas.AsNoTracking().IgnoreQueryFilters().FirstOrDefaultAsync(v => v.Id == vMetaId, ct);
                        if (venta is not null) sucursalId = venta.SucursalId;
                    }
                }
            }
            else if (estadoNuevo is EstadoPago.Rechazado or EstadoPago.Devuelto)
            {
                // ===== PAGO RECHAZADO/CANCELADO/DEVUELTO =====
                // Liberar la reserva (restaura stock vía movimiento LiberacionReserva)
                if (reserva is not null && reserva.Estado == EstadoReservaStock.Activa)
                {
                    await stockService.LiberarReservaAsync(
                        reserva.Id,
                        $"Pago {estadoNuevo} (webhook MP {paymentId})",
                        0, ct);
                    // LiberarReservaAsync marca el pedido Cancelado si no quedan reservas activas
                }
            }

            // 6) Registrar/actualizar Pago (idempotente por payment id = ReferenciaExterna)
            if (pagoExistente is null)
            {
                pagoExistente = new Pago
                {
                    SucursalId = sucursalId > 0 ? sucursalId : 1,
                    VentaId = ventaCreada?.Id, // Nullable: pagos tardíos sin stock (ADevolver) no tienen venta
                    Medio = MedioPago.MercadoPago,
                    Monto = montoConfirmado,
                    ReferenciaExterna = paymentIdStr,
                    Estado = estadoNuevo,
                    Metadatos = estadoProveedor.Metadatos ?? new()
                };
                db.Pagos.Add(pagoExistente);
                await db.SaveChangesAsync(ct);

                if (pedido is not null && pedido.PagoId is null)
                {
                    pedido.PagoId = pagoExistente.Id;
                }
            }
            else if (pagoExistente.Estado != estadoNuevo)
            {
                pagoExistente.Estado = estadoNuevo;
                if (montoConfirmado > 0) pagoExistente.Monto = montoConfirmado;
                if (estadoProveedor.Metadatos is not null)
                    foreach (var kv in estadoProveedor.Metadatos) pagoExistente.Metadatos[kv.Key] = kv.Value;
                if (ventaCreada is not null) pagoExistente.VentaId = ventaCreada.Id;
            }

            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);

            logger.LogInformation("Webhook MP: procesado payment_id={PaymentId}, estado={Estado}, monto={Monto}",
                paymentId, estadoNuevo, montoConfirmado);

            return Results.Ok();
        }
        catch (Exception ex)
        {
            await tx.RollbackAsync(ct);
            logger.LogError(ex, "Webhook MP: error procesando payment_id={PaymentId}", paymentId);
            return Results.Problem(statusCode: 500, title: "Error interno", detail: "Error procesando webhook");
        }
    }

    private sealed record PedidoItemJson(int ProductoId, int? VarianteId, decimal Cantidad, decimal PrecioUnitario, string ProductoNombre, string? VarianteNombre);

    private static int ExtraerVentaId(string referencia)
    {
        // Formatos esperados: "venta-123", "venta-123-mercadopago", "pref_abc123" (MP preference ID)
        var partes = referencia.Split('-', StringSplitOptions.RemoveEmptyEntries);
        if (partes.Length >= 2 && partes[0].Equals("venta", StringComparison.OrdinalIgnoreCase)
            && int.TryParse(partes[1], out var id))
            return id;
        return 0;
    }

    // ============================================================
    // GET /pagos/reconciliacion
    // ============================================================
    public sealed record ReconciliacionItem(
        DateTime Fecha,
        string MedioPago,
        decimal MontoSistema,
        decimal? MontoProveedor,
        decimal Diferencia,
        string Estado,
        string? ReferenciaSistema,
        string? ReferenciaProveedor
    );

    private static async Task<IResult> Reconciliacion(
        AppDbContext db,
        ITenantContext tenant,
        ProcesadorPagoFactory factory,
        DateTime? desde = null,
        DateTime? hasta = null,
        MedioPago? medioPago = null,
        int minutosAntiguedad = 30,
        CancellationToken ct = default)
    {
        var sucursalId = tenant.SucursalId;
        if (sucursalId < 1) return ApiProblemDetails.Validation("Contexto de sucursal inválido.");

        var corte = DateTime.UtcNow.AddMinutes(-minutosAntiguedad);

        var query = db.Pagos
            .Where(p => p.SucursalId == sucursalId
                && p.Estado == EstadoPago.Pendiente
                && p.Fecha <= corte);

        if (desde.HasValue) query = query.Where(p => p.Fecha >= desde.Value);
        if (hasta.HasValue) query = query.Where(p => p.Fecha <= hasta.Value);
        if (medioPago.HasValue) query = query.Where(p => p.Medio == medioPago.Value);

        var pagosPendientes = await query
            .OrderBy(p => p.Fecha)
            .ToListAsync(ct);

        var items = new List<ReconciliacionItem>();

        foreach (var pago in pagosPendientes)
        {
            var procesador = factory.TryObtenerProcesador(pago.Medio);
            if (procesador is null)
            {
                items.Add(new ReconciliacionItem(
                    Fecha: pago.Fecha,
                    MedioPago: pago.Medio.ToString(),
                    MontoSistema: pago.Monto,
                    MontoProveedor: null,
                    Diferencia: 0,
                    Estado: "SinProcesador",
                    ReferenciaSistema: pago.ReferenciaExterna,
                    ReferenciaProveedor: null
                ));
                continue;
            }

            var estadoProv = await procesador.ConsultarEstadoAsync(pago.ReferenciaExterna ?? "", ct);
            var montoProv = estadoProv.MontoConfirmado;
            var diff = montoProv.HasValue ? Math.Abs(pago.Monto - montoProv.Value) : 0;
            var estadoConciliado = montoProv.HasValue && diff < 0.01m ? "Conciliado" : "Diferencia";

            items.Add(new ReconciliacionItem(
                Fecha: pago.Fecha,
                MedioPago: pago.Medio.ToString(),
                MontoSistema: pago.Monto,
                MontoProveedor: montoProv,
                Diferencia: diff,
                Estado: montoProv.HasValue ? estadoConciliado : "PendienteRevision",
                ReferenciaSistema: pago.ReferenciaExterna,
                ReferenciaProveedor: estadoProv.ReferenciaProveedor
            ));

            // Si el proveedor dice aprobado y nosotros pendiente, actualizar (reconciliación automática)
            if (estadoProv.Estado == EstadoPago.Aprobado && pago.Estado == EstadoPago.Pendiente)
            {
                pago.Estado = EstadoPago.Aprobado;
                if (montoProv.HasValue) pago.Monto = montoProv.Value;
                if (estadoProv.Metadatos is not null)
                    foreach (var kv in estadoProv.Metadatos) pago.Metadatos[kv.Key] = kv.Value;
            }
        }

        await db.SaveChangesAsync(ct);
        return Results.Ok(items);
    }

    // ============================================================
    // GET /pagos/{ventaId}/estado
    // ============================================================
    public sealed record EstadoPagoVentaResponse(
        int VentaId,
        decimal TotalVenta,
        decimal TotalPagado,
        decimal SaldoPendiente,
        IReadOnlyList<PagoItem> Pagos
    );

    public sealed record PagoItem(
        int Id,
        string Medio,
        decimal Monto,
        string Estado,
        string? ReferenciaExterna,
        DateTime Fecha,
        Dictionary<string, string> Metadatos
    );

    private static async Task<IResult> ObtenerEstadoVenta(
        int ventaId,
        AppDbContext db,
        ITenantContext tenant,
        CancellationToken ct)
    {
        var sucursalId = tenant.SucursalId;
        if (sucursalId < 1) return ApiProblemDetails.Validation("Contexto de sucursal inválido.");
        if (ventaId < 1) return ApiProblemDetails.Validation("ventaId inválido.");

        var venta = await db.Ventas
            .AsNoTracking()
            .Include(v => v.Pagos)
            .FirstOrDefaultAsync(v => v.Id == ventaId && v.SucursalId == sucursalId, ct);

        if (venta is null)
            return Results.NotFound($"Venta {ventaId} no encontrada.");

        var pagos = venta.Pagos
            .OrderBy(p => p.Fecha)
            .Select(p => new PagoItem(
                p.Id,
                p.Medio.ToString(),
                p.Monto,
                p.Estado.ToString(),
                p.ReferenciaExterna,
                p.Fecha,
                p.Metadatos
            ))
            .ToList();

        var totalPagado = pagos.Where(p => p.Estado == "Aprobado").Sum(p => p.Monto);
        var saldoPendiente = venta.Total - totalPagado;

        return Results.Ok(new EstadoPagoVentaResponse(
            VentaId: venta.Id,
            TotalVenta: venta.Total,
            TotalPagado: totalPagado,
            SaldoPendiente: saldoPendiente,
            Pagos: pagos
        ));
    }
}