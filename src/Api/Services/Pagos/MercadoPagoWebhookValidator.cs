using System.Security.Cryptography;
using Microsoft.Extensions.Options;

namespace Ecommerce.Api.Services.Pagos;

/// <summary>
/// Validador de firma HMAC-SHA256 para webhooks de MercadoPago.
/// Doc: https://www.mercadopago.com.ar/developers/es/docs/checkout-pro-orders/resources/notifications/webhooks
///
/// Cómo firma MercadoPago (formato REAL, no inventar otro):
/// - Header x-signature: "ts=1704908010,v1=618c8534...". Partes separadas por COMA, clave y valor con "=".
/// - Header x-request-id: id del pedido HTTP.
/// - data.id viene en el QUERY STRING de la URL (?data.id=123&amp;type=payment). Si es alfanumérico va en minúsculas.
/// - Texto firmado (manifest): "id:{data.id};request-id:{x-request-id};ts:{ts};"
/// </summary>
public sealed class MercadoPagoWebhookValidator
{
    private readonly string _webhookSecret;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<MercadoPagoWebhookValidator> _logger;

    public const string SignatureHeader = "x-signature";
    public const string RequestIdHeader = "x-request-id";
    public static readonly TimeSpan MaxTimestampAge = TimeSpan.FromMinutes(5);

    public MercadoPagoWebhookValidator(IOptions<MercadoPagoOptions> options, TimeProvider timeProvider, ILogger<MercadoPagoWebhookValidator> logger)
    {
        _webhookSecret = options.Value.WebhookSecret ?? throw new InvalidOperationException("MERCADOPAGO_WEBHOOK_SECRET no configurado.");
        _timeProvider = timeProvider;
        _logger = logger;
    }

    /// <summary>
    /// Valida la firma del webhook de MercadoPago.
    /// </summary>
    /// <param name="dataId">Valor de data.id tomado del query string de la notificación.</param>
    /// <param name="signatureHeader">Valor del header x-signature ("ts=...,v1=...").</param>
    /// <param name="requestIdHeader">Valor del header x-request-id.</param>
    /// <returns>True si la firma coincide y el timestamp está dentro de la ventana de 5 minutos.</returns>
    public bool ValidarFirma(string? dataId, string? signatureHeader, string? requestIdHeader)
    {
        if (string.IsNullOrWhiteSpace(dataId) || string.IsNullOrWhiteSpace(signatureHeader) || string.IsNullOrWhiteSpace(requestIdHeader))
        {
            _logger.LogWarning("Webhook MP: faltan data.id, x-signature o x-request-id");
            return false;
        }

        // x-signature: "ts=1704908010,v1=618c85..." → separar por coma y después por "="
        string? ts = null;
        string? firmaRecibida = null;
        foreach (var parte in signatureHeader.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var igual = parte.IndexOf('=');
            if (igual <= 0) continue;
            var clave = parte[..igual].Trim();
            var valor = parte[(igual + 1)..].Trim();
            if (clave.Equals("ts", StringComparison.OrdinalIgnoreCase)) ts = valor;
            else if (clave.Equals("v1", StringComparison.OrdinalIgnoreCase)) firmaRecibida = valor;
        }

        if (string.IsNullOrWhiteSpace(ts) || string.IsNullOrWhiteSpace(firmaRecibida) || !long.TryParse(ts, out var tsUnix))
        {
            _logger.LogWarning("Webhook MP: x-signature con formato inválido (falta ts o v1)");
            return false;
        }

        // Ventana de tiempo en los dos sentidos: ni muy viejo (repetición) ni del futuro.
        // MercadoPago manda ts en milisegundos en algunas integraciones y en segundos en otras.
        var fechaTs = tsUnix > 9_999_999_999
            ? DateTimeOffset.FromUnixTimeMilliseconds(tsUnix)
            : DateTimeOffset.FromUnixTimeSeconds(tsUnix);
        var diferencia = _timeProvider.GetUtcNow() - fechaTs;
        if (diferencia.Duration() > MaxTimestampAge)
        {
            _logger.LogWarning("Webhook MP: timestamp fuera de la ventana permitida ({Min:F1} min)", diferencia.TotalMinutes);
            return false;
        }

        // Si data.id es alfanumérico, MercadoPago lo firma en minúsculas.
        var manifest = $"id:{dataId.ToLowerInvariant()};request-id:{requestIdHeader};ts:{ts};";

        byte[] hashCalculado;
        using (var hmac = new HMACSHA256(System.Text.Encoding.UTF8.GetBytes(_webhookSecret)))
        {
            hashCalculado = hmac.ComputeHash(System.Text.Encoding.UTF8.GetBytes(manifest));
        }

        byte[] firmaBytes;
        try
        {
            firmaBytes = Convert.FromHexString(firmaRecibida);
        }
        catch (FormatException)
        {
            _logger.LogWarning("Webhook MP: v1 no es hexadecimal");
            return false;
        }

        // Comparación en tiempo constante: evita adivinar la firma midiendo cuánto tarda.
        if (!CryptographicOperations.FixedTimeEquals(hashCalculado, firmaBytes))
        {
            _logger.LogWarning("Webhook MP: firma inválida (no coincide HMAC)");
            return false;
        }

        return true;
    }
}
