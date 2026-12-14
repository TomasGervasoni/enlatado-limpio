using Ecommerce.Api.Services.Barcodes;
using Ecommerce.Domain.Services;
using Xunit;

namespace Ecommerce.Tests.Barcodes;

public sealed class BarcodeServiceTests
{
    private readonly BarcodeOptions _options = new()
    {
        PrefijoInterno = "29",
        PrefijosBalanza = ["20", "21", "22", "23", "24"],
        Balanza = new BalanzaConfig { DecimalesPeso = 3, DecimalesImporte = 2 }
    };

    // Tests puros usando la lógica estática de BarcodeValidator (no requieren BD ni mocks)

    // ==================== Validaciones básicas (delega a BarcodeValidator) ====================

    [Fact]
    public void Validar_Ean13Valido_RetornaTrue()
    {
        Assert.True(BarcodeValidator.Validar("9780201310054"));
    }

    [Fact]
    public void Validar_UpcAValido_RetornaTrue()
    {
        Assert.True(BarcodeValidator.Validar("012345678905"));
    }

    [Fact]
    public void Validar_CodigoInvalido_RetornaFalse()
    {
        // 12 dígitos con DV incorrecto para UPC-A
        Assert.False(BarcodeValidator.Validar("123456789019")); // DV incorrecto (debería ser 5)
        Assert.False(BarcodeValidator.Validar("9780201310055")); // EAN-13 DV incorrecto
    }

    [Fact]
    public void NormalizarUpcAaEan13_UpcValido_RetornaEan13()
    {
        var result = BarcodeValidator.NormalizarUpcAaEan13("012345678905");
        Assert.Equal("0012345678905", result);
    }

    [Fact]
    public void DetectarTipo_VariosCodigos_RetornaTipoCorrecto()
    {
        Assert.Equal(BarcodeType.Ean13, BarcodeValidator.DetectarTipo("9780201310054"));
        Assert.Equal(BarcodeType.UpcA, BarcodeValidator.DetectarTipo("012345678905"));
        Assert.Equal(BarcodeType.Ean8, BarcodeValidator.DetectarTipo("96385074"));
        Assert.Equal(BarcodeType.Unknown, BarcodeValidator.DetectarTipo("12345678901"));
    }

    // ==================== Detección código interno (lógica simple) ====================

    [Fact]
    public void EsCodigoInterno_ConPrefijo29_RetornaTrue()
    {
        var generator = new InternalBarcodeGenerator();
        Assert.True(generator.EsCodigoInterno("2901000000015", "29"));
    }

    [Fact]
    public void EsCodigoInterno_SinPrefijo29_RetornaFalse()
    {
        var generator = new InternalBarcodeGenerator();
        Assert.False(generator.EsCodigoInterno("7890123456789", "29"));
        Assert.False(generator.EsCodigoInterno("2001000000015", "29")); // Prefijo balanza
        Assert.False(generator.EsCodigoInterno(null, "29"));
    }

    // ==================== Detección código balanza ====================

    [Fact]
    public void EsCodigoBalanza_ConPrefijoBalanza_RetornaTrue()
    {
        var parser = new ScaleBarcodeParser();
        var prefijos = new[] { "20", "21", "22", "23", "24" };
        // Códigos válidos con DV correcto calculado con el algoritmo GS1 (pesos 3,1 desde la derecha):
        // "201234501250" -> suma 41 -> DV=9 -> "2012345012509"
        // "211234501250" -> suma 44 -> DV=6 -> "2112345012506"
        // "241234501250" -> suma 53 -> DV=7 -> "2412345012507"
        Assert.True(parser.EsCodigoBalanza("2012345012509", prefijos)); // Prefijo "20"
        Assert.True(parser.EsCodigoBalanza("2112345012506", prefijos)); // Prefijo "21"
        Assert.True(parser.EsCodigoBalanza("2412345012507", prefijos)); // Prefijo "24"
    }

    [Fact]
    public void EsCodigoBalanza_SinPrefijoBalanza_RetornaFalse()
    {
        var parser = new ScaleBarcodeParser();
        var prefijos = new[] { "20", "21", "22", "23", "24" };
        Assert.False(parser.EsCodigoBalanza("7890123456789", prefijos));
        Assert.False(parser.EsCodigoBalanza("2901000000015", prefijos)); // Prefijo interno
        Assert.False(parser.EsCodigoBalanza(null, prefijos));
    }
}