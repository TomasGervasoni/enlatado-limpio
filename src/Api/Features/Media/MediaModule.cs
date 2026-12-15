namespace Ecommerce.Api.Features.Media;

using Ecommerce.Api.Common;
using Ecommerce.Api.Services.Media;
using Ecommerce.Data;
using Microsoft.EntityFrameworkCore;

/// <summary>Subida de la foto de un producto desde el panel: se convierte sola a WebP.</summary>
public sealed class MediaModule : IEndpointModule
{
    private const long MaxBytes = 10 * 1024 * 1024;

    public static void Map(IEndpointRouteBuilder app)
    {
        app.MapPost("/api/v1/productos/{id:int}/imagen", Subir)
            .RequireAuthorization("productos.editar")
            .DisableAntiforgery();
    }

    private static async Task<IResult> Subir(int id, IFormFile? archivo, AppDbContext db, ITenantContext tenant,
        IConfiguration config, IWebHostEnvironment env, CancellationToken ct)
    {
        if (archivo is null || archivo.Length == 0) return ApiProblemDetails.Validation("Elegí una foto.");
        if (archivo.Length > MaxBytes) return ApiProblemDetails.Validation("La foto pesa más de 10 MB.");

        var p = await db.Productos.FirstOrDefaultAsync(x => x.Id == id && x.SucursalId == tenant.SucursalId, ct);
        if (p is null) return Results.NotFound();

        using var ms = new MemoryStream();
        await archivo.CopyToAsync(ms, ct);
        try
        {
            p.ImagenUrl = await ImagenService.GuardarProductoAsync(ImagenService.RutaMedia(config, env.ContentRootPath), id, ms.ToArray(), ct);
        }
        catch (InvalidDataException ex)
        {
            return ApiProblemDetails.Validation(ex.Message);
        }

        await db.SaveChangesAsync(ct);
        return Results.Ok(new { imagenUrl = p.ImagenUrl });
    }
}
