namespace Ecommerce.Api.Services.Pagos;

/// <summary>Configuración de MercadoPago leída desde variables de entorno / appsettings.</summary>
public sealed class MercadoPagoOptions
{
    public const string SectionName = "MercadoPago";

    /// <summary>Access Token de la cuenta MercadoPago (NUNCA hardcodeado).</summary>
    public string? AccessToken { get; init; }

    /// <summary>Webhook Secret para validar firma HMAC-SHA256 (NUNCA hardcodeado).</summary>
    public string? WebhookSecret { get; init; }

    /// <summary>URL base de la API de MercadoPago (sandbox o producción).</summary>
    public string BaseUrl { get; init; } = "https://api.mercadopago.com";

    /// <summary>Valida que la configuración mínima esté presente.</summary>
    public bool IsValid => !string.IsNullOrWhiteSpace(AccessToken) && !string.IsNullOrWhiteSpace(WebhookSecret);
}