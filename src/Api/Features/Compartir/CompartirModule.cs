namespace Ecommerce.Api.Features.Compartir;

using System.Net;
using Ecommerce.Api.Common;
using Ecommerce.Data;
using Microsoft.EntityFrameworkCore;

/// <summary>Página pública para compartir un producto: Open Graph con la foto del producto y redirección a la tienda.</summary>
public sealed class CompartirModule : IEndpointModule
{
    public static void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/compartir/producto/{id:int}", Producto).AllowAnonymous();
    }

    private static async Task<IResult> Producto(int id, HttpContext ctx, AppDbContext db, ITenantContext tenant, IConfiguration config, CancellationToken ct)
    {
        var sucursalId = tenant.SucursalId < 1 ? 1 : tenant.SucursalId; // igual que el catálogo público
        var p = await db.Productos.Where(x => x.Id == id && x.SucursalId == sucursalId && x.Activo)
            .Select(x => new { x.Id, x.Nombre, x.Descripcion, x.ImagenUrl, x.PrecioLista }).FirstOrDefaultAsync(ct);
        if (p is null) return Results.NotFound();

        // Sitio:UrlBase fija el dominio real y evita armar URLs con el header Host que manda el visitante.
        var baseUrl = config["Sitio:UrlBase"]?.TrimEnd('/') is { Length: > 0 } fija ? fija : $"{ctx.Request.Scheme}://{ctx.Request.Host}";
        return Results.Content(Html(baseUrl, p.Id, p.Nombre, p.Descripcion, p.ImagenUrl, p.PrecioLista), "text/html; charset=utf-8");
    }

    public static string Html(string baseUrl, int id, string nombre, string? descripcion, string? imagenUrl, decimal precio)
    {
        string E(string? s) => WebUtility.HtmlEncode(s ?? "");
        var desc = string.IsNullOrWhiteSpace(descripcion) ? $"{nombre} a ${precio:N0}. Comprá online." : descripcion!;
        if (desc.Length > 155) desc = desc[..155];
        var imagen = string.IsNullOrWhiteSpace(imagenUrl) ? $"{baseUrl}/shared/assets/og-image.png"
            : imagenUrl!.StartsWith("https://") || imagenUrl.StartsWith("http://") ? imagenUrl : baseUrl + imagenUrl;
        var destino = $"{baseUrl}/tienda/#/producto/{id}";
        return $"""
            <!DOCTYPE html><html lang="es-AR"><head><meta charset="UTF-8">
            <title>{E(nombre)}</title>
            <meta name="description" content="{E(desc)}">
            <meta property="og:type" content="product">
            <meta property="og:title" content="{E(nombre)}">
            <meta property="og:description" content="{E(desc)}">
            <meta property="og:image" content="{E(imagen)}">
            <meta property="og:url" content="{E(baseUrl)}/compartir/producto/{id}">
            <meta name="twitter:card" content="summary_large_image">
            <meta http-equiv="refresh" content="0; url={E(destino)}">
            <link rel="canonical" href="{E(destino)}"></head>
            <body><p><a href="{E(destino)}">Ver {E(nombre)} en la tienda</a></p></body></html>
            """;
    }
}
