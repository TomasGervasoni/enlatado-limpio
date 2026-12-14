using Ecommerce.Api.Features.Compras;
using Xunit;

namespace Ecommerce.Tests.Compras;

public class ComprasValidationTests
{
    [Theory]
    [InlineData("20123456786", true)]
    [InlineData("20-12345678-6", true)]
    [InlineData("20123456789", false)]
    [InlineData("123", false)]
    public void Cuit_usa_digito_verificador(string cuit, bool esperado) => Assert.Equal(esperado, ComprasModule.ValidCuit(cuit));
}
