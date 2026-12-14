namespace Ecommerce.Domain.Services;

/// <summary>
/// Validador de códigos de barras EAN-13, EAN-8 y UPC-A según estándar GS1.
/// Algoritmo de dígito verificador: https://www.gs1.org/services/how-calculate-check-digit-manually
/// </summary>
public static class BarcodeValidator
{
    /// <summary>
    /// Valida un código EAN-13 (13 dígitos). El último dígito es el dígito verificador.
    /// </summary>
    /// <param name="code">Código de 13 dígitos numéricos</param>
    /// <returns>True si el formato es correcto y el dígito verificador coincide</returns>
    public static bool ValidarEan13(string? code)
    {
        if (string.IsNullOrWhiteSpace(code) || code.Length != 13 || !code.All(char.IsDigit))
            return false;

        return CalcularDigitoVerificadorGs1(code[..12]) == code[12] - '0';
    }

    /// <summary>
    /// Valida un código EAN-8 (8 dígitos). El último dígito es el dígito verificador.
    /// </summary>
    public static bool ValidarEan8(string? code)
    {
        if (string.IsNullOrWhiteSpace(code) || code.Length != 8 || !code.All(char.IsDigit))
            return false;

        return CalcularDigitoVerificadorGs1(code[..7]) == code[7] - '0';
    }

    /// <summary>
    /// Valida un código UPC-A (12 dígitos). El último dígito es el dígito verificador.
    /// </summary>
    public static bool ValidarUpcA(string? code)
    {
        if (string.IsNullOrWhiteSpace(code) || code.Length != 12 || !code.All(char.IsDigit))
            return false;

        return CalcularDigitoVerificadorGs1(code[..11]) == code[11] - '0';
    }

    /// <summary>
    /// Normaliza UPC-A (12 dígitos) a EAN-13 agregando '0' al frente.
    /// Útil para búsquedas unificadas ya que UPC-A es subconjunto de EAN-13.
    /// </summary>
    /// <param name="upcA">Código UPC-A de 12 dígitos</param>
    /// <returns>Código EAN-13 de 13 dígitos (0 + UPC-A) o null si inválido</returns>
    public static string? NormalizarUpcAaEan13(string? upcA)
    {
        if (!ValidarUpcA(upcA))
            return null;

        return "0" + upcA;
    }

    /// <summary>
    /// Calcula el dígito verificador GS1 (algoritmo módulo 10 ponderado).
    /// Pesos alternados 1, 3, 1, 3... desde la derecha (excluyendo el dígito verificador).
    /// Fórmula: (10 - (suma % 10)) % 10
    /// </summary>
    /// <param name="digitsWithoutCheck">Dígitos SIN el dígito verificador (12 para EAN-13, 7 para EAN-8, 11 para UPC-A)</param>
    /// <returns>Dígito verificador calculado (0-9)</returns>
    public static int CalcularDigitoVerificadorGs1(string digitsWithoutCheck)
    {
        if (string.IsNullOrEmpty(digitsWithoutCheck) || !digitsWithoutCheck.All(char.IsDigit))
            throw new ArgumentException("Debe contener solo dígitos numéricos", nameof(digitsWithoutCheck));

        // Pesos alternados 1, 3 desde la DERECHA (posición 1 = peso 3, posición 2 = peso 1, etc.)
        // Equivalente: recorrer de derecha a izquierda, alternando 3, 1, 3, 1...
        int suma = 0;
        bool peso3 = true; // El dígito más a la derecha (posición 1) tiene peso 3

        for (int i = digitsWithoutCheck.Length - 1; i >= 0; i--)
        {
            int digito = digitsWithoutCheck[i] - '0';
            suma += digito * (peso3 ? 3 : 1);
            peso3 = !peso3;
        }

        int digitoVerificador = (10 - (suma % 10)) % 10;
        return digitoVerificador;
    }

    /// <summary>
    /// Genera el código completo con dígito verificador a partir de los dígitos base.
    /// </summary>
    /// <param name="baseDigits">12 dígitos para EAN-13, 7 para EAN-8, 11 para UPC-A</param>
    /// <returns>Código completo con dígito verificador</returns>
    public static string GenerarConDigitoVerificador(string baseDigits)
    {
        int dv = CalcularDigitoVerificadorGs1(baseDigits);
        return baseDigits + dv;
    }

    /// <summary>
    /// Detecta el tipo de código de barras por longitud y prefijo.
    /// </summary>
    public static BarcodeType DetectarTipo(string? code)
    {
        if (string.IsNullOrWhiteSpace(code) || !code.All(char.IsDigit))
            return BarcodeType.Unknown;

        return code.Length switch
        {
            13 => BarcodeType.Ean13,
            12 => BarcodeType.UpcA,
            8 => BarcodeType.Ean8,
            _ => BarcodeType.Unknown
        };
    }

    /// <summary>
    /// Valida cualquier código EAN/UPC conocido.
    /// </summary>
    public static bool Validar(string? code) => DetectarTipo(code) switch
    {
        BarcodeType.Ean13 => ValidarEan13(code),
        BarcodeType.Ean8 => ValidarEan8(code),
        BarcodeType.UpcA => ValidarUpcA(code),
        _ => false
    };
}

/// <summary>
/// Tipo de código de barras detectado.
/// </summary>
public enum BarcodeType
{
    Unknown,
    Ean13,
    Ean8,
    UpcA
}