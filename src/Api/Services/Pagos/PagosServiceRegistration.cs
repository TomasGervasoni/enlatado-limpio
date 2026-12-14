using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Ecommerce.Api.Services.Pagos;

/// <summary>Registro de servicios del módulo Pagos (DI, HttpClient, Options).</summary>
public static class PagosServiceRegistration
{
    /// <summary>
    /// Registra todos los servicios necesarios para el módulo Pagos.
    /// Incluye: Options, HttpClient tipado para MP, Procesadores (Strategy), Factory.
    /// </summary>
    public static IServiceCollection AddPagosServices(this IServiceCollection services, IConfiguration configuration)
    {
        // Options
        services.Configure<MercadoPagoOptions>(configuration.GetSection(MercadoPagoOptions.SectionName));
        services.AddOptions<MercadoPagoOptions>()
            .Validate(o => o.IsValid, "MercadoPago: AccessToken y WebhookSecret son requeridos.")
            .ValidateOnStart(); // Falla en startup si faltan (en dev se puede relajar)

        // HttpClient tipado para MercadoPago
        services.AddHttpClient<IMercadoPagoClient, MercadoPagoClient>(client =>
        {
            client.Timeout = TimeSpan.FromSeconds(30);
            client.DefaultRequestHeaders.UserAgent.ParseAdd("EcommerceEnlatado/1.0");
        });

        // Procesadores (Strategy pattern)
        services.AddScoped<MercadoPagoProcesador>();
        services.AddScoped<ToqueProcesador>();
        services.AddScoped<TransferenciaProcesador>();
        services.AddScoped<EfectivoProcesador>();

        // Validador de firma de los webhooks de MercadoPago (antes no estaba registrado → 500 en el webhook)
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<MercadoPagoWebhookValidator>();

        // Factory para seleccionar procesador en runtime
        services.AddScoped<ProcesadorPagoFactory>();

        return services;
    }
}