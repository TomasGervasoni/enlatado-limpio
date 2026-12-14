using Ecommerce.Domain.Entities;

namespace Ecommerce.Api.Services.Pagos;

/// <summary>
/// Procesador para pagos en efectivo.
/// No requiere integración externa: el pago se aprueba inmediatamente al registrarse.
/// </summary>
public sealed class EfectivoProcesador : IProcesadorPago
{
    public MedioPago Medio => MedioPago.Efectivo;

    public Task<ProcesadorResultado> CrearPagoAsync(ContextoPago contexto, CancellationToken ct = default)
    {
        // Efectivo se aprueba al instante: no hay procesamiento asíncrono.
        return Task.FromResult(new ProcesadorResultado(
            Exito: true,
            ReferenciaExterna: contexto.ExternalReference ?? $"efectivo-{contexto.VentaId}-{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}",
            Estado: EstadoPago.Aprobado,
            Metadatos: new Dictionary<string, string>
            {
                ["nota"] = "Pago en efectivo aprobado automáticamente",
                ["fecha_hora"] = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ")
            }
        ));
    }

    public Task<EstadoPagoProveedor> ConsultarEstadoAsync(string referenciaExterna, CancellationToken ct = default)
    {
        // Efectivo siempre está aprobado una vez creado.
        return Task.FromResult(new EstadoPagoProveedor(
            Estado: EstadoPago.Aprobado,
            ReferenciaProveedor: referenciaExterna
        ));
    }

    public Task<ProcesadorResultado> ProcesarWebhookAsync(string payload, CancellationToken ct = default)
    {
        // Efectivo no tiene webhook.
        return Task.FromResult(new ProcesadorResultado(
            Exito: false,
            Estado: EstadoPago.Rechazado,
            Error: "Efectivo no usa webhooks"
        ));
    }
}