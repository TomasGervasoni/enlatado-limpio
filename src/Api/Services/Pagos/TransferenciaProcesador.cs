using Ecommerce.Domain.Entities;

namespace Ecommerce.Api.Services.Pagos;

/// <summary>
/// Procesador para transferencia bancaria.
/// Crea un pago en estado Pendiente con datos bancarios (CBU/CVU/alias) para que el cliente transfiera.
/// La aprobación es MANUAL: un operador verifica el acreditamiento y aprueba desde el backoffice.
/// </summary>
public sealed class TransferenciaProcesador : IProcesadorPago
{
    private readonly IConfiguration _configuration;

    public MedioPago Medio => MedioPago.Transferencia;

    public TransferenciaProcesador(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    public Task<ProcesadorResultado> CrearPagoAsync(ContextoPago contexto, CancellationToken ct = default)
    {
        // Leer datos bancarios de configuración (pueden variar por sucursal/empresa)
        var cbu = _configuration["Pagos:Transferencia:CBU"] ?? "0000000000000000000000";
        var cvu = _configuration["Pagos:Transferencia:CVU"] ?? "0000000000000000000000";
        var alias = _configuration["Pagos:Transferencia:Alias"] ?? "MI.EMPRESA.TRANSFERENCIA";
        var titular = _configuration["Pagos:Transferencia:Titular"] ?? "Mi Empresa S.A.";
        var cuit = _configuration["Pagos:Transferencia:CUIT"] ?? "20-12345678-9";
        var banco = _configuration["Pagos:Transferencia:Banco"] ?? "Banco Ejemplo";

        var instrucciones = $"""
            Transferencia bancaria - Venta #{contexto.VentaId}
            Monto: ${contexto.Monto:N2}
            Referencia: {contexto.ExternalReference ?? $"VENTA-{contexto.VentaId}"}
            
            Datos de la cuenta:
            Titular: {titular}
            CUIT: {cuit}
            Banco: {banco}
            CBU: {cbu}
            CVU: {cvu}
            Alias: {alias}
            
            IMPORTANTE: Incluir la referencia en la transferencia para agilizar la acreditación.
            La acreditación puede tardar hasta 24hs hábiles. Una vez acreditada, un operador aprobará manualmente el pago.
            """;

        // Generar QR con datos EMVCo para transferencia (opcional, algunos bancos lo soportan)
        var qrData = GenerarQrTransferencia(alias, contexto.Monto, contexto.ExternalReference ?? $"VENTA-{contexto.VentaId}");
        var qrImageBase64 = GenerarQrPlaceholder(qrData);

        return Task.FromResult(new ProcesadorResultado(
            Exito: true,
            ReferenciaExterna: contexto.ExternalReference ?? $"venta-{contexto.VentaId}",
            Estado: EstadoPago.Pendiente,
            QrData: qrData,
            QrImageBase64: qrImageBase64,
            Expiracion: DateTime.UtcNow.AddHours(24), // Transferencia suele tener 24hs para acreditar
            Metadatos: new Dictionary<string, string>
            {
                ["cbu"] = cbu,
                ["cvu"] = cvu,
                ["alias"] = alias,
                ["titular"] = titular,
                ["cuit"] = cuit,
                ["banco"] = banco,
                ["instrucciones"] = instrucciones
            }
        ));
    }

    public Task<EstadoPagoProveedor> ConsultarEstadoAsync(string referenciaExterna, CancellationToken ct = default)
    {
        // Para transferencia no hay consulta automática a API bancaria.
        // El estado se mantiene como Pendiente hasta que un operador lo aprueba manualmente.
        return Task.FromResult(new EstadoPagoProveedor(
            Estado: EstadoPago.Pendiente,
            ReferenciaProveedor: referenciaExterna,
            Metadatos: new Dictionary<string, string> { ["nota"] = "Aprobación manual requerida" }
        ));
    }

    public Task<ProcesadorResultado> ProcesarWebhookAsync(string payload, CancellationToken ct = default)
    {
        // Algunos bancos/envíos de comprobante pueden enviar webhook.
        // Por ahora lo tratamos como notificación informativa: no cambia el estado automáticamente.
        return Task.FromResult(new ProcesadorResultado(
            Exito: true,
            Estado: EstadoPago.Pendiente,
            Metadatos: new Dictionary<string, string> { ["nota"] = "Webhook recibido - requiere verificación manual" }
        ));
    }

    private static string GenerarQrTransferencia(string alias, decimal monto, string referencia)
    {
        // Formato EMVCo simplificado para transferencia (alias + monto + referencia)
        // En Argentina se usa el estándar EMVCo QR para pagos con transferencia.
        // Esto es un stub; implementación real seguiría especificación BCRA/EMVCo.
        return $"transferencia://alias/{alias}?monto={monto}&ref={Uri.EscapeDataString(referencia)}";
    }

    private static string GenerarQrPlaceholder(string qrData)
    {
        return $"data:image/png;base64,{Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes($"QR:{qrData}"))}";
    }
}