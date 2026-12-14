using Ecommerce.Api.Common;

namespace Ecommerce.Api.Security;

public sealed class TenantMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, ITenantContext tenant)
    {
        // ITenantContext toma sucursal_id del principal autenticado; el override queda limitado al entorno dev.
        if (context.User.Identity?.IsAuthenticated != true && context.RequestServices.GetRequiredService<IHostEnvironment>().IsDevelopment()
            && int.TryParse(context.Request.Headers["X-Sucursal-Id"], out var id) && id > 0)
            context.Items["dev_sucursal_id"] = id;
        await next(context);
    }
}
