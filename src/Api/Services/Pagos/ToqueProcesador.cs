using Ecommerce.Domain.Entities;

namespace Ecommerce.Api.Services.Pagos;

/// <summary>
/// Procesador stub para Toque (billetera digital argentina).
/// Devuelve NotSupported claramente - para implementar cuando se tenga credenciales/API.
/// </summary>
public sealed class ToqueProcesador : IProcesadorPago
{
    public MedioPago Medio => MedioPago.Toque;

    public Task<ProcesadorResultado> CrearPagoAsync(ContextoPago contexto, CancellationToken ct = default)
    {
        return Task.FromResult(new ProcesadorResultado(
            Exito: false,
            Estado: EstadoPago.Rechazado,
            Error: "Toque no implementado: requiere integración con API de Toque (credenciales, endpoints, webhooks). Contactar al proveedor para obtener documentación técnica."
        ));
    }

    public Task<EstadoPagoProveedor> ConsultarEstadoAsync(string referenciaExterna, CancellationToken ct = default)
    {
        return Task.FromResult(new EstadoPagoProveedor(
            Estado: EstadoPago.Pendiente,
            ReferenciaProveedor: referenciaExterna,
            Metadatos: new Dictionary<string, string> { ["nota"] = "Toque no implementado" }
        ));
    }

    public Task<ProcesadorResultado> ProcesarWebhookAsync(string payload, CancellationToken ct = default)
    {
        return Task.FromResult(new ProcesadorResultado(
            Exito: false,
            Estado: EstadoPago.Rechazado,
            Error: "Webhook Toque no implementado"
        ));
    }
}