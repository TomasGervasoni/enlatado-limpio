using Ecommerce.Domain.Entities;

namespace Ecommerce.Domain.Services;

/// <summary>
/// Generador de códigos de barras propios (circulación restringida GS1 prefijo 2x).
/// Prefijo interno configurable (ej. "29") que NO choca con prefijos de balanza (20-24).
/// Secuencia por sucursal sin repetidos, a prueba de concurrencia.
/// </summary>
public interface IInternalBarcodeGenerator
{
    /// <summary>
    /// Genera el siguiente código de barras interno disponible para una sucursal.
    /// Formato: {PrefijoInterno}{SucursalId:D2}{Secuencia:D9} + dígito verificador = 13 dígitos EAN-13.
    /// Ejemplo: prefijo "29", sucursal 1, secuencia 1 → "2901000000001" + DV.
    /// </summary>
    /// <param name="sucursalId">ID de la sucursal</param>
    /// <param name="prefijoInterno">Prefijo GS1 2x (ej. "29", 2 dígitos)</param>
    /// <param name="getNextSequence">Función que obtiene el siguiente número de secuencia atómico (con lock BD)</param>
    /// <param name="cancellationToken">Token de cancelación</param>
    /// <returns>Código EAN-13 completo de 13 dígitos</returns>
    Task<string> GenerarSiguienteAsync(int sucursalId, string prefijoInterno, Func<Task<long>> getNextSequence, CancellationToken cancellationToken = default);

    /// <summary>
    /// Verifica si un código pertenece al rango interno (empieza con PrefijoInterno).
    /// </summary>
    bool EsCodigoInterno(string? code, string prefijoInterno);
}

/// <summary>
/// Implementación del generador de códigos internos.
/// </summary>
public sealed class InternalBarcodeGenerator : IInternalBarcodeGenerator
{
    public async Task<string> GenerarSiguienteAsync(int sucursalId, string prefijoInterno, Func<Task<long>> getNextSequence, CancellationToken cancellationToken = default)
    {
        if (sucursalId <= 0)
            throw new ArgumentOutOfRangeException(nameof(sucursalId), "SucursalId debe ser > 0");

        if (string.IsNullOrWhiteSpace(prefijoInterno) || prefijoInterno.Length != 2 || !prefijoInterno.All(char.IsDigit))
            throw new ArgumentException("PrefijoInterno debe ser exactamente 2 dígitos numéricos (ej. '29')", nameof(prefijoInterno));

        if (!prefijoInterno.StartsWith("2"))
            throw new ArgumentException("PrefijoInterno debe empezar con '2' (GS1 circulación restringida 2x)", nameof(prefijoInterno));

        // Obtener siguiente número de secuencia atómico (con lock en BD)
        long secuencia = await getNextSequence();

        // Formato base (12 dígitos sin DV): Prefijo(2) + Sucursal(2) + Secuencia(8) = 12 dígitos
        // Sucursal: 2 dígitos (01-99), Secuencia: 8 dígitos (00000001-99999999)
        // Total 12 dígitos → al agregar DV = 13 dígitos EAN-13
        string base12 = $"{prefijoInterno}{sucursalId:D2}{secuencia:D8}";

        if (base12.Length != 12)
            throw new InvalidOperationException($"Base generada tiene {base12.Length} dígitos, se esperaban 12. Verificar prefijo/sucursal/secuencia.");

        // Calcular dígito verificador GS1 y retornar código completo
        return BarcodeValidator.GenerarConDigitoVerificador(base12);
    }

    public bool EsCodigoInterno(string? code, string prefijoInterno)
    {
        if (string.IsNullOrWhiteSpace(code) || code.Length != 13)
            return false;

        return code.StartsWith(prefijoInterno);
    }
}