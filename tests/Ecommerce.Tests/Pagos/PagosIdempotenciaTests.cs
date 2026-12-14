using System.Text.Json;
using Ecommerce.Api.Common;
using Ecommerce.Api.Services.Pagos;
using Ecommerce.Data;
using Ecommerce.Domain.Entities;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xunit;

namespace Ecommerce.Tests.Pagos;

// Implementación simple de ICurrentSucursal para tests
internal sealed class TestCurrentSucursal : ICurrentSucursal
{
    public int SucursalId { get; }
    public TestCurrentSucursal(int sucursalId) => SucursalId = sucursalId;
}

/// <summary>DbContext de test que ignora propiedades Dictionary (no soportadas por SQLite InMemory).</summary>
internal sealed class TestAppDbContext : AppDbContext
{
    public TestAppDbContext(DbContextOptions<AppDbContext> options) : base(options, new TestCurrentSucursal(1)) { }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        // Ignorar propiedades Dictionary en tests para evitar error de mapeo Dictionary->jsonb
        modelBuilder.Entity<Pago>().Ignore(p => p.Metadatos);
        modelBuilder.Entity<Producto>().Ignore(p => p.Atributos);
        modelBuilder.Entity<Variante>().Ignore(v => v.Atributos);
    }
}

public sealed class PagosIdempotenciaTests
{
    [Fact]
    public async Task Procesador_MercadoPago_ProcesarWebhookAsync_Idempotente_DosLlamadasMismoPayload_RetornaMismoResultado()
    {
        // Arrange: SQLite in-memory con contexto que ignora Metadatos
        var connection = new SqliteConnection("DataSource=:memory:");
        connection.Open();

        var services = new ServiceCollection();
        // Configuración para MercadoPagoProcesador
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["MercadoPago:WebhookBaseUrl"] = "https://test.local/api/v1/pagos/webhook"
            })
            .Build();
        services.AddSingleton<IConfiguration>(config);

        // Factory para crear TestAppDbContext con opciones de AppDbContext
        services.AddScoped(sp =>
        {
            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlite(connection)
                // Provider interno de EF propio por uso (evita ManyServiceProvidersCreatedWarning en el proceso de tests)
                .UseInternalServiceProvider(Integracion.EfTestInternalProviders.Sqlite())
                .Options;
            return new TestAppDbContext(options);
        });
        services.AddScoped<ITenantContext, FakeTenantContext>();
        services.AddScoped<ProcesadorPagoFactory>();
        services.AddScoped<MercadoPagoProcesador>();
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
        services.AddLogging();

        var provider = services.BuildServiceProvider();

        using var scope = provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TestAppDbContext>();
        db.Database.EnsureCreated();

        var factory = scope.ServiceProvider.GetRequiredService<ProcesadorPagoFactory>();
        var procesador = factory.ObtenerProcesador(MedioPago.MercadoPago);

        // Fake MP client que devuelve "approved" al consultar payment ID 999
        FakeHttpMessageHandler.SetPaymentResponse(999, new PaymentResponse(
            Id: 999,
            ExternalReference: "venta-1-mercadopago",
            Status: "approved",
            StatusDetail: "accredited",
            TransactionAmount: 1000,
            CurrencyId: "ARS",
            DateCreated: DateTime.UtcNow.ToString("o"),
            DateApproved: DateTime.UtcNow.ToString("o"),
            PaymentMethodId: "visa",
            PaymentTypeId: "credit_card",
            Description: "Venta #1",
            Metadata: new() { ["preference_id"] = "pref_123" }
        ));

        // Act: Procesar webhook 1ra vez
        var webhookPayload = """{"action": "payment.updated", "data": {"id": 999}}""";

        var resultado1 = await procesador.ProcesarWebhookAsync(webhookPayload, CancellationToken.None);

        // Assert 1ra vez
        Assert.True(resultado1.Exito);
        Assert.Equal(EstadoPago.Aprobado, resultado1.Estado);
        Assert.Equal("venta-1-mercadopago", resultado1.ReferenciaExterna);

        // Act: Procesar webhook 2da vez (mismo payload - reintento de MP)
        var resultado2 = await procesador.ProcesarWebhookAsync(webhookPayload, CancellationToken.None);

        // Assert 2da vez: idempotente en nivel de procesador
        Assert.True(resultado2.Exito);
        Assert.Equal(EstadoPago.Aprobado, resultado2.Estado);
        Assert.Equal("venta-1-mercadopago", resultado2.ReferenciaExterna);

        // Los resultados deben ser idénticos (idempotencia de procesador)
        Assert.Equal(resultado1.Exito, resultado2.Exito);
        Assert.Equal(resultado1.Estado, resultado2.Estado);
        Assert.Equal(resultado1.ReferenciaExterna, resultado2.ReferenciaExterna);
    }
}