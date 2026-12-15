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
        // Sucursal de la tienda pública: los visitantes anónimos no traen token, así que la tienda sale de
        // Sitio:SucursalPublicaId (default 1). Solo para pedidos/catálogo y páginas de compartir; nunca para el panel.
        else if (context.User.Identity?.IsAuthenticated != true && EsRutaPublica(context.Request.Path)
            && int.TryParse(context.RequestServices.GetRequiredService<IConfiguration>()["Sitio:SucursalPublicaId"] ?? "1", out var publica) && publica > 0)
            context.Items["dev_sucursal_id"] = publica;
        await next(context);
    }

    public static bool EsRutaPublica(PathString path) =>
        path.StartsWithSegments("/api/v1/pedidos") || path.StartsWithSegments("/compartir/producto");
}
