namespace Ecommerce.Tests.Modulos;

using Ecommerce.Api.Common;
using Ecommerce.Api.Features.Arca;
using Ecommerce.Api.Features.Auth;
using Ecommerce.Api.Features.Compras;
using Microsoft.Extensions.Configuration;
using Xunit;

public sealed class ModulosActivosTests
{
    private static IConfiguration Config(params string[] apagados) =>
        new ConfigurationBuilder().AddInMemoryCollection(
            apagados.Select((m, i) => new KeyValuePair<string, string?>($"Modulos:Desactivados:{i}", m))).Build();

    [Fact]
    public void SinConfig_TodosActivos() =>
        Assert.True(ModulosActivos.EstaActivo(typeof(ArcaModule), Config()));

    [Fact]
    public void ModuloApagado_NoSeRegistra()
    {
        var cfg = Config("Arca");
        Assert.False(ModulosActivos.EstaActivo(typeof(ArcaModule), cfg));
        Assert.True(ModulosActivos.EstaActivo(typeof(ComprasModule), cfg));
    }

    [Fact]
    public void Auth_NoSePuedeApagar() =>
        Assert.True(ModulosActivos.EstaActivo(typeof(AuthModule), Config("Auth")));
}
