using Ecommerce.Domain.Services;
using Xunit;

namespace Ecommerce.Tests.Barcodes;

public sealed class ScaleBarcodeParserTests
{
    private readonly ScaleBarcodeParser _parser = new();

    // ==================== Formato típico Argentina: 20 + PLU(5) + Valor(5) + DV = 13 ====================
    // Prefijo de 2 dígitos (ej. "20") + PLU(5) + Valor(5) = 12 dígitos sin DV → EAN-13

    private static ScaleBarcodeFormat FormatoArgentinaPeso =>
        new()
        {
            PrefijoBalanza = "20",
            PluLength = 5,
            ValorLength = 5,
            Modo = ScaleMode.Peso,
            DecimalesPeso = 3,    // gramos → kg (3 decimales)
            DecimalesImporte = 2  // centavos → pesos (2 decimales)
        };

    private static ScaleBarcodeFormat FormatoArgentinaPrecio =>
        new()
        {
            PrefijoBalanza = "20",
            PluLength = 5,
            ValorLength = 5,
            Modo = ScaleMode.Precio,
            DecimalesPeso = 3,
            DecimalesImporte = 2
        };

    // ---- MODO PESO ----

    [Fact]
    public void Parsear_ModoPeso_Plu12345_Peso1250g_Retorna1_250Kg()
    {
        // Construir código válido: "20" + "12345" + "01250" + DV
        // Base 12 dígitos: "201234501250"
        // Calcular DV para "201234501250":
        // Pesos desde derecha: 0×3 + 5×1 + 2×3 + 1×1 + 0×3 + 5×1 + 4×3 + 3×1 + 2×3 + 1×1 + 0×3 + 2×1
        // = 0 + 5 + 6 + 1 + 0 + 5 + 12 + 3 + 6 + 1 + 0 + 2 = 41
        // DV = (10 - 41%10) % 10 = (10 - 1) % 10 = 9
        string codigo = "2012345012509";

        var result = _parser.Parsear(codigo, FormatoArgentinaPeso);

        Assert.True(result.IsValid);
        Assert.Equal(12345, result.Plu);
        Assert.Equal(1.250m, result.CantidadKg); // 1250 gramos = 1.250 kg (3 decimales)
        Assert.Null(result.Importe);
    }

    [Fact]
    public void Parsear_ModoPeso_Plu1_Peso1000g_Retorna1Kg()
    {
        // PLU = 1 (guardado como "00001"), Peso = 1000g = 1.000 kg
        // Base: "20" + "00001" + "01000" = "200000101000"
        // DV (pesos 3,1 desde la derecha): 0(3)+0(1)+0(3)+1(1)+0(3)+1(1)+0(3)+0(1)+0(3)+0(1)+0(3)+2(1) = 4
        // DV = (10 - 4) % 10 = 6
        string codigo = "2000001010006";

        var result = _parser.Parsear(codigo, FormatoArgentinaPeso);

        Assert.True(result.IsValid);
        Assert.Equal(1, result.Plu);
        Assert.Equal(1.000m, result.CantidadKg);
    }

    [Fact]
    public void Parsear_ModoPeso_PesoMaximo99999g_Retorna99_999Kg()
    {
        // Peso = 99999 gramos = 99.999 kg
        // Base: "20" + "99999" + "99999" = "209999999999"
        // DV: desde derecha: 9(3) 9(1) 9(3) 9(1) 9(3) 9(1) 9(3) 9(1) 9(3) 9(1) 0(3) 2(1)
        // = 27+9+27+9+27+9+27+9+27+9+0+2 = 182
        // DV = (10 - 182%10) % 10 = (10 - 2) % 10 = 8
        string codigo = "2099999999998";

        var result = _parser.Parsear(codigo, FormatoArgentinaPeso);

        Assert.True(result.IsValid);
        Assert.Equal(99999, result.Plu);
        Assert.Equal(99.999m, result.CantidadKg);
    }

    // ---- MODO PRECIO ----

    [Fact]
    public void Parsear_ModoPrecio_Plu12345_Importe1250cent_Retorna12_50()
    {
        // Importe = 1250 centavos = $12.50
        // Base: "20" + "12345" + "01250" = "201234501250"
        // DV = 9 (mismo cálculo que peso)
        string codigo = "2012345012509";

        var result = _parser.Parsear(codigo, FormatoArgentinaPrecio);

        Assert.True(result.IsValid);
        Assert.Equal(12345, result.Plu);
        Assert.Equal(12.50m, result.Importe); // 1250 centavos = $12.50 (2 decimales)
        Assert.Null(result.CantidadKg);
    }

    [Fact]
    public void Parsear_ModoPrecio_ImporteMaximo99999cent_Retorna999_99()
    {
        // Importe = 99999 centavos = $999.99
        // Base: "20" + "99999" + "99999" = "209999999999"
        // DV = 8
        string codigo = "2099999999998";

        var result = _parser.Parsear(codigo, FormatoArgentinaPrecio);

        Assert.True(result.IsValid);
        Assert.Equal(99999, result.Plu);
        Assert.Equal(999.99m, result.Importe);
    }

    // ---- Validaciones ----

    [Fact]
    public void Parsear_CodigoInvalidoLongitud_RetornaError()
    {
        var result = _parser.Parsear("123456789012", FormatoArgentinaPeso); // 12 dígitos
        Assert.False(result.IsValid);
        Assert.Contains("13 dígitos", result.ErrorMessage);
    }

    [Fact]
    public void Parsear_CodigoConLetras_RetornaError()
    {
        var result = _parser.Parsear("20123450125X", FormatoArgentinaPeso);
        Assert.False(result.IsValid);
        Assert.Contains("13 dígitos", result.ErrorMessage);
    }

    [Fact]
    public void Parsear_DigitoVerificadorIncorrecto_RetornaError()
    {
        // DV incorrecto (8 en lugar de 9)
        var result = _parser.Parsear("2012345012508", FormatoArgentinaPeso);
        Assert.False(result.IsValid);
        Assert.Contains("Dígito verificador", result.ErrorMessage);
    }

    [Fact]
    public void Parsear_PrefijoIncorrecto_RetornaError()
    {
        // Prefijo "30" en lugar de "20" - DV calculado para "301234501250" = 8
        var result = _parser.Parsear("3012345012508", FormatoArgentinaPeso);
        Assert.False(result.IsValid);
        Assert.Contains("prefijo de balanza", result.ErrorMessage);
    }

    [Fact]
    public void Parsear_FormatoInvalidoConfiguracion_LanzaExcepcion()
    {
        var formatoInvalido = new ScaleBarcodeFormat
        {
            PrefijoBalanza = "2",
            PluLength = 5,
            ValorLength = 5,
            Modo = ScaleMode.Peso
            // Total sin DV = 1+5+5 = 11, debería ser 12
        };

        var ex = Assert.Throws<InvalidOperationException>(() =>
            _parser.Parsear("212345012505", formatoInvalido));

        Assert.Contains("12 (sin DV)", ex.Message);
    }

    // ---- EsCodigoBalanza ----

    [Fact]
    public void EsCodigoBalanza_CodigoConPrefijoBalanza_RetornaTrue()
    {
        var prefijos = new[] { "20", "21", "22", "23", "24" };
        // Código válido con DV correcto: "2012345012509"
        Assert.True(_parser.EsCodigoBalanza("2012345012509", prefijos)); // empieza con "20"
    }

    [Fact]
    public void EsCodigoBalanza_CodigoSinPrefijoBalanza_RetornaFalse()
    {
        var prefijos = new[] { "20", "21", "22", "23", "24" };
        Assert.False(_parser.EsCodigoBalanza("7890123456789", prefijos)); // EAN-13 normal
        Assert.False(_parser.EsCodigoBalanza("2901000000015", prefijos));  // Prefijo interno 29
    }

    [Fact]
    public void EsCodigoBalanza_CodigoInvalido_RetornaFalse()
    {
        var prefijos = new[] { "20", "21", "22", "23", "24" };
        Assert.False(_parser.EsCodigoBalanza("123456789012", prefijos)); // 12 dígitos
        Assert.False(_parser.EsCodigoBalanza(null, prefijos));
    }
}