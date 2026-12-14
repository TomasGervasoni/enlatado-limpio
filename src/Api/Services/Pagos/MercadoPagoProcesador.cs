using System.Text.Json;
using Ecommerce.Api.Common;
using Ecommerce.Domain.Entities;
using Microsoft.Extensions.Logging;

namespace Ecommerce.Api.Services.Pagos;

/// <summary>Procesador para pagos con MercadoPago (Checkout Pro + QR).</summary>
public sealed class MercadoPagoProcesador : IProcesadorPago
{
    private readonly IMercadoPagoClient _client;
    private readonly ILogger<MercadoPagoProcesador> _logger;
    private readonly string _webhookBaseUrl;

    public MedioPago Medio => MedioPago.MercadoPago;

    public MercadoPagoProcesador(IMercadoPagoClient client, IConfiguration configuration, ILogger<MercadoPagoProcesador> logger)
    {
        _client = client;
        _logger = logger;
        _webhookBaseUrl = configuration["MercadoPago:WebhookBaseUrl"]?.TrimEnd('/')
            ?? throw new InvalidOperationException("Falta configuración 'MercadoPago:WebhookBaseUrl' (ej: https://api.miempresa.com/api/v1/pagos/webhook).");
    }

    /// <summary>
    /// Crea una preferencia de Checkout Pro (redirección web) o una orden QR (presencial).
    /// El tipo se decide por el metadato "tipo": "qr" | "checkout" (default: checkout).
    /// </summary>
    public async Task<ProcesadorResultado> CrearPagoAsync(ContextoPago contexto, CancellationToken ct = default)
    {
        var tipo = contexto.Metadatos?.GetValueOrDefault("tipo", "checkout") ?? "checkout";
        var externalRef = contexto.ExternalReference ?? $"venta-{contexto.VentaId}";

        if (tipo == "qr")
            return await CrearOrdenQrAsync(contexto, externalRef, ct);

        return await CrearPreferenciaAsync(contexto, externalRef, ct);
    }

    private async Task<ProcesadorResultado> CrearPreferenciaAsync(ContextoPago contexto, string externalRef, CancellationToken ct)
    {
        var item = new PreferenciaItem(
            Id: $"venta-{contexto.VentaId}",
            Title: contexto.Descripcion,
            Quantity: 1,
            UnitPrice: contexto.Monto,
            Description: $"Venta #{contexto.VentaId} - Sucursal {contexto.SucursalId}"
        );

        var payer = contexto.PayerEmail is not null
            ? new PreferenciaPayer(Email: contexto.PayerEmail)
            : null;

        var backUrls = new PreferenciaBackUrls(
            Success: $"{_webhookBaseUrl.Replace("/webhook", "")}/pago/exito?ventaId={contexto.VentaId}",
            Failure: $"{_webhookBaseUrl.Replace("/webhook", "")}/pago/fallo?ventaId={contexto.VentaId}",
            Pending: $"{_webhookBaseUrl.Replace("/webhook", "")}/pago/pendiente?ventaId={contexto.VentaId}"
        );

        var request = new PreferenciaRequest(
            Items: [item],
            ExternalReference: externalRef,
            Payer: payer,
            BackUrls: backUrls,
            NotificationUrl: _webhookBaseUrl
        );

        var result = await _client.CrearPreferenciaAsync(request, ct);
        if (!result.IsSuccess)
            return new ProcesadorResultado(false, Error: result.Error);

        var pref = result.Value!;
        return new ProcesadorResultado(
            Exito: true,
            ReferenciaExterna: pref.Id,
            Estado: EstadoPago.Pendiente,
            InitPoint: pref.InitPoint,
            SandboxInitPoint: pref.SandboxInitPoint,
            Metadatos: new Dictionary<string, string> { ["preference_id"] = pref.Id }
        );
    }

    private async Task<ProcesadorResultado> CrearOrdenQrAsync(ContextoPago contexto, string externalRef, CancellationToken ct)
    {
        var posId = $"pos-{contexto.SucursalId}";
        var expiration = DateTime.UtcNow.AddMinutes(contexto.ExpiracionMinutos).ToString("yyyy-MM-ddTHH:mm:ss.fffZ");

        var item = new QrOrdenItem(
            SkuNumber: $"venta-{contexto.VentaId}",
            Category: "venta_pos",
            Title: contexto.Descripcion,
            Description: $"Venta #{contexto.VentaId}",
            UnitPrice: contexto.Monto,
            Quantity: 1,
            TotalAmount: contexto.Monto
        );

        var request = new QrOrdenRequest(
            ExternalReference: externalRef,
            Title: contexto.Descripcion,
            Description: $"Venta #{contexto.VentaId} - Sucursal {contexto.SucursalId}",
            NotificationUrl: _webhookBaseUrl,
            TotalAmount: contexto.Monto,
            Items: [item],
            ExpirationDate: expiration,
            ExternalPosId: posId
        );

        var result = await _client.CrearOrdenQrAsync(request, ct);
        if (!result.IsSuccess)
            return new ProcesadorResultado(false, Error: result.Error);

        var orden = result.Value!;
        var qrImageBase64 = GenerarQrBase64(orden.QrData);

        return new ProcesadorResultado(
            Exito: true,
            ReferenciaExterna: orden.InStoreOrderId,
            Estado: EstadoPago.Pendiente,
            QrData: orden.QrData,
            QrImageBase64: qrImageBase64,
            Expiracion: DateTime.Parse(orden.ExpirationDate, null, System.Globalization.DateTimeStyles.AdjustToUniversal),
            Metadatos: new Dictionary<string, string> { ["in_store_order_id"] = orden.InStoreOrderId, ["pos_id"] = posId }
        );
    }

    public async Task<EstadoPagoProveedor> ConsultarEstadoAsync(string referenciaExterna, CancellationToken ct = default)
    {
        // Si la referencia es un payment ID numérico (caso webhook: data.id), consultar
        // DIRECTO al pago por ID: GET /v1/payments/{id} (doc MP). Nunca confiar en el body
        // del webhook; la API devuelve el estado real y los metadatos (ej: pedido).
        if (long.TryParse(referenciaExterna, out var paymentId))
        {
            var byId = await _client.ConsultarPagoAsync(paymentId, ct);
            if (byId.IsSuccess && byId.Value is not null)
            {
                var payment = byId.Value;
                return new EstadoPagoProveedor(
                    Estado: payment.MapearEstado(),
                    ReferenciaProveedor: payment.Id.ToString(),
                    MontoConfirmado: payment.TransactionAmount,
                    Metadatos: payment.Metadata,
                    ReferenciaExterna: payment.ExternalReference
                );
            }
        }

        // referenciaExterna puede ser preference_id o in_store_order_id (string):
        // buscar por external_reference (nuestra referencia de venta)
        var searchResult = await _client.ConsultarPagoPorReferenciaAsync(referenciaExterna, ct);
        if (searchResult.IsSuccess && searchResult.Value is not null)
        {
            var payment = searchResult.Value;
            return new EstadoPagoProveedor(
                Estado: payment.MapearEstado(),
                ReferenciaProveedor: payment.Id.ToString(),
                MontoConfirmado: payment.TransactionAmount,
                Metadatos: payment.Metadata,
                ReferenciaExterna: payment.ExternalReference
            );
        }

        return new EstadoPagoProveedor(Estado: EstadoPago.Pendiente, ReferenciaProveedor: referenciaExterna);
    }

    public async Task<ProcesadorResultado> ProcesarWebhookAsync(string payload, CancellationToken ct = default)
    {
        // El webhook de MP viene con { "action": "payment.updated", "data": { "id": 12345 } }
        // Deberíamos consultar el pago por ID y devolver el estado mapeado
        try
        {
            using var doc = JsonDocument.Parse(payload);
            var root = doc.RootElement;

            if (!root.TryGetProperty("data", out var data) || !data.TryGetProperty("id", out var idElement))
                return new ProcesadorResultado(false, Error: "Webhook payload inválido: falta data.id");

            var paymentId = idElement.GetInt64();
            var result = await _client.ConsultarPagoAsync(paymentId, ct);

            if (!result.IsSuccess || result.Value is null)
                return new ProcesadorResultado(false, Error: result.Error ?? "Pago no encontrado");

            var payment = result.Value;
            return new ProcesadorResultado(
                Exito: true,
                ReferenciaExterna: payment.ExternalReference ?? payment.Id.ToString(),
                Estado: payment.MapearEstado(),
                Metadatos: payment.Metadata
            );
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error procesando webhook MP");
            return new ProcesadorResultado(false, Error: $"Error parseando webhook: {ex.Message}");
        }
    }

    private static string GenerarQrBase64(string qrData)
    {
        // Generación simple de QR como base64 PNG usando una librería ligera
        // En producción se usaría QRCoder o similar. Aquí stub mínimo.
        // Para mantener sin dependencias extra, devolvemos placeholder.
        // NOTA: En implementación real, instalar QRCoder NuGet y generar PNG real.
        var placeholder = $"data:image/png;base64,{Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes($"QR:{qrData}"))}";
        return placeholder;
    }
}