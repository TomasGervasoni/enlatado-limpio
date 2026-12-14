using Ecommerce.Api.Common;
using Ecommerce.Api.Services.Barcodes;
using Ecommerce.Data;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Ecommerce.Api.Features.Scan;

public sealed class ScanModule : IEndpointModule
{
    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/scan").WithTags("Scan");
        g.MapGet("/{codigo}", Escanear).RequireAuthorization("productos.ver");
        g.MapGet("/etiquetas", ObtenerEtiquetas).RequireAuthorization("productos.ver");
        // Ruta raíz pedida por la tarea: GET /api/v1/etiquetas?varianteIds=1,2&copias=2
        app.MapGet("/api/v1/etiquetas", ObtenerEtiquetas).RequireAuthorization("productos.ver").WithTags("Scan");
    }

    /// <summary>
    /// GET /api/v1/scan/{codigo} - Escaneo único que identifica variante, producto de balanza o desconocido.
    /// Rápido: usa índice por CodigoBarras en Variantes y Atributos en Producto.
    /// </summary>
    private static async Task<Results<Ok<ScanResult>, NotFound<string>>> Escanear(
        string codigo,
        BarcodeService barcodeService,
        ITenantContext tenant,
        CancellationToken ct)
    {
        if (tenant.SucursalId < 1)
            return TypedResults.NotFound("Sucursal inválida");

        if (string.IsNullOrWhiteSpace(codigo) || codigo.Length > 20)
            return TypedResults.NotFound("Código inválido");

        var result = await barcodeService.EscanearAsync(codigo, tenant.SucursalId, ct);

        if (result.Tipo == ScanType.Desconocido)
            return TypedResults.NotFound(result.ErrorMessage ?? "Código no encontrado en esta sucursal");

        return TypedResults.Ok(result);
    }

    /// <summary>
    /// GET /api/v1/etiquetas?varianteIds=1,2,3&copias=2 - Datos para impresión de etiquetas.
    /// Devuelve nombre, talle, color, precio final, código (el front imprime con CSS; no generamos PDF).
    /// </summary>
    private static async Task<Ok<IReadOnlyList<EtiquetaData>>> ObtenerEtiquetas(
        [AsParameters] EtiquetasRequest request,
        BarcodeService barcodeService,
        ITenantContext tenant,
        CancellationToken ct)
    {
        if (tenant.SucursalId < 1)
            return TypedResults.Ok<IReadOnlyList<EtiquetaData>>(Array.Empty<EtiquetaData>());

        // Parsear CSV de varianteIds: "1,2,3" -> [1,2,3]
        var varianteIds = string.IsNullOrWhiteSpace(request.VarianteIds)
            ? Array.Empty<int>()
            : request.VarianteIds.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(s => int.TryParse(s, out var id) ? id : 0)
                .Where(id => id > 0)
                .ToArray();

        if (varianteIds.Length == 0)
            return TypedResults.Ok<IReadOnlyList<EtiquetaData>>(Array.Empty<EtiquetaData>());

        int copias = request.Copias > 0 ? request.Copias : 1;

        var data = await barcodeService.ObtenerDatosEtiquetasAsync(varianteIds, copias, tenant.SucursalId, ct);
        return TypedResults.Ok<IReadOnlyList<EtiquetaData>>(data);
    }
}

/// <summary>
/// Request para endpoint de etiquetas.
/// </summary>
public sealed record EtiquetasRequest(
    [property: FromQuery(Name = "varianteIds")] string? VarianteIds = null, // CSV: "1,2,3"
    [property: FromQuery(Name = "copias")] int Copias = 1
);