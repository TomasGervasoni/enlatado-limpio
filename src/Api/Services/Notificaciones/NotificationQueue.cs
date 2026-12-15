using System.Collections.Concurrent;
using System.Threading.Channels;

namespace Ecommerce.Api.Services.Notificaciones;

/// <summary>
/// Cola de notificaciones push para procesamiento en background (Channel pattern).
/// Permite encolar notificaciones desde request HTTP y procesarlas asíncronamente.
/// </summary>
public sealed class NotificationQueue
{
    // Canal bounded para backpressure: si se llena, los productores esperan (no pierden notificaciones)
    private readonly Channel<NotificationWorkItem> _channel;

    public NotificationQueue(int capacity = 1000)
    {
        var options = new BoundedChannelOptions(capacity)
        {
            FullMode = BoundedChannelFullMode.Wait, // Bloquea al productor si la cola está llena
            SingleReader = true,                    // Un solo BackgroundService consume
            SingleWriter = false                    // Múltiples request HTTP pueden encolar
        };
        _channel = Channel.CreateBounded<NotificationWorkItem>(options);
    }

    /// <summary>
    /// Encola una notificación para envío posterior.
    /// Bloquea si la cola está llena (backpressure).
    /// </summary>
    public async ValueTask EnqueueAsync(NotificationWorkItem item, CancellationToken ct = default)
    {
        await _channel.Writer.WriteAsync(item, ct);
    }

    /// <summary>
    /// Intenta encolar sin bloquear. Retorna false si la cola está llena.
    /// </summary>
    public bool TryEnqueue(NotificationWorkItem item)
        => _channel.Writer.TryWrite(item);

    /// <summary>
    /// Lee el siguiente item de la cola (para el BackgroundService).
    /// </summary>
    public async ValueTask<NotificationWorkItem?> DequeueAsync(CancellationToken ct = default)
    {
        if (await _channel.Reader.WaitToReadAsync(ct))
        {
            if (_channel.Reader.TryRead(out var item))
                return item;
        }
        return null;
    }

    /// <summary>
    /// Número de items pendientes en la cola (para métricas/healthcheck).
    /// </summary>
    public int PendingCount => _channel.Reader.Count;
}

/// <summary>
/// Item de trabajo para enviar una notificación push.
/// </summary>
public sealed record NotificationWorkItem(
    int SuscripcionPushId,
    int SucursalId,
    string PayloadJson,
    int Intento = 0,           // Número de reintentos (0 = primer intento)
    DateTime? ProximaReintento = null // Si null, enviar ya; si fecha futura, esperar hasta entonces
);

/// <summary>
/// Tipos de notificación para logging y métricas.
/// </summary>
public static class NotificationTypes
{
    public const string VentaConfirmada = "VentaConfirmada";
    public const string StockMinimo = "StockMinimo";
    public const string AlertaStock = "AlertaStock";
    public const string AlertaSistema = "AlertaSistema";
}