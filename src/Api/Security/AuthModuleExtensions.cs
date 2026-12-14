using System.Threading.RateLimiting;
using Ecommerce.Api.Common;
using Ecommerce.Data;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;

namespace Ecommerce.Api.Security;

public static class AuthModuleExtensions
{
    public static IServiceCollection AddAuthModule(this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        services.AddSingleton<PasswordHasher>();
        services.AddSingleton<JwtTokenService>();
        services.AddScoped<Ecommerce.Api.Features.Auth.AuthOperations>();
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme).Configure<JwtTokenService>((options, jwt) =>
        {
            options.TokenValidationParameters = jwt.ValidationParameters();
            options.MapInboundClaims = false;
        });
        services.AddPermissionPolicies();
        services.AddRateLimiter(options => options.AddPolicy("auth-login", context => RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 5, Window = TimeSpan.FromMinutes(1), QueueLimit = 0,
            AutoReplenishment = true, QueueProcessingOrder = QueueProcessingOrder.OldestFirst
        })));
        return services;
    }

    public static WebApplication UseAuthModule(this WebApplication app)
    {
        app.UseRateLimiter();
        app.UseAuthentication();
        app.UseAuthorization();
        app.UseMiddleware<TenantMiddleware>();
        return app;
    }
}
