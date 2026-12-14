using Ecommerce.Api.Features.Caja;
using Xunit;

namespace Ecommerce.Tests.Caja;

public class CajaValidationTests
{
    [Fact]
    public void CajaRequestRequiereNombre()
    {
        var request = new CajaRequest("Caja Principal");
        Assert.Equal("Caja Principal", request.Nombre);
    }

    [Fact]
    public void ArqueoAbrirRequestRequiereEfectivoInicial()
    {
        var request = new ArqueoAbrirRequest(50000m, "Apertura mañana");
        Assert.Equal(50000m, request.EfectivoInicial);
        Assert.Equal("Apertura mañana", request.Observaciones);
    }

    [Fact]
    public void ArqueoCerrarRequestRequiereEfectivoFinal()
    {
        var request = new ArqueoCerrarRequest(52350m, "Cierre con diferencia");
        Assert.Equal(52350m, request.EfectivoFinal);
        Assert.Equal("Cierre con diferencia", request.Observaciones);
    }

    [Fact]
    public void MovimientoCajaRequestValidaTipos()
    {
        var entrada = new MovimientoCajaRequest("Entrada", "Efectivo", 1000m, "Reposición cambio");
        var salida = new MovimientoCajaRequest("Salida", "Transferencia", 5000m, "Pago proveedor");
        var ajuste = new MovimientoCajaRequest("Ajuste", null, 50m, "Diferencia redondeo");

        Assert.Equal("Entrada", entrada.Tipo);
        Assert.Equal("Efectivo", entrada.MedioPago);
        Assert.Equal("Salida", salida.Tipo);
        Assert.Equal("Transferencia", salida.MedioPago);
        Assert.Equal("Ajuste", ajuste.Tipo);
        Assert.Null(ajuste.MedioPago);
    }
}