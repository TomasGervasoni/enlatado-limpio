namespace Ecommerce.Tests.Modulos;

using Ecommerce.Api.Cli;
using Ecommerce.Api.Features.Compartir;
using Ecommerce.Api.Services.Media;
using SkiaSharp;
using Xunit;

public sealed class ImagenesYDatosTests
{
    private static byte[] Png(int w, int h)
    {
        using var bmp = new SKBitmap(w, h);
        bmp.Erase(SKColors.Red);
        using var img = SKImage.FromBitmap(bmp);
        return img.Encode(SKEncodedImageFormat.Png, 100).ToArray();
    }

    [Fact]
    public void ConvertirAWebp_ProducesSmallerWebp_AndResizesBigImages()
    {
        var png = Png(3000, 2000);
        var webp = ImagenService.ConvertirAWebp(png);
        Assert.Equal("RIFF", System.Text.Encoding.ASCII.GetString(webp, 0, 4));
        Assert.Equal("WEBP", System.Text.Encoding.ASCII.GetString(webp, 8, 4));
        using var back = SKBitmap.Decode(webp);
        Assert.Equal(ImagenService.MaxLado, back.Width);
        Assert.True(webp.Length < png.Length);
    }

    [Fact]
    public void ConvertirAWebp_RejectsNonImage() =>
        Assert.Throws<InvalidDataException>(() => ImagenService.ConvertirAWebp([1, 2, 3, 4]));

    [Fact]
    public async Task GuardarProducto_UsesOneFolderPerProduct()
    {
        var root = Path.Combine(Path.GetTempPath(), "media-" + Guid.NewGuid().ToString("N"));
        var url = await ImagenService.GuardarProductoAsync(root, 7, Png(50, 50));
        Assert.Equal("/media/productos/7/principal.webp", url);
        Assert.True(File.Exists(Path.Combine(root, "productos", "7", "principal.webp")));
    }

    [Fact]
    public void LeerFilas_ReadsCsv_AndFindsPhotoByNameOrCode()
    {
        var dir = Path.Combine(Path.GetTempPath(), "imp-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var csv = Path.Combine(dir, "p.csv");
        File.WriteAllText(csv, "codigo,nombre,descripcion,precio,stock,foto\nA1,Remera,Algodon,1500.5,10,remera.jpg\nA2,Gorra,,900,3,\n,sin codigo,,1,1,\n");
        File.WriteAllBytes(Path.Combine(dir, "remera.jpg"), Png(10, 10));
        File.WriteAllBytes(Path.Combine(dir, "A2.png"), Png(10, 10));

        var filas = ImportarDatosCommand.LeerFilas(csv);
        Assert.Equal(2, filas.Count);
        Assert.Equal(1500.5m, filas[0].Precio);
        Assert.EndsWith("remera.jpg", ImportarDatosCommand.BuscarFoto(dir, filas[0]));
        Assert.EndsWith("A2.png", ImportarDatosCommand.BuscarFoto(dir, filas[1]));
    }

    [Fact]
    public void ShareHtml_UsesProductPhotoForOpenGraph_AndEscapesText()
    {
        var html = CompartirModule.Html("https://x.com", 5, "Remera <b>", "Algodón", "/media/productos/5/principal.webp", 1500m);
        Assert.Contains("og:image\" content=\"https://x.com/media/productos/5/principal.webp", html);
        Assert.Contains("Remera &lt;b&gt;", html);
        Assert.Contains("/tienda/#/producto/5", html);
    }

    [Fact]
    public void LeerFilas_UsesMapeoForForeignColumnNames()
    {
        var dir = Path.Combine(Path.GetTempPath(), "map-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var csv = Path.Combine(dir, "export.csv");
        File.WriteAllText(csv, "sku_art,desc_corta,pvp,existencia\nZ9,Taza,250,12\n");
        File.WriteAllText(Path.Combine(dir, "mapeo.json"), "{\"codigo\":\"sku_art\",\"nombre\":\"desc_corta\",\"precio\":\"pvp\",\"stock\":\"existencia\"}");

        var f = ImportarDatosCommand.LeerFilas(csv, ImportarDatosCommand.LeerMapeo(Path.Combine(dir, "mapeo.json"))).Single();
        Assert.Equal(("Z9", "Taza", 250m, 12m), (f.Codigo, f.Nombre, f.Precio, f.Stock));
    }

    [Theory]
    [InlineData("1500", 1500)]
    [InlineData("1500.5", 1500.5)]
    [InlineData("1500,5", 1500.5)]
    [InlineData("1.500,50", 1500.5)]
    [InlineData("$ 250", 250)]
    public void ParseNumero_AcceptsLocalFormats(string texto, double esperado) =>
        Assert.Equal((decimal)esperado, ImportarDatosCommand.ParseNumero(texto));

    [Fact]
    public void LeerFilas_RejectsMissingOrInvalidPrice_InsteadOfZero()
    {
        var dir = Path.Combine(Path.GetTempPath(), "px-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var csv = Path.Combine(dir, "p.csv");
        File.WriteAllText(csv, "codigo,nombre,precio\nA,Ok,100\nB,SinPrecio,\nC,Raro,abc\nD,Negativo,-5\n");
        var rechazadas = new List<string>();
        var filas = ImportarDatosCommand.LeerFilas(csv, null, rechazadas);
        Assert.Single(filas);
        Assert.Equal(3, rechazadas.Count);
    }

    [Fact]
    public void ActualizarExistente_SetsStockFromSheet_NotAddedNorSubtracted()
    {
        var p = new Ecommerce.Domain.Entities.Producto { Codigo = "A", Nombre = "Viejo", StockActual = 10m };
        ImportarDatosCommand.ActualizarExistente(p, new FilaProducto("A", "Nuevo", null, 99m, 3m, null));
        Assert.Equal((3m, "Nuevo", 99m), (p.StockActual, p.Nombre, p.PrecioLista));
    }

    [Fact]
    public void ActualizarExistente_LeavesStockAloneWhenProductHasVariants()
    {
        var p = new Ecommerce.Domain.Entities.Producto { Codigo = "B", Nombre = "X", TieneVariantes = true, StockActual = 0m };
        ImportarDatosCommand.ActualizarExistente(p, new FilaProducto("B", "X", null, 1m, 50m, null));
        Assert.Equal(0m, p.StockActual);
    }

    [Fact]
    public void LeerFilas_ReadsSemicolonCsv()
    {
        var dir = Path.Combine(Path.GetTempPath(), "sc-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var csv = Path.Combine(dir, "p.csv");
        File.WriteAllText(csv, "codigo;nombre;precio;stock\nA;Taza;1.500,50;7\n");
        var f = ImportarDatosCommand.LeerFilas(csv).Single();
        Assert.Equal((1500.5m, 7m), (f.Precio, f.Stock));
    }
}
