using Ecommerce.Domain.Entities;

namespace Ecommerce.Api.Services.Pagos;

/// <summary>
/// Interfaz Strategy para procesar diferentes medios de pago.
/// Cada implementación maneja la lógica específica de su proveedor.
/// </summary>
public interface IProcesadorPago
{
    /// <summary>Medio de pago que maneja este procesador.</summary>
    MedioPago Medio { get; }

    /// <summary>
    /// Crea la estructura de pago inicial (preferencia MP, orden QR, instrucciones transferencia, etc.).
    /// Devuelve datos que el frontend usa para mostrar al comprador (URL, QR, CBU, etc.).
    /// </summary>
    Task<ProcesadorResultado> CrearPagoAsync(ContextoPago contexto, CancellationToken ct = default);

    /// <summary>
    /// Consulta el estado actual de un pago ya iniciado en el proveedor.
    /// </summary>
    Task<EstadoPagoProveedor> ConsultarEstadoAsync(string referenciaExterna, CancellationToken ct = default);

    /// <summary>
    /// Procesa una notificación de webhook del proveedor y devuelve el estado resultante.
    /// </summary>
    Task<ProcesadorResultado> ProcesarWebhookAsync(string payload, CancellationToken ct = default);
}

/// <summary>Contexto con la información necesaria para crear un pago.</summary>
public sealed record ContextoPago(
    int VentaId,
    int SucursalId,
    decimal Monto,
    string Descripcion,
    string? ExternalReference = null,
    string? PayerEmail = null,
    Dictionary<string, string>? Metadatos = null,
    int ExpiracionMinutos = 15
);

/// <summary>Resultado de una operación del procesador.</summary>
public sealed record ProcesadorResultado(
    bool Exito,
    string? ReferenciaExterna = null,
    EstadoPago Estado = EstadoPago.Pendiente,
    string? QrData = null,
    string? QrImageBase64 = null,
    string? InitPoint = null,
    string? SandboxInitPoint = null,
    DateTime? Expiracion = null,
    string? Error = null,
    Dictionary<string, string>? Metadatos = null
);

/// <summary>Estado de un pago según el proveedor (mapeo a EstadoPago del dominio).</summary>
public sealed record EstadoPagoProveedor(
    EstadoPago Estado,
    string? ReferenciaProveedor = null,
    decimal? MontoConfirmado = null,
    Dictionary<string, string>? Metadatos = null,
    string? ReferenciaExterna = null // external_reference del pago (la arma el servidor: ReferenciaPago)
);