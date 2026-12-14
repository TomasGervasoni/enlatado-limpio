using Ecommerce.Api.Services.Barcodes;
using Ecommerce.Domain.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Ecommerce.Api.Services.Barcodes;

/// <summary>
/// Registro de servicios de códigos de barras en DI.
/// </summary>
public static class BarcodeServiceRegistration
{
    public static IServiceCollection AddBarcodeServices(this IServiceCollection services, IConfiguration configuration)
    {
        // Configuración tipada
        services.Configure<BarcodeOptions>(configuration.GetSection(BarcodeOptions.SectionName));
        services.AddSingleton(sp => sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<BarcodeOptions>>().Value);

        // Servicios de dominio
        services.AddScoped<IInternalBarcodeGenerator, InternalBarcodeGenerator>();
        services.AddScoped<IScaleBarcodeParser, ScaleBarcodeParser>();

        // Servicio principal de aplicación
        services.AddScoped<BarcodeService>();

        return services;
    }
}