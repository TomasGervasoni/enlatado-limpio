namespace Ecommerce.Api.Features.Seo;

using System.Text;
using Ecommerce.Api.Common;

/// <summary>robots.txt, sitemap.xml y archivo de verificación de Google Search Console (config SearchConsole:ArchivoVerificacion).</summary>
public sealed class SeoModule : IEndpointModule
{
    public static void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/robots.txt", (HttpContext ctx) => Results.Text(Robots(Base(ctx)), "text/plain; charset=utf-8")).AllowAnonymous();
        app.MapGet("/sitemap.xml", (HttpContext ctx) => Results.Text(Sitemap(Base(ctx)), "application/xml; charset=utf-8")).AllowAnonymous();

        var archivo = app.ServiceProvider.GetRequiredService<IConfiguration>()["SearchConsole:ArchivoVerificacion"];
        if (!string.IsNullOrWhiteSpace(archivo) && archivo.StartsWith("google") && archivo.EndsWith(".html") && !archivo.Contains('/'))
        {
            app.MapGet("/" + archivo, () => Results.Text("google-site-verification: " + archivo, "text/html")).AllowAnonymous();
        }
    }

    private static string Base(HttpContext ctx) => $"{ctx.Request.Scheme}://{ctx.Request.Host}";

    public static string Robots(string baseUrl) =>
        "User-agent: *\nAllow: /\nDisallow: /api/\nDisallow: /caja/\nDisallow: /dueno/\nDisallow: /tienda/carrito\nDisallow: /tienda/checkout\n\n" +
        $"Sitemap: {baseUrl}/sitemap.xml\n";

    public static string Sitemap(string baseUrl)
    {
        var sb = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<urlset xmlns=\"http://www.sitemaps.org/schemas/sitemap/0.9\">\n");
        foreach (var path in new[] { "/", "/tienda/" })
        {
            sb.Append("  <url><loc>").Append(baseUrl).Append(path).Append("</loc></url>\n");
        }

        return sb.Append("</urlset>\n").ToString();
    }
}
