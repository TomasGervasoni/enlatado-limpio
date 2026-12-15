using System.Globalization;
using Ecommerce.Api.Services.Media;
using Ecommerce.Data;
using Ecommerce.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using MiniExcelLibs;

namespace Ecommerce.Api.Cli;

public sealed record FilaProducto(string Codigo, string Nombre, string? Descripcion, decimal Precio, decimal Stock, string? Foto);

/// <summary>
/// Carga los productos del cliente desde una planilla Excel (.xlsx) o CSV + una carpeta de fotos.
/// Uso: dotnet Api.dll importar-datos
/// Variables: IMPORT_PLANILLA (ruta), IMPORT_FOTOS (carpeta, opcional), IMPORT_SUCURSAL_ID.
/// Si el cliente tiene otra base: exportar a CSV y completar mapeo.json (IMPORT_MAPEO, o junto a la planilla). Columnas: codigo, nombre, descripcion, precio, stock, foto (nombre del archivo; si falta se busca "codigo.*").
/// Idempotente: si el código ya existe, se actualiza nombre/precio/foto y NO se toca el stock.
/// </summary>
public static class ImportarDatosCommand
{
    public static readonly string[] Campos = ["codigo", "nombre", "descripcion", "precio", "stock", "foto"];

    /// <summary>mapeo.json: {"codigo":"sku_art","nombre":"desc_corta",...} = campo del enlatado -> columna de la planilla o export de la base del cliente.</summary>
    public static Dictionary<string, string> LeerMapeo(string? ruta)
    {
        if (string.IsNullOrWhiteSpace(ruta) || !File.Exists(ruta)) return new();
        var m = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(ruta)) ?? new();
        return m.ToDictionary(kv => kv.Key.Trim().ToLowerInvariant(), kv => kv.Value.Trim());
    }

    public static List<FilaProducto> LeerFilas(string planilla, Dictionary<string, string>? mapeo = null)
    {
        mapeo ??= new();
        var filas = new List<FilaProducto>();
        foreach (IDictionary<string, object?> row in MiniExcel.Query(planilla, useHeaderRow: true).Cast<IDictionary<string, object?>>())
        {
            string? Get(string k) { var col = mapeo.TryGetValue(k, out var c) ? c : k; return row.FirstOrDefault(kv => string.Equals(kv.Key.Trim(), col, StringComparison.OrdinalIgnoreCase)).Value?.ToString()?.Trim(); }
            decimal Num(string k) => decimal.TryParse(Get(k)?.Replace(',', '.'), NumberStyles.Any, CultureInfo.InvariantCulture, out var d) ? d : 0m;
            var codigo = Get("codigo");
            var nombre = Get("nombre");
            if (string.IsNullOrWhiteSpace(codigo) || string.IsNullOrWhiteSpace(nombre)) continue;
            filas.Add(new FilaProducto(codigo, nombre, Get("descripcion"), Num("precio"), Num("stock"), Get("foto")));
        }

        return filas;
    }

    public static string? BuscarFoto(string? carpeta, FilaProducto fila)
    {
        if (string.IsNullOrWhiteSpace(carpeta) || !Directory.Exists(carpeta)) return null;
        if (!string.IsNullOrWhiteSpace(fila.Foto))
        {
            var directa = Path.Combine(carpeta, Path.GetFileName(fila.Foto));
            if (File.Exists(directa)) return directa;
        }

        return Directory.EnumerateFiles(carpeta, fila.Codigo + ".*").FirstOrDefault();
    }

    public static async Task<int> ExecuteAsync(string[] args, IServiceProvider services, ILogger logger)
    {
        var planilla = Environment.GetEnvironmentVariable("IMPORT_PLANILLA");
        var fotos = Environment.GetEnvironmentVariable("IMPORT_FOTOS");
        if (string.IsNullOrWhiteSpace(planilla) || !File.Exists(planilla) || !int.TryParse(Environment.GetEnvironmentVariable("IMPORT_SUCURSAL_ID"), out var sucursalId))
        {
            logger.LogError("Faltan IMPORT_PLANILLA (archivo existente) o IMPORT_SUCURSAL_ID.");
            return 1;
        }

        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var mediaRoot = ImagenService.RutaMedia(scope.ServiceProvider.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>(), scope.ServiceProvider.GetRequiredService<IWebHostEnvironment>().ContentRootPath);
        int creados = 0, actualizados = 0, sinFoto = 0;

        var mapeoRuta = Environment.GetEnvironmentVariable("IMPORT_MAPEO") ?? Path.Combine(Path.GetDirectoryName(Path.GetFullPath(planilla))!, "mapeo.json");
        foreach (var f in LeerFilas(planilla, LeerMapeo(mapeoRuta)))
        {
            var p = await db.Productos.FirstOrDefaultAsync(x => x.SucursalId == sucursalId && x.Codigo == f.Codigo);
            if (p is null)
            {
                p = new Producto { SucursalId = sucursalId, Codigo = f.Codigo, Nombre = f.Nombre, Descripcion = f.Descripcion, PrecioLista = f.Precio, StockActual = f.Stock };
                db.Productos.Add(p);
                creados++;
            }
            else
            {
                p.Nombre = f.Nombre; p.Descripcion = f.Descripcion; p.PrecioLista = f.Precio;
                actualizados++;
            }

            await db.SaveChangesAsync(); // necesita el Id para la carpeta del producto
            var foto = BuscarFoto(fotos, f);
            if (foto is null) { sinFoto++; continue; }
            try
            {
                p.ImagenUrl = await ImagenService.GuardarProductoAsync(mediaRoot, p.Id, await File.ReadAllBytesAsync(foto));
                await db.SaveChangesAsync();
            }
            catch (InvalidDataException) { sinFoto++; logger.LogWarning("Foto inválida para {Codigo}: {Foto}", f.Codigo, foto); }
        }

        logger.LogInformation("Importación lista: {Creados} creados, {Actualizados} actualizados, {SinFoto} sin foto.", creados, actualizados, sinFoto);
        return 0;
    }
}
