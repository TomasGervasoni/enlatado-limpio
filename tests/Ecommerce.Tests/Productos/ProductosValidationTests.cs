using Ecommerce.Api.Features.Productos;
using Xunit;

namespace Ecommerce.Tests.Productos;

public class ProductosValidationTests
{
    [Fact]
    public void RequestsPermitidosPuedenConstruirseConMetadataDeCategoriaYBarras()
    {
        var request = new ProductoRequest("SKU1", "Arroz", 100m, 70m, "Unidad", Categoria: "Almacén", CodigoBarras: "7790001");
        Assert.Equal("Almacén", request.Categoria);
        Assert.Equal("7790001", request.CodigoBarras);
    }

    [Fact]
    public void AjusteDeStockConservaMotivoYCantidad()
    {
        var request = new AjusteStockRequest(4, -2.5m, "Merma");
        Assert.Equal(-2.5m, request.Cantidad);
        Assert.Equal("Merma", request.Motivo);
    }
}
