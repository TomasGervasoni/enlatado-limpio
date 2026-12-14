using Ecommerce.Domain.Entities;

namespace Ecommerce.Api.Services.Pagos;

/// <summary>
/// Factory para obtener el procesador correspondiente a cada MedioPago.
/// Implementa el patrón Strategy: selecciona la implementación concreta en runtime.
/// </summary>
public sealed class ProcesadorPagoFactory
{
    private readonly IServiceProvider _services;

    public ProcesadorPagoFactory(IServiceProvider services)
    {
        _services = services;
    }

    /// <summary>
    /// Obtiene el procesador para el medio de pago indicado.
    /// Lanza excepción clara si el medio no tiene procesador registrado.
    /// </summary>
    public IProcesadorPago ObtenerProcesador(MedioPago medio)
    {
        IProcesadorPago? procesador = medio switch
        {
            MedioPago.MercadoPago => _services.GetService<MercadoPagoProcesador>(),
            MedioPago.Toque => _services.GetService<ToqueProcesador>(),
            MedioPago.Transferencia => _services.GetService<TransferenciaProcesador>(),
            MedioPago.Efectivo => _services.GetService<EfectivoProcesador>(),
            _ => null
        };

        if (procesador is null)
            throw new NotSupportedException($"Medio de pago '{medio}' no tiene procesador registrado. Verificar configuración DI.");

        return procesador;
    }

    /// <summary>
    /// Intenta obtener el procesador; devuelve null si no existe (para validación previa).
    /// </summary>
    public IProcesadorPago? TryObtenerProcesador(MedioPago medio)
    {
        try { return ObtenerProcesador(medio); }
        catch (NotSupportedException) { return null; }
    }
}