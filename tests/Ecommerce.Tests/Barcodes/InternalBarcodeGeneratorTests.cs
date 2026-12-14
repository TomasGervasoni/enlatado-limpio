using Ecommerce.Domain.Services;
using Xunit;

namespace Ecommerce.Tests.Barcodes;

public sealed class InternalBarcodeGeneratorTests
{
    private readonly InternalBarcodeGenerator _generator = new();

    [Fact]
    public async Task GenerarSiguienteAsync_ConSecuencia1_GeneraCodigoValidoEan13()
    {
        // Prefijo "29", Sucursal 1, Secuencia 1
        // Base: "29" + "01" + "00000001" = "290100000001" (12 dígitos)
        // Calcular DV para "290100000001"
        // Pesos desde derecha: 1×3 + 0×1 + 0×3 + 0×1 + 0×3 + 0×1 + 0×3 + 0×1 + 1×3 + 0×1 + 9×3 + 2×1
        // = 3 + 0 + 0 + 0 + 0 + 0 + 0 + 0 + 3 + 0 + 27 + 2 = 35
        // DV = (10 - (35 % 10)) % 10 = (10 - 5) % 10 = 5
        // Código final: "2901000000015"

        string codigo = await _generator.GenerarSiguienteAsync(1, "29", () => Task.FromResult(1L));

        Assert.Equal(13, codigo.Length);
        Assert.True(BarcodeValidator.ValidarEan13(codigo));
        Assert.StartsWith("29", codigo);
        Assert.Equal("2901000000015", codigo);
    }

    [Fact]
    public async Task GenerarSiguienteAsync_ConSecuencia123_GeneraCodigoValido()
    {
        // Base: "29" + "01" + "00000123" = "290100000123"
        // DV calculado
        string codigo = await _generator.GenerarSiguienteAsync(1, "29", () => Task.FromResult(123L));

        Assert.Equal(13, codigo.Length);
        Assert.True(BarcodeValidator.ValidarEan13(codigo));
        Assert.StartsWith("290100000123", codigo);
    }

    [Fact]
    public async Task GenerarSiguienteAsync_SucursalDistinta_GeneraCodigoConSucursalCorrecta()
    {
        // Sucursal 5
        string codigo = await _generator.GenerarSiguienteAsync(5, "29", () => Task.FromResult(1L));

        Assert.Equal(13, codigo.Length);
        Assert.True(BarcodeValidator.ValidarEan13(codigo));
        // Prefijo 29 + Sucursal 05
        Assert.StartsWith("2905", codigo);
    }

    [Fact]
    public async Task GenerarSiguienteAsync_PrefijoDistinto_GeneraCodigoConPrefijoCorrecto()
    {
        // Prefijo "28" (todavía empieza con 2, GS1 restricción)
        string codigo = await _generator.GenerarSiguienteAsync(1, "28", () => Task.FromResult(1L));

        Assert.Equal(13, codigo.Length);
        Assert.True(BarcodeValidator.ValidarEan13(codigo));
        Assert.StartsWith("28", codigo);
    }

    [Fact]
    public async Task GenerarSiguienteAsync_PrefijoNoEmpiezaCon2_LanzaExcepcion()
    {
        var ex = await Assert.ThrowsAsync<ArgumentException>(() => _generator.GenerarSiguienteAsync(1, "30", () => Task.FromResult(1L)));

        Assert.Contains("debe empezar con '2'", ex.Message);
    }

    [Fact]
    public async Task GenerarSiguienteAsync_PrefijoNoEs2Digitos_LanzaExcepcion()
    {
        var ex = await Assert.ThrowsAsync<ArgumentException>(() => _generator.GenerarSiguienteAsync(1, "2", () => Task.FromResult(1L)));

        Assert.Contains("exactamente 2 dígitos", ex.Message);
    }

    [Fact]
    public async Task GenerarSiguienteAsync_SucursalInvalida_LanzaExcepcion()
    {
        var ex = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => _generator.GenerarSiguienteAsync(0, "29", () => Task.FromResult(1L)));

        Assert.Equal("sucursalId", ex.ParamName);
    }

    [Fact]
    public void EsCodigoInterno_CodigoConPrefijoInterno_RetornaTrue()
    {
        Assert.True(_generator.EsCodigoInterno("2901000000015", "29"));
    }

    [Fact]
    public void EsCodigoInterno_CodigoSinPrefijoInterno_RetornaFalse()
    {
        Assert.False(_generator.EsCodigoInterno("7890123456789", "29")); // EAN-13 normal
        Assert.False(_generator.EsCodigoInterno("2001000000015", "29"));  // Prefijo balanza 20
        Assert.False(_generator.EsCodigoInterno(null, "29"));
        Assert.False(_generator.EsCodigoInterno("", "29"));
        Assert.False(_generator.EsCodigoInterno("2901", "29")); // Muy corto
    }
}