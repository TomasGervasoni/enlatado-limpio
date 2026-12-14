using Ecommerce.Domain.Services;
using Xunit;

namespace Ecommerce.Tests.Barcodes;

public sealed class BarcodeValidatorTests
{
    // ==================== EAN-13 ====================

    [Fact]
    public void ValidarEan13_CodigoValido_RetornaTrue()
    {
        // 9780201310054 - ISBN válido (EAN-13)
        // Dígito verificador: 4 (calculado con algoritmo GS1)
        Assert.True(BarcodeValidator.ValidarEan13("9780201310054"));
    }

    [Fact]
    public void ValidarEan13_CodigoConDigitoVerificadorIncorrecto_RetornaFalse()
    {
        // Cambiar último dígito de 4 a 5
        Assert.False(BarcodeValidator.ValidarEan13("9780201310055"));
    }

    [Fact]
    public void ValidarEan13_CodigoMuyCorto_RetornaFalse()
    {
        Assert.False(BarcodeValidator.ValidarEan13("123456789012")); // 12 dígitos
    }

    [Fact]
    public void ValidarEan13_CodigoMuyLargo_RetornaFalse()
    {
        Assert.False(BarcodeValidator.ValidarEan13("12345678901234")); // 14 dígitos
    }

    [Fact]
    public void ValidarEan13_CodigoConLetras_RetornaFalse()
    {
        Assert.False(BarcodeValidator.ValidarEan13("978020131005X"));
    }

    [Fact]
    public void ValidarEan13_NullOVacio_RetornaFalse()
    {
        Assert.False(BarcodeValidator.ValidarEan13(null));
        Assert.False(BarcodeValidator.ValidarEan13(""));
        Assert.False(BarcodeValidator.ValidarEan13("   "));
    }

    // ==================== EAN-8 ====================

    [Fact]
    public void ValidarEan8_CodigoValido_RetornaTrue()
    {
        // 96385074 - EAN-8 válido
        Assert.True(BarcodeValidator.ValidarEan8("96385074"));
    }

    [Fact]
    public void ValidarEan8_CodigoConDigitoVerificadorIncorrecto_RetornaFalse()
    {
        Assert.False(BarcodeValidator.ValidarEan8("96385075"));
    }

    [Fact]
    public void ValidarEan8_NullOVacio_RetornaFalse()
    {
        Assert.False(BarcodeValidator.ValidarEan8(null));
        Assert.False(BarcodeValidator.ValidarEan8(""));
    }

    // ==================== UPC-A ====================

    [Fact]
    public void ValidarUpcA_CodigoValido_RetornaTrue()
    {
        // 012345678905 - UPC-A válido (ejemplo estándar)
        Assert.True(BarcodeValidator.ValidarUpcA("012345678905"));
    }

    [Fact]
    public void ValidarUpcA_CodigoConDigitoVerificadorIncorrecto_RetornaFalse()
    {
        Assert.False(BarcodeValidator.ValidarUpcA("012345678906"));
    }

    [Fact]
    public void ValidarUpcA_NullOVacio_RetornaFalse()
    {
        Assert.False(BarcodeValidator.ValidarUpcA(null));
        Assert.False(BarcodeValidator.ValidarUpcA(""));
    }

    // ==================== Normalización UPC-A → EAN-13 ====================

    [Fact]
    public void NormalizarUpcAaEan13_UpcValido_RetornaEan13ConCeroAlFrente()
    {
        // UPC-A: 012345678905 → EAN-13: 0012345678905
        var ean13 = BarcodeValidator.NormalizarUpcAaEan13("012345678905");
        Assert.Equal("0012345678905", ean13);
        Assert.True(BarcodeValidator.ValidarEan13(ean13));
    }

    [Fact]
    public void NormalizarUpcAaEan13_UpcInvalido_RetornaNull()
    {
        Assert.Null(BarcodeValidator.NormalizarUpcAaEan13("012345678906")); // DV incorrecto
        Assert.Null(BarcodeValidator.NormalizarUpcAaEan13("12345678901")); // 11 dígitos
        Assert.Null(BarcodeValidator.NormalizarUpcAaEan13(null));
    }

    // ==================== Detección de tipo ====================

    [Fact]
    public void DetectarTipo_Ean13_RetornaEan13()
    {
        Assert.Equal(BarcodeType.Ean13, BarcodeValidator.DetectarTipo("9780201310054"));
    }

    [Fact]
    public void DetectarTipo_UpcA_RetornaUpcA()
    {
        Assert.Equal(BarcodeType.UpcA, BarcodeValidator.DetectarTipo("012345678905"));
    }

    [Fact]
    public void DetectarTipo_Ean8_RetornaEan8()
    {
        Assert.Equal(BarcodeType.Ean8, BarcodeValidator.DetectarTipo("96385074"));
    }

    [Fact]
    public void DetectarTipo_Otro_RetornaUnknown()
    {
        Assert.Equal(BarcodeType.Unknown, BarcodeValidator.DetectarTipo("12345678901")); // 11 dígitos
        Assert.Equal(BarcodeType.Unknown, BarcodeValidator.DetectarTipo("12345678901234")); // 14 dígitos
        Assert.Equal(BarcodeType.Unknown, BarcodeValidator.DetectarTipo("abcdefghijklm")); // letras
        Assert.Equal(BarcodeType.Unknown, BarcodeValidator.DetectarTipo(null));
    }

    // ==================== Validar genérico ====================

    [Fact]
    public void Validar_CualquierTipoValido_RetornaTrue()
    {
        Assert.True(BarcodeValidator.Validar("9780201310054")); // EAN-13
        Assert.True(BarcodeValidator.Validar("96385074"));       // EAN-8
        Assert.True(BarcodeValidator.Validar("012345678905"));   // UPC-A
    }

    [Fact]
    public void Validar_CualquierTipoInvalido_RetornaFalse()
    {
        Assert.False(BarcodeValidator.Validar("9780201310055")); // EAN-13 DV mal
        Assert.False(BarcodeValidator.Validar("012345678906"));  // UPC-A DV mal
        Assert.False(BarcodeValidator.Validar("12345678901"));   // Longitud inválida
    }

    // ==================== Cálculo dígito verificador GS1 ====================

    [Fact]
    public void CalcularDigitoVerificadorGs1_Ean13Base12_RetornaDigitoCorrecto()
    {
        // 978020131005 (12 dígitos base) → DV = 4
        Assert.Equal(4, BarcodeValidator.CalcularDigitoVerificadorGs1("978020131005"));
    }

    [Fact]
    public void CalcularDigitoVerificadorGs1_UpcABase11_RetornaDigitoCorrecto()
    {
        // 01234567890 (11 dígitos base) → DV = 5
        Assert.Equal(5, BarcodeValidator.CalcularDigitoVerificadorGs1("01234567890"));
    }

    [Fact]
    public void CalcularDigitoVerificadorGs1_Ean8Base7_RetornaDigitoCorrecto()
    {
        // 9638507 (7 dígitos base) → DV = 4
        Assert.Equal(4, BarcodeValidator.CalcularDigitoVerificadorGs1("9638507"));
    }

    [Fact]
    public void GenerarConDigitoVerificador_CreaCodigoCompleto()
    {
        var ean13 = BarcodeValidator.GenerarConDigitoVerificador("978020131005");
        Assert.Equal("9780201310054", ean13);
        Assert.True(BarcodeValidator.ValidarEan13(ean13));
    }
}