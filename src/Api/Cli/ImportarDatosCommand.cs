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
/// Idempotente: si el código ya existe, se actualizan nombre/precio/foto y el stock queda igual al de la planilla.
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

    /// <summary>Acepta "1500", "1500.5", "1500,5" y "1.500,50". Devuelve null si no es un número.</summary>
    public static decimal? ParseNumero(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return null;
        var t = texto.Trim().Replace("$", "").Replace(" ", "");
        if (t.Contains(',') && t.Contains('.')) t = t.Replace(".", "").Replace(',', '.');
        else if (t.Contains(',')) t = t.Replace(',', '.');
        return decimal.TryParse(t, NumberStyles.Number, CultureInfo.InvariantCulture, out var d) ? d : null;
    }

    // Los CSV de Excel en español usan ';' como separador.
    private static MiniExcelLibs.IConfiguration? ConfigCsv(string planilla) =>
        planilla.EndsWith(".csv", StringComparison.OrdinalIgnoreCase)
            ? new MiniExcelLibs.Csv.CsvConfiguration { Seperator = (File.ReadLines(planilla).FirstOrDefault() ?? "").Contains(';') ? ';' : ',' }
            : null;

    public static List<FilaProducto> LeerFilas(string planilla, Dictionary<string, string>? mapeo = null, List<string>? rechazadas = null)
    {
        mapeo ??= new();
        var filas = new List<FilaProducto>();
        foreach (IDictionary<string, object?> row in MiniExcel.Query(planilla, useHeaderRow: true, configuration: ConfigCsv(planilla)).Cast<IDictionary<string, object?>>())
        {
            string? Get(string k) { var col = mapeo.TryGetValue(k, out var c) ? c : k; return row.FirstOrDefault(kv => string.Equals(kv.Key.Trim(), col, StringComparison.OrdinalIgnoreCase)).Value?.ToString()?.Trim(); }
            var codigo = Get("codigo");
            var nombre = Get("nombre");
            if (string.IsNullOrWhiteSpace(codigo) || string.IsNullOrWhiteSpace(nombre)) continue;
            // Un precio faltante o ilegible NO se convierte en 0 (se vendería gratis): la fila se rechaza y se informa.
            var precio = ParseNumero(Get("precio"));
            if (precio is null || precio < 0) { rechazadas?.Add($"{codigo}: precio inválido '{Get("precio")}'"); continue; }
            filas.Add(new FilaProducto(codigo, nombre, Get("descripcion"), precio.Value, ParseNumero(Get("stock")) ?? 0m, Get("foto")));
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

    /// <summary>El stock de la planilla queda tal cual (sin sumar ni restar). Con variantes el stock vive en ellas: no se toca.</summary>
    public static void ActualizarExistente(Producto p, FilaProducto f)
    {
        p.Nombre = f.Nombre; p.Descripcion = f.Descripcion; p.PrecioLista = f.Precio;
        if (!p.TieneVariantes) p.StockActual = f.Stock;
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
        var rechazadas = new List<string>();
        var filasValidas = LeerFilas(planilla, LeerMapeo(mapeoRuta), rechazadas);
        foreach (var r in rechazadas) logger.LogWarning("Fila rechazada: {Motivo}", r);
        foreach (var f in filasValidas)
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
                ActualizarExistente(p, f);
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
            catch (Exception ex) when (ex is InvalidDataException or ArgumentException or IOException) { sinFoto++; logger.LogWarning("Foto inválida para {Codigo}: {Foto}", f.Codigo, foto); }
        }

        logger.LogInformation("Importación lista: {Creados} creados, {Actualizados} actualizados, {SinFoto} sin foto, {Rechazadas} filas rechazadas.", creados, actualizados, sinFoto, rechazadas.Count);
        return 0;
    }
}
