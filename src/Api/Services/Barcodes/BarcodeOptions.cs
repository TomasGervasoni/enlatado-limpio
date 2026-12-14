namespace Ecommerce.Api.Services.Barcodes;

/// <summary>
/// Configuración tipada para códigos de barras (sección "Barcodes" en appsettings.json).
/// </summary>
public sealed class BarcodeOptions
{
    public const string SectionName = "Barcodes";

    /// <summary>Prefijo GS1 2x para códigos internos propios (ej. "29"). NO debe chocar con PrefijosBalanza.</summary>
    public string PrefijoInterno { get; init; } = "29";

    /// <summary>Prefijos que identifican códigos de balanza (ej. ["20","21","22","23","24"]).</summary>
    public IReadOnlyList<string> PrefijosBalanza { get; init; } = ["20", "21", "22", "23", "24"];

    /// <summary>Configuración específica para parseo de balanza.</summary>
    public BalanzaConfig Balanza { get; init; } = new();
}

/// <summary>
/// Configuración de formato de balanza (decimales, modo por defecto).
/// Cada sucursal puede sobrescribir vía BD o configuración adicional.
/// </summary>
public sealed class BalanzaConfig
{
    /// <summary>Decimales para interpretar peso (gramos → kg). Default 3.</summary>
    public int DecimalesPeso { get; init; } = 3;

    /// <summary>Decimales para interpretar importe (centavos → pesos). Default 2.</summary>
    public int DecimalesImporte { get; init; } = 2;
}