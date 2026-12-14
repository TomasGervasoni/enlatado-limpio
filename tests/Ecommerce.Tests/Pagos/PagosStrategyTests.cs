using Ecommerce.Api.Services.Pagos;
using Ecommerce.Domain.Entities;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xunit;

namespace Ecommerce.Tests.Pagos;

public sealed class PagosStrategyTests
{
    private readonly IServiceProvider _provider;

    public PagosStrategyTests()
    {
        var services = new ServiceCollection();
        services.AddScoped<MercadoPagoProcesador>();
        services.AddScoped<ToqueProcesador>();
        services.AddScoped<TransferenciaProcesador>();
        services.AddScoped<EfectivoProcesador>();
        services.AddScoped<ProcesadorPagoFactory>();

        // Mock IConfiguration para TransferenciaProcesador y MercadoPagoProcesador
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["MercadoPago:WebhookBaseUrl"] = "https://test.local/api/v1/pagos/webhook"
            })
            .Build();
        services.AddSingleton<IConfiguration>(config);

        // Logging
        services.AddLogging();

        // IMercadoPagoClient y dependencias para MercadoPagoProcesador
        services.AddScoped<IMercadoPagoClient, MercadoPagoClient>(sp =>
        {
            var httpClient = new HttpClient(new FakeHttpMessageHandler()) { BaseAddress = new Uri("https://api.mercadopago.com/") };
            var options = Options.Create(new MercadoPagoOptions { AccessToken = "TEST", WebhookSecret = "secret", BaseUrl = "https://api.mercadopago.com" });
            var logger = sp.GetRequiredService<ILogger<MercadoPagoClient>>();
            return new MercadoPagoClient(httpClient, options, logger);
        });
        services.AddScoped<MercadoPagoWebhookValidator>(sp =>
        {
            var options = Options.Create(new MercadoPagoOptions { AccessToken = "TEST", WebhookSecret = "test_webhook_secret_12345678901234567890", BaseUrl = "https://api.mercadopago.com" });
            var timeProvider = new ManualTimeProvider();
            timeProvider.SetUtcNow(DateTimeOffset.UtcNow);
            return new MercadoPagoWebhookValidator(options, timeProvider, sp.GetRequiredService<ILogger<MercadoPagoWebhookValidator>>());
        });

        _provider = services.BuildServiceProvider();
    }

    [Fact]
    public void Factory_ObtenerProcesador_MercadoPago_RetornaMercadoPagoProcesador()
    {
        using var scope = _provider.CreateScope();
        var factory = scope.ServiceProvider.GetRequiredService<ProcesadorPagoFactory>();

        var procesador = factory.ObtenerProcesador(MedioPago.MercadoPago);

        Assert.NotNull(procesador);
        Assert.IsType<MercadoPagoProcesador>(procesador);
        Assert.Equal(MedioPago.MercadoPago, procesador.Medio);
    }

    [Fact]
    public void Factory_ObtenerProcesador_Toque_RetornaToqueProcesador()
    {
        using var scope = _provider.CreateScope();
        var factory = scope.ServiceProvider.GetRequiredService<ProcesadorPagoFactory>();

        var procesador = factory.ObtenerProcesador(MedioPago.Toque);

        Assert.NotNull(procesador);
        Assert.IsType<ToqueProcesador>(procesador);
        Assert.Equal(MedioPago.Toque, procesador.Medio);
    }

    [Fact]
    public void Factory_ObtenerProcesador_Transferencia_RetornaTransferenciaProcesador()
    {
        using var scope = _provider.CreateScope();
        var factory = scope.ServiceProvider.GetRequiredService<ProcesadorPagoFactory>();

        var procesador = factory.ObtenerProcesador(MedioPago.Transferencia);

        Assert.NotNull(procesador);
        Assert.IsType<TransferenciaProcesador>(procesador);
        Assert.Equal(MedioPago.Transferencia, procesador.Medio);
    }

    [Fact]
    public void Factory_ObtenerProcesador_Efectivo_RetornaEfectivoProcesador()
    {
        using var scope = _provider.CreateScope();
        var factory = scope.ServiceProvider.GetRequiredService<ProcesadorPagoFactory>();

        var procesador = factory.ObtenerProcesador(MedioPago.Efectivo);

        Assert.NotNull(procesador);
        Assert.IsType<EfectivoProcesador>(procesador);
        Assert.Equal(MedioPago.Efectivo, procesador.Medio);
    }

    [Fact]
    public void Factory_ObtenerProcesador_MedioNoSoportado_LanzaNotSupportedException()
    {
        using var scope = _provider.CreateScope();
        var factory = scope.ServiceProvider.GetRequiredService<ProcesadorPagoFactory>();

        Assert.Throws<NotSupportedException>(() => factory.ObtenerProcesador(MedioPago.TarjetaDebito));
        Assert.Throws<NotSupportedException>(() => factory.ObtenerProcesador(MedioPago.TarjetaCredito));
        Assert.Throws<NotSupportedException>(() => factory.ObtenerProcesador(MedioPago.Cheque));
        Assert.Throws<NotSupportedException>(() => factory.ObtenerProcesador(MedioPago.CuentaCorriente));
    }

    [Fact]
    public void Factory_TryObtenerProcesador_MedioNoSoportado_RetornaNull()
    {
        using var scope = _provider.CreateScope();
        var factory = scope.ServiceProvider.GetRequiredService<ProcesadorPagoFactory>();

        var procesador = factory.TryObtenerProcesador(MedioPago.TarjetaDebito);

        Assert.Null(procesador);
    }

    [Fact]
    public async Task EfectivoProcesador_CrearPagoAsync_ApruebaInmediatamente()
    {
        using var scope = _provider.CreateScope();
        var factory = scope.ServiceProvider.GetRequiredService<ProcesadorPagoFactory>();
        var procesador = factory.ObtenerProcesador(MedioPago.Efectivo);

        var contexto = new ContextoPago(
            VentaId: 1,
            SucursalId: 1,
            Monto: 5000,
            Descripcion: "Venta efectivo",
            ExternalReference: "efectivo-1"
        );

        var resultado = await procesador.CrearPagoAsync(contexto);

        Assert.True(resultado.Exito);
        Assert.Equal(EstadoPago.Aprobado, resultado.Estado);
        Assert.NotNull(resultado.ReferenciaExterna);
    }

    [Fact]
    public async Task ToqueProcesador_CrearPagoAsync_DevuelveNotSupported()
    {
        using var scope = _provider.CreateScope();
        var factory = scope.ServiceProvider.GetRequiredService<ProcesadorPagoFactory>();
        var procesador = factory.ObtenerProcesador(MedioPago.Toque);

        var contexto = new ContextoPago(
            VentaId: 1,
            SucursalId: 1,
            Monto: 5000,
            Descripcion: "Venta toque"
        );

        var resultado = await procesador.CrearPagoAsync(contexto);

        Assert.False(resultado.Exito);
        Assert.Equal(EstadoPago.Rechazado, resultado.Estado);
        Assert.Contains("no implementado", resultado.Error!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task TransferenciaProcesador_CrearPagoAsync_DevuelvePendienteConDatosBancarios()
    {
        using var scope = _provider.CreateScope();
        var factory = scope.ServiceProvider.GetRequiredService<ProcesadorPagoFactory>();
        var procesador = factory.ObtenerProcesador(MedioPago.Transferencia);

        var contexto = new ContextoPago(
            VentaId: 1,
            SucursalId: 1,
            Monto: 5000,
            Descripcion: "Venta transferencia"
        );

        var resultado = await procesador.CrearPagoAsync(contexto);

        Assert.True(resultado.Exito);
        Assert.Equal(EstadoPago.Pendiente, resultado.Estado);
        Assert.NotNull(resultado.QrData);
        Assert.NotNull(resultado.QrImageBase64);
        Assert.NotNull(resultado.Metadatos);
        Assert.Contains("cbu", resultado.Metadatos!.Keys);
        Assert.Contains("alias", resultado.Metadatos.Keys);
    }
}