using Ecommerce.Domain.Entities;

namespace Ecommerce.Domain.Services;

/// <summary>
/// Resultado del parseo de un código de balanza.
/// </summary>
public sealed record ScaleBarcodeParseResult(
    bool IsValid,
    string? CodigoBarras,
    int? Plu,
    decimal? CantidadKg,      // Modo PESO: cantidad en kg (ej. 1.250 kg)
    decimal? Importe,         // Modo PRECIO: importe total (ej. 125.50)
    string? ErrorMessage
);

/// <summary>
/// Configuración de formato de balanza por sucursal.
/// Cada balanza puede armar el código distinto; esta config define cómo parsearlo.
/// </summary>
public sealed class ScaleBarcodeFormat
{
    /// <summary>Prefijo que identifica códigos de balanza (ej. "2", "20", "21"...). Por defecto "2".</summary>
    public string PrefijoBalanza { get; init; } = "2";

    /// <summary>Longitud del PLU (código de producto en la balanza). Típico: 4 o 5 dígitos.</summary>
    public int PluLength { get; init; } = 5;

    /// <summary>Longitud del campo valor (peso en gramos o importe en centavos). Típico: 5 dígitos.</summary>
    public int ValorLength { get; init; } = 5;

    /// <summary>Modo de la balanza: PESO (devuelve cantidad en kg) o PRECIO (devuelve importe).</summary>
    public ScaleMode Modo { get; init; } = ScaleMode.Peso;

    /// <summary>Decimales para interpretar el campo valor como peso (gramos → kg). Default 3 (granos).</summary>
    public int DecimalesPeso { get; init; } = 3;

    /// <summary>Decimales para interpretar el campo valor como importe (centavos → pesos). Default 2.</summary>
    public int DecimalesImporte { get; init; } = 2;

    /// <summary>Valida que la configuración sea consistente (prefijo + PLU + valor + 1 DV = 13 dígitos).</summary>
    public void Validar()
    {
        int totalSinDv = PrefijoBalanza.Length + PluLength + ValorLength;
        if (totalSinDv != 12)
            throw new InvalidOperationException($"Formato balanza inválido: Prefijo({PrefijoBalanza.Length}) + PLU({PluLength}) + Valor({ValorLength}) = {totalSinDv} dígitos, se requieren 12 (sin DV) para EAN-13.");
    }
}

/// <summary>
/// Modo de operación de la balanza.
/// </summary>
public enum ScaleMode
{
    /// <summary>Balanza emite código con PESO en gramos (ej. 01250 = 1.250 kg).</summary>
    Peso,
    /// <summary>Balanza emite código con IMPORTE en centavos (ej. 01250 = $12.50).</summary>
    Precio
}

/// <summary>
/// Parser de códigos de balanza (EAN-13 que empiezan con prefijo de balanza).
/// Formato típico Argentina: 2 + PLU (4-5 dígitos) + Peso/Importe (5 dígitos) + DV.
/// </summary>
public interface IScaleBarcodeParser
{
    /// <summary>
    /// Parsea un código de barras de balanza según el formato configurado.
    /// </summary>
    /// <param name="codigo">Código de 13 dígitos</param>
    /// <param name="format">Formato de balanza para esta sucursal</param>
    /// <returns>Resultado con PLU, cantidad/importe y si es válido</returns>
    ScaleBarcodeParseResult Parsear(string? codigo, ScaleBarcodeFormat format);

    /// <summary>
    /// Verifica si un código pertenece a una balanza (empieza con algún prefijo de balanza configurado).
    /// </summary>
    bool EsCodigoBalanza(string? codigo, IReadOnlyList<string> prefijosBalanza);
}

/// <summary>
/// Implementación del parser de códigos de balanza.
/// </summary>
public sealed class ScaleBarcodeParser : IScaleBarcodeParser
{
    public ScaleBarcodeParseResult Parsear(string? codigo, ScaleBarcodeFormat format)
    {
        format.Validar();

        if (string.IsNullOrWhiteSpace(codigo) || codigo.Length != 13 || !codigo.All(char.IsDigit))
            return new ScaleBarcodeParseResult(false, codigo, null, null, null, "Código debe tener 13 dígitos numéricos");

        // Validar dígito verificador GS1
        if (!BarcodeValidator.ValidarEan13(codigo))
            return new ScaleBarcodeParseResult(false, codigo, null, null, null, "Dígito verificador inválido");

        // Validar prefijo de balanza
        if (!codigo.StartsWith(format.PrefijoBalanza))
            return new ScaleBarcodeParseResult(false, codigo, null, null, null, $"Código no empieza con prefijo de balanza '{format.PrefijoBalanza}'");

        // Extraer PLU (después del prefijo)
        int prefijoLen = format.PrefijoBalanza.Length;
        string pluStr = codigo.Substring(prefijoLen, format.PluLength);

        if (!int.TryParse(pluStr, out int plu))
            return new ScaleBarcodeParseResult(false, codigo, null, null, null, "PLU inválido");

        // Extraer campo valor (peso o importe)
        int valorStart = prefijoLen + format.PluLength;
        string valorStr = codigo.Substring(valorStart, format.ValorLength);

        if (!long.TryParse(valorStr, out long valorRaw))
            return new ScaleBarcodeParseResult(false, codigo, plu, null, null, "Campo valor inválido");

        // Interpretar según modo
        if (format.Modo == ScaleMode.Peso)
        {
            // Valor en gramos → convertir a kg con decimales configurados
            // Ej: valorRaw=1250, DecimalesPeso=3 → 1.250 kg
            decimal divisor = (decimal)Math.Pow(10, format.DecimalesPeso);
            decimal cantidadKg = valorRaw / divisor;
            return new ScaleBarcodeParseResult(true, codigo, plu, cantidadKg, null, null);
        }
        else
        {
            // Valor en centavos → convertir a pesos con decimales configurados
            // Ej: valorRaw=1250, DecimalesImporte=2 → 12.50
            decimal divisor = (decimal)Math.Pow(10, format.DecimalesImporte);
            decimal importe = valorRaw / divisor;
            return new ScaleBarcodeParseResult(true, codigo, plu, null, importe, null);
        }
    }

    public bool EsCodigoBalanza(string? codigo, IReadOnlyList<string> prefijosBalanza)
    {
        if (string.IsNullOrWhiteSpace(codigo) || codigo.Length != 13 || !codigo.All(char.IsDigit))
            return false;

        // Verificar dígito verificador básico
        if (!BarcodeValidator.ValidarEan13(codigo))
            return false;

        // Verificar si empieza con algún prefijo de balanza
        return prefijosBalanza.Any(p => codigo.StartsWith(p));
    }
}