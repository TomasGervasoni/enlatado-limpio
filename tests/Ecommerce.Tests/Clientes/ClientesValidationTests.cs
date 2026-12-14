using Ecommerce.Api.Features.Clientes;
using Xunit;

namespace Ecommerce.Tests.Clientes;

public class ClientesValidationTests
{
    [Fact]
    public void ClienteRequestPermiteCamposObligatoriosYOpcionales()
    {
        var request = new ClienteRequest(
            Documento: "12345678",
            Nombre: "Juan Pérez",
            Email: "juan@test.com",
            Telefono: "1155554444",
            Direccion: "Calle 123",
            FechaNacimiento: new DateOnly(1990, 5, 15));

        Assert.Equal("12345678", request.Documento);
        Assert.Equal("Juan Pérez", request.Nombre);
        Assert.Equal("juan@test.com", request.Email);
        Assert.Equal("1155554444", request.Telefono);
        Assert.Equal("Calle 123", request.Direccion);
        Assert.Equal(new DateOnly(1990, 5, 15), request.FechaNacimiento);
    }

    [Fact]
    public void ClienteRequestPermiteSoloNombreObligatorio()
    {
        var request = new ClienteRequest(
            Documento: null,
            Nombre: "Cliente Genérico",
            Email: null,
            Telefono: null,
            Direccion: null,
            FechaNacimiento: null);

        Assert.Null(request.Documento);
        Assert.Equal("Cliente Genérico", request.Nombre);
        Assert.Null(request.Email);
    }

    [Fact]
    public void CtaCteMovimientoRequestValidaTiposYMonto()
    {
        var debito = new CtaCteMovimientoRequest("Debito", 1500.50m, "Venta a cuenta");
        var credito = new CtaCteMovimientoRequest("Credito", 500m, "Pago parcial");

        Assert.Equal("Debito", debito.Tipo);
        Assert.Equal(1500.50m, debito.Monto);
        Assert.Equal("Credito", credito.Tipo);
        Assert.Equal(500m, credito.Monto);
    }
}