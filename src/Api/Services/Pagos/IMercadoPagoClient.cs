using Ecommerce.Api.Common;
using Ecommerce.Domain.Entities;

namespace Ecommerce.Api.Services.Pagos;

/// <summary>
/// Interfaz para el cliente de MercadoPago (permite fake en tests).
/// </summary>
public interface IMercadoPagoClient
{
    Task<Result<PreferenciaResponse>> CrearPreferenciaAsync(PreferenciaRequest request, CancellationToken ct = default);
    Task<Result<QrOrdenResponse>> CrearOrdenQrAsync(QrOrdenRequest request, CancellationToken ct = default);
    Task<Result<PaymentResponse>> ConsultarPagoAsync(long paymentId, CancellationToken ct = default);
    Task<Result<PaymentResponse?>> ConsultarPagoPorReferenciaAsync(string externalReference, CancellationToken ct = default);
}