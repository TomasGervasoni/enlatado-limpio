using Ecommerce.Api.Services.Notificaciones;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Ecommerce.Api.Services.Notificaciones;

/// <summary>
/// Registro de servicios de notificaciones Web Push (p7e).
/// </summary>
public static class NotificationServiceRegistration
{
    public static IServiceCollection AddNotificationServices(this IServiceCollection services, IConfiguration configuration)
    {
        // Opciones VAPID con validación al inicio
        services.Configure<VapidOptions>(configuration.GetSection(VapidOptions.SectionName));
        services.AddSingleton<IValidateOptions<VapidOptions>, VapidOptionsValidator>();

        // Cola de notificaciones (singleton: compartida por toda la app)
        services.AddSingleton<NotificationQueue>();

        // Cliente HTTP para WebPushSender
        services.AddHttpClient<WebPushSender>();

        // Servicios de notificaciones
        services.AddScoped<WebPushSender>();
        services.AddScoped<NotificationService>();

        // BackgroundService para procesar la cola
        services.AddHostedService<NotificationBackgroundService>();

        return services;
    }
}