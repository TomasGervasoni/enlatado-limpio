namespace Ecommerce.Api.Services.Media;

using SkiaSharp;

/// <summary>Convierte fotos a WebP liviano y las guarda en una carpeta por producto (media/productos/{id}/).</summary>
public static class ImagenService
{
    public const int MaxLado = 1600;
    public const int Calidad = 80;

    public static byte[] ConvertirAWebp(byte[] original)
    {
        SKBitmap? decodificada;
        try { decodificada = SKBitmap.Decode(original); }
        catch (ArgumentException) { decodificada = null; } // Skia no reconoce el formato
        using var bitmap = decodificada ?? throw new InvalidDataException("El archivo no es una imagen válida.");
        var escala = Math.Min(1f, (float)MaxLado / Math.Max(bitmap.Width, bitmap.Height));
        using var final = escala < 1f
            ? bitmap.Resize(new SKImageInfo(Math.Max(1, (int)(bitmap.Width * escala)), Math.Max(1, (int)(bitmap.Height * escala))), SKSamplingOptions.Default)
            : bitmap.Copy();
        using var image = SKImage.FromBitmap(final);
        using var data = image.Encode(SKEncodedImageFormat.Webp, Calidad);
        return data.ToArray();
    }

    /// <summary>Guarda la foto principal del producto y devuelve la URL pública (/media/productos/{id}/principal.webp).</summary>
    public static async Task<string> GuardarProductoAsync(string mediaRoot, int productoId, byte[] original, CancellationToken ct = default)
    {
        var webp = ConvertirAWebp(original);
        var dir = Path.Combine(mediaRoot, "productos", productoId.ToString());
        Directory.CreateDirectory(dir);
        var destino = Path.Combine(dir, "principal.webp");
        var temporal = Path.Combine(dir, $"principal.{Guid.NewGuid():N}.tmp");
        try
        {
            await File.WriteAllBytesAsync(temporal, webp, ct);
            File.Move(temporal, destino, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporal)) File.Delete(temporal);
        }
        return $"/media/productos/{productoId}/principal.webp";
    }

    public static string RutaMedia(IConfiguration config, string contentRoot) =>
        config["Media:Ruta"] is { Length: > 0 } r ? r : Path.Combine(contentRoot, "media");
}
