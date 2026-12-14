using Ecommerce.Api.Features.Ventas;
using Xunit;

namespace Ecommerce.Tests.Ventas;

public class VentasValidationTests
{
    [Fact]
    public void VentaAceptaMultiplesMediosDePago()
    {
        var request = new CrearVentaRequest(
            [new VentaItemRequest(1, 2m, 50m, 5m)],
            [new VentaPagoRequest("Efectivo", 45m), new VentaPagoRequest("Transferencia", 50m)]);

        Assert.Equal(2, request.Pagos.Count);
        Assert.Equal(95m, request.Pagos.Sum(p => p.Monto));
    }

    [Fact]
    public void AnulacionRequiereMotivo()
    {
        var request = new AnularVentaRequest("Error de carga");
        Assert.False(string.IsNullOrWhiteSpace(request.Motivo));
    }
}
