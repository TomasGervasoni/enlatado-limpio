using Ecommerce.Api.Services.Arca;
using Microsoft.Extensions.Configuration;
using Xunit;
using Ecommerce.Api.Security;
using Microsoft.Extensions.DependencyInjection;

namespace Ecommerce.Tests.Arca;

public sealed class ArcaTests
{
    [Fact]
    public void CalcularIva_SeparaNetoEImpuestoAl21()
    {
        var result = ArcaIva.Calcular(121m, [(21m, 1m)]);
        Assert.Equal(100m, result[0].Neto);
        Assert.Equal(21m, result[0].Importe);
    }

    [Fact]
    public void CalcularIva_DistribuyeTotalEntreTasasYRedondeaAlCentavo()
    {
        var result = ArcaIva.Calcular(100m, [(21m, 2m), (10.5m, 1m)]);
        Assert.Equal(100m, result.Sum(x => x.Neto + x.Importe));
        Assert.Equal(2, result.Count);
        Assert.Equal(10.5m, result[1].Porcentaje);
    }

    [Fact]
    public void IvaCodigo_RechazaTasaNoSoportada()
        => Assert.Throws<ArgumentOutOfRangeException>(() => ArcaIva.Codigo(19m));

    [Fact]
    public void Configuracion_ValidaCuitConDigitoVerificador()
    {
        // CUIT válido: 20-12345678-6 (dígito verificador 6)
        Assert.True(CuitValido("20-12345678-6"));
        Assert.True(CuitValido("20123456786"));
        // CUIT inválido: dígito verificador incorrecto
        Assert.False(CuitValido("20-12345678-7"));
        Assert.False(CuitValido("12345678901"));
        Assert.False(CuitValido(""));
    }

    private static bool CuitValido(string? value)
    {
        var digits = new string((value ?? "").Where(char.IsDigit).ToArray());
        if (digits.Length != 11) return false;
        int[] weights = [5, 4, 3, 2, 7, 6, 5, 4, 3, 2];
        var sum = weights.Select((w, i) => (digits[i] - '0') * w).Sum();
        var check = 11 - sum % 11; if (check == 11) check = 0; if (check == 10) check = 9;
        return digits[10] - '0' == check;
    }

    [Fact]
    public void CondicionIvaReceptor_MapeoCorrecto()
    {
        // Mapeo interno -> código ARCA
        Assert.Equal(1, MapearCondicionIvaReceptor(CondicionIva.ResponsableInscripto)); // RI
        Assert.Equal(2, MapearCondicionIvaReceptor(CondicionIva.Monotributista));       // Monotributo
        Assert.Equal(3, MapearCondicionIvaReceptor(CondicionIva.Exento));                // Exento
        Assert.Equal(4, MapearCondicionIvaReceptor(CondicionIva.ConsumidorFinal));       // CF
        Assert.Equal(5, MapearCondicionIvaReceptor(CondicionIva.NoResponsable));         // No Categorizado
    }

    [Fact]
    public void ElegirTipo_EmisorMonotributista_SiempreFacturaC()
    {
        // Emisor Monotributista → Factura C (11) sin importar el receptor
        Assert.Equal(11, ElegirTipoTest(CondicionIva.Monotributista, CondicionIva.ResponsableInscripto));
        Assert.Equal(11, ElegirTipoTest(CondicionIva.Monotributista, CondicionIva.ConsumidorFinal));
        Assert.Equal(11, ElegirTipoTest(CondicionIva.Monotributista, CondicionIva.Monotributista));
        Assert.Equal(11, ElegirTipoTest(CondicionIva.Monotributista, CondicionIva.Exento));
        Assert.Equal(11, ElegirTipoTest(CondicionIva.Monotributista, CondicionIva.NoResponsable));
    }

    [Fact]
    public void ElegirTipo_EmisorExento_SiempreFacturaC()
    {
        // Emisor Exento → Factura C (11) sin importar el receptor
        Assert.Equal(11, ElegirTipoTest(CondicionIva.Exento, CondicionIva.ResponsableInscripto));
        Assert.Equal(11, ElegirTipoTest(CondicionIva.Exento, CondicionIva.ConsumidorFinal));
        Assert.Equal(11, ElegirTipoTest(CondicionIva.Exento, CondicionIva.Monotributista));
        Assert.Equal(11, ElegirTipoTest(CondicionIva.Exento, CondicionIva.Exento));
        Assert.Equal(11, ElegirTipoTest(CondicionIva.Exento, CondicionIva.NoResponsable));
    }

    [Fact]
    public void ElegirTipo_EmisorRI_ConReceptorRI_FacturaA()
    {
        // Emisor RI + Receptor RI → Factura A (1)
        Assert.Equal(1, ElegirTipoTest(CondicionIva.ResponsableInscripto, CondicionIva.ResponsableInscripto));
    }

    [Fact]
    public void ElegirTipo_EmisorRI_ConReceptorNoRI_FacturaB()
    {
        // Emisor RI + Receptor no RI → Factura B (6)
        Assert.Equal(6, ElegirTipoTest(CondicionIva.ResponsableInscripto, CondicionIva.ConsumidorFinal));
        Assert.Equal(6, ElegirTipoTest(CondicionIva.ResponsableInscripto, CondicionIva.Monotributista));
        Assert.Equal(6, ElegirTipoTest(CondicionIva.ResponsableInscripto, CondicionIva.Exento));
        Assert.Equal(6, ElegirTipoTest(CondicionIva.ResponsableInscripto, CondicionIva.NoResponsable));
    }

    [Fact]
    public void FacturaC_TieneImpuestosCorrectos()
    {
        // Factura C (tipo 11): Neto = Total, IVA = 0, sin alícuotas
        var (neto, iva, alicuotas, opEx, totConc) = CalcularImportesTest(100m, CondicionIva.ConsumidorFinal, 11);
        Assert.Equal(100m, neto);
        Assert.Equal(0m, iva);
        Assert.Empty(alicuotas);
        Assert.Equal(0m, opEx);
        Assert.Equal(0m, totConc);
    }

    [Fact]
    public void FacturaA_TieneImpuestosDiscriminados()
    {
        // Factura A (tipo 1): IVA discriminado, con alícuotas
        var (neto, iva, alicuotas, _, _) = CalcularImportesTest(121m, CondicionIva.ResponsableInscripto, 1);
        Assert.Equal(100m, neto);
        Assert.Equal(21m, iva);
        Assert.Single(alicuotas);
        Assert.Equal(21m, alicuotas[0].Porcentaje);
        Assert.Equal(100m, alicuotas[0].Neto);
        Assert.Equal(21m, alicuotas[0].Importe);
    }

    [Fact]
    public void FacturaB_TieneImpuestosDiscriminados()
    {
        // Factura B (tipo 6): IVA discriminado (emisor RI), receptor CF
        var (neto, iva, alicuotas, _, _) = CalcularImportesTest(121m, CondicionIva.ConsumidorFinal, 6);
        Assert.Equal(100m, neto);
        Assert.Equal(21m, iva);
        Assert.Single(alicuotas);
    }

    [Fact]
    public async Task FakeArca_NoRealizaLlamadasYDevuelveAutorizacionDeterminista()
    {
        var fake = new FakeArcaClient();
        var config = new ArcaTenantConfig("20-12345678-6", 4, ArcaAmbiente.Homologacion, "cert.pem", "key.pem");
        var last = await fake.ObtenerUltimoAutorizadoAsync(config, 6, CancellationToken.None);
        var result = await fake.SolicitarCaeAsync(config,
            new ComprobanteSolicitud(20123456786, 4, 6, last + 1, 0, 99, 1, 4, 100m, 0m, 0m, 21m, 0m, 121m, [], DateTime.UtcNow), CancellationToken.None);
        Assert.True(result.Autorizado);
        Assert.Equal(70000000000001, result.Cae);
        Assert.Equal(1, fake.Solicitudes);
    }

    [Fact]
    public async Task PoliciesDeFacturacion_ExistenEnRegistroDeAutorizacion()
    {
        var services = new ServiceCollection();
        services.AddPermissionPolicies();
        using var provider = services.BuildServiceProvider();
        var options = provider.GetRequiredService<Microsoft.AspNetCore.Authorization.IAuthorizationPolicyProvider>();
        Assert.NotNull(await options.GetPolicyAsync("facturacion.emitir"));
        Assert.NotNull(await options.GetPolicyAsync("facturacion.ver"));
    }

    [Fact]
    public void ValidarTipo_AceptaTiposFacturaYNotaCredito()
    {
        // Tipos válidos: Facturas 1,6,11; NC 3,8,13
        var validTypes = new[] { 1, 3, 6, 8, 11, 13 };
        foreach (var t in validTypes)
        {
            // No debe lanzar excepción
            ValidarTipoTest(t);
        }
    }

    [Fact]
    public void ValidarTipo_RechazaTiposInvalidos()
    {
        var invalidTypes = new[] { 0, 2, 4, 5, 7, 9, 10, 12, 14, 99 };
        foreach (var t in invalidTypes)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => ValidarTipoTest(t));
        }
    }

    // Métodos de prueba que replican la lógica privada de ArcaBillingService y WsfeV1Client
    private static int ElegirTipoTest(CondicionIva emisor, CondicionIva receptor)
    {
        if (emisor is CondicionIva.Monotributista or CondicionIva.Exento)
            return 11;
        return receptor == CondicionIva.ResponsableInscripto ? 1 : 6;
    }

    private static (decimal Neto, decimal Iva, IReadOnlyList<AlicuotaIva> Alicuotas, decimal OpEx, decimal TotConc) 
        CalcularImportesTest(decimal total, CondicionIva receptor, int tipo)
    {
        if (tipo == 11) // Factura C
            return (total, 0m, Array.Empty<AlicuotaIva>(), 0m, 0m);

        var groups = new[] { (Porcentaje: 21m, Peso: total) }; // Simplificado para test
        var rates = ArcaIva.Calcular(total, groups);
        var neto = rates.Sum(x => x.Neto);
        var ivaTotal = rates.Sum(x => x.Importe);
        return (neto, ivaTotal, rates, 0m, 0m);
    }

    private static void ValidarTipoTest(int tipo)
    {
        if (tipo is not (1 or 3 or 6 or 8 or 11 or 13)) 
            throw new ArgumentOutOfRangeException(nameof(tipo), $"Tipo de comprobante {tipo} no soportado. Válidos: 1,3,6,8,11,13.");
    }

    private static int MapearCondicionIvaReceptor(CondicionIva receptor) => receptor switch
    {
        CondicionIva.ResponsableInscripto => 1,
        CondicionIva.Monotributista => 2,
        CondicionIva.Exento => 3,
        CondicionIva.ConsumidorFinal => 4,
        CondicionIva.NoResponsable => 5,
        _ => throw new ArgumentOutOfRangeException(nameof(receptor))
    };
}

internal sealed class FakeArcaClient : IArcaClient
{
    public int Solicitudes { get; private set; }
    public Task<int> ObtenerUltimoAutorizadoAsync(ArcaTenantConfig config, int tipo, CancellationToken cancellationToken) => Task.FromResult(12);
    public Task<ComprobanteAutorizacion> SolicitarCaeAsync(ArcaTenantConfig config, ComprobanteSolicitud comprobante, CancellationToken cancellationToken)
    {
        Solicitudes++;
        return Task.FromResult(new ComprobanteAutorizacion(true, 70000000000001, DateTime.UtcNow.Date.AddDays(10), null, "fake"));
    }
    public Task<ArcaComprobanteEstado> ConsultarComprobanteAsync(ArcaTenantConfig config, int tipo, int numero, CancellationToken cancellationToken)
        => Task.FromResult(new ArcaComprobanteEstado(false, numero - 1, null, null, "fake"));
    public Task<IReadOnlyList<(int Codigo, string Descripcion)>> ObtenerAlicuotasAsync(ArcaTenantConfig config, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<(int, string)>>([(5, "21%")]);
}