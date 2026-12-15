using Ecommerce.Api.Services.Notificaciones;
using Lib.Net.Http.WebPush;
using Lib.Net.Http.WebPush.Authentication;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using System.Net;
using System.Net.Http.Headers;

namespace Ecommerce.Api.Services.Notificaciones;

/// <summary>
/// Servicio para enviar notificaciones Web Push usando VAPID (RFC 8292).
/// Wrapper sobre Lib.Net.Http.WebPush (MIT).
/// Documentación: https://developer.mozilla.org/en-US/docs/Web/API/Push_API
/// API Lib.Net.Http.WebPush 3.1: PushServiceClient, VapidAuthentication, PushSubscription, PushMessage
/// </summary>
public sealed class WebPushSender
{
    private readonly VapidOptions _vapidOptions;
    private readonly ILogger<WebPushSender> _logger;
    private readonly PushServiceClient _pushClient;
    private readonly VapidAuthentication _vapidAuth;

    public WebPushSender(
        IOptions<VapidOptions> vapidOptions,
        ILogger<WebPushSender> logger,
        IHttpClientFactory httpClientFactory)
    {
        _vapidOptions = vapidOptions.Value;
        _logger = logger;

        // Configurar VapidAuthentication con claves (base64url strings)
        _vapidAuth = new VapidAuthentication(
            publicKey: _vapidOptions.PublicKeyBase64Url!,
            privateKey: Convert.ToBase64String(_vapidOptions.PrivateKeyBytes!))
        {
            Subject = _vapidOptions.Subject,
            Expiration = 12 * 60 * 60 // 12 horas (recomendado por RFC 8292)
        };

        var httpClient = httpClientFactory.CreateClient();
        _pushClient = new PushServiceClient(httpClient)
        {
            DefaultAuthentication = _vapidAuth,
            DefaultAuthenticationScheme = VapidAuthenticationScheme.Vapid,
            DefaultTimeToLive = 4 * 60 * 60 // 4 horas TTL por defecto
        };
    }

    /// <summary>
    /// Envía una notificación push a una suscripción.
    /// </summary>
    /// <param name="subscription">Suscripción con endpoint, p256dh y auth</param>
    /// <param name="payload">JSON del payload (ej. {"title":"Venta","body":"Vendiste..."})</param>
    /// <param name="ct">Token de cancelación</param>
    /// <returns>Resultado del envío</returns>
    public async Task<PushSendResult> SendAsync(
        PushSubscriptionData subscription,
        string payload,
        CancellationToken ct = default)
    {
        var pushSubscription = new PushSubscription
        {
            Endpoint = subscription.Endpoint
        };
        pushSubscription.SetKey(PushEncryptionKeyName.P256DH, subscription.P256dh);
        pushSubscription.SetKey(PushEncryptionKeyName.Auth, subscription.Auth);

        var message = new PushMessage(payload)
        {
            Urgency = PushMessageUrgency.High, // Para alertas importantes
            Topic = "notification" // Para reemplazar notificaciones previas del mismo tipo
        };

        try
        {
            await _pushClient.RequestPushMessageDeliveryAsync(
                pushSubscription,
                message,
                ct);

            // Si no lanza excepción, fue exitoso (2xx)
            _logger.LogDebug("Push enviado OK: Endpoint={Endpoint}", subscription.Endpoint);
            return PushSendResult.Success;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (PushServiceClientException ex)
        {
            // Excepción tipada de la librería con info del response (non-2xx)
            if (ex.StatusCode == HttpStatusCode.NotFound || ex.StatusCode == (HttpStatusCode)410)
            {
                _logger.LogWarning("Push falló 404/410 (suscripción inválida): Endpoint={Endpoint}, Status={Status}",
                    subscription.Endpoint, ex.StatusCode);
                return PushSendResult.SubscriptionExpired;
            }
            
            _logger.LogError(ex, "PushServiceClientException: Endpoint={Endpoint}, Status={Status}, Body={Body}",
                subscription.Endpoint, ex.StatusCode, ex.Body);
            throw;
        }
        catch (HttpRequestException)
        {
            throw; // Re-lanzar para que el BackgroundService decida reintentar
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error inesperado enviando push: Endpoint={Endpoint}", subscription.Endpoint);
            throw;
        }
    }
}

/// <summary>
/// Datos de suscripción push para uso interno (evita conflicto de nombres con Lib.Net.Http.WebPush.PushSubscription).
/// </summary>
public readonly record struct PushSubscriptionData(
    string Endpoint,
    string P256dh,
    string Auth);

/// <summary>
/// Resultado del envío de push.
/// </summary>
public enum PushSendResult
{
    Success = 0,
    SubscriptionExpired = 1,    // 404/410 → borrar suscripción local
    TemporaryFailure = 2        // Otros errores → reintentar
}