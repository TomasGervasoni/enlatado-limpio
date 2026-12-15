namespace Ecommerce.Tests.Modulos;

using Ecommerce.Api.Features.Seo;
using Xunit;

public sealed class SeoModuleTests
{
    [Fact]
    public void Robots_BlocksPrivateAreas_AndPointsToSitemap()
    {
        var r = SeoModule.Robots("https://x.com");
        Assert.Contains("Disallow: /api/", r);
        Assert.Contains("Disallow: /tienda/checkout", r);
        Assert.DoesNotContain("Disallow: /dueno/", r); // el noindex de esas páginas tiene que poder leerse
        Assert.Contains("Sitemap: https://x.com/sitemap.xml", r);
    }

    [Fact]
    public void Sitemap_ListsPublicUrls() =>
        Assert.Contains("<loc>https://x.com/tienda/</loc>", SeoModule.Sitemap("https://x.com"));

    [Theory]
    [InlineData("index.html", "og:image")]
    public void TiendaHtml_HasSeoTags(string file, string tag)
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "src", "Web", "tienda", file)))
        {
            dir = Path.GetDirectoryName(dir);
        }

        var html = File.ReadAllText(Path.Combine(dir!, "src", "Web", "tienda", file));
        Assert.Contains(tag, html);
        Assert.Contains("og:title", html);
        Assert.Contains("<meta name=\"description\"", html);
    }
}
