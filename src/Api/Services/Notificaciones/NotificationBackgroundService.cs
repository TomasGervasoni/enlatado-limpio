using Ecommerce.Data;
using Ecommerce.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Ecommerce.Api.Services.Notificaciones;

/// <summary>
/// BackgroundService que procesa la cola de notificaciones push.
/// - Desencola items y envía via WebPushSender
/// - Si 404/410 → borra la suscripción (endpoint inválido)
/// - Si error temporal → reencola con backoff exponencial (máx 5 intentos)
/// - Ejecuta cada 30 segundos para procesar items pendientes
/// </summary>
public sealed class NotificationBackgroundService : BackgroundService
{
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger<NotificationBackgroundService> _logger;
    private readonly NotificationQueue _queue;
    private readonly TimeSpan _processInterval = TimeSpan.FromSeconds(30);
    private const int MaxRetries = 5;
    private static readonly TimeSpan[] RetryDelays =
    [
        TimeSpan.FromMinutes(1),   // 1 min
        TimeSpan.FromMinutes(5),   // 5 min
        TimeSpan.FromMinutes(15),  // 15 min
        TimeSpan.FromHours(1),     // 1 hora
        TimeSpan.FromHours(4)      // 4 horas
    ];

    public NotificationBackgroundService(
        IServiceProvider serviceProvider,
        ILogger<NotificationBackgroundService> logger,
        NotificationQueue queue)
    {
        _serviceProvider = serviceProvider;
        _logger = logger;
        _queue = queue;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("NotificationBackgroundService iniciado (intervalo: {Interval}s)", _processInterval.TotalSeconds);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ProcessQueueAsync(stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error en NotificationBackgroundService procesando cola");
            }

            try
            {
                await Task.Delay(_processInterval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }

        _logger.LogInformation("NotificationBackgroundService detenido");
    }

    private async Task ProcessQueueAsync(CancellationToken ct)
    {
        var processed = 0;
        var failed = 0;
        var expired = 0;

        while (await _queue.DequeueAsync(ct) is { } item)
        {
            if (ct.IsCancellationRequested) break;

            // Si el item tiene ProximaReintento en el futuro, reencolar y continuar
            if (item.ProximaReintento.HasValue && item.ProximaReintento.Value > DateTime.UtcNow)
            {
                await _queue.EnqueueAsync(item, ct);
                continue;
            }

            var result = await SendNotificationAsync(item, ct);

            switch (result)
            {
                case PushSendResult.Success:
                    processed++;
                    break;
                case PushSendResult.SubscriptionExpired:
                    expired++;
                    await DeleteSubscriptionAsync(item.SuscripcionPushId, ct);
                    break;
                case PushSendResult.TemporaryFailure:
                    failed++;
                    await RequeueWithBackoffAsync(item, ct);
                    break;
            }
        }

        if (processed > 0 || failed > 0 || expired > 0)
        {
            _logger.LogInformation("Cola notificaciones: procesadas={Processed}, fallidas={Failed}, expiradas={Expired}, pendientes={Pending}",
                processed, failed, expired, _queue.PendingCount);
        }
    }

    private async Task<PushSendResult> SendNotificationAsync(NotificationWorkItem item, CancellationToken ct)
    {
        using var scope = _serviceProvider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var sender = scope.ServiceProvider.GetRequiredService<WebPushSender>();

        // Cargar suscripción con tracking para poder borrarla si expira
        var suscripcion = await db.SuscripcionesPush
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == item.SuscripcionPushId, ct);

        if (suscripcion is null)
        {
            _logger.LogWarning("Suscripción push no encontrada (ID={Id}), se descarta notificación", item.SuscripcionPushId);
            return PushSendResult.Success; // No reintentar: la suscripción ya no existe
        }

        var pushSubscription = new PushSubscriptionData(
            Endpoint: suscripcion.Endpoint,
            P256dh: suscripcion.P256dh,
            Auth: suscripcion.Auth);

        try
        {
            return await sender.SendAsync(pushSubscription, item.PayloadJson, ct);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error enviando push a suscripción {SubscriptionId}", item.SuscripcionPushId);
            return PushSendResult.TemporaryFailure;
        }
    }

    private async Task DeleteSubscriptionAsync(int suscripcionPushId, CancellationToken ct)
    {
        using var scope = _serviceProvider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var suscripcion = await db.SuscripcionesPush
            .FirstOrDefaultAsync(s => s.Id == suscripcionPushId, ct);

        if (suscripcion is not null)
        {
            db.SuscripcionesPush.Remove(suscripcion);
            await db.SaveChangesAsync(ct);
            _logger.LogInformation("Suscripción push {SubscriptionId} eliminada (endpoint 404/410)", suscripcionPushId);
        }
    }

    private async Task RequeueWithBackoffAsync(NotificationWorkItem item, CancellationToken ct)
    {
        var nextAttempt = item.Intento + 1;

        if (nextAttempt > MaxRetries)
        {
            _logger.LogWarning("Notificación {SubscriptionId} descartada tras {MaxRetries} intentos fallidos",
                item.SuscripcionPushId, MaxRetries);
            return;
        }

        var delay = RetryDelays[Math.Min(nextAttempt - 1, RetryDelays.Length - 1)];
        var nextRetryAt = DateTime.UtcNow.Add(delay);

        var requeued = item with
        {
            Intento = nextAttempt,
            ProximaReintento = nextRetryAt
        };

        await _queue.EnqueueAsync(requeued, ct);
        _logger.LogDebug("Notificación {SubscriptionId} reencolada (intento {Attempt}/{MaxRetries}, próximo en {Delay})",
            item.SuscripcionPushId, nextAttempt, MaxRetries, delay);
    }
}