using Ecommerce.Api.Common;
using Ecommerce.Api.Services.Barcodes;
using Ecommerce.Api.Services.Stock;
using Ecommerce.Data;
using Ecommerce.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Ecommerce.Api.Features.Productos;

public sealed record ProductoRequest(string Codigo, string Nombre, decimal PrecioLista, decimal PrecioCosto, string Unidad,
    string? Descripcion = null, decimal StockActual = 0, decimal StockMinimo = 5, bool TieneVariantes = false,
    Dictionary<string, string>? Atributos = null, string? Categoria = null, string? CodigoBarras = null, bool PermiteSinStock = false);
public sealed record AjusteStockRequest(int ProductoId, decimal Cantidad, string Motivo, int? VarianteId = null);
public sealed record VarianteRequest(string Sku, string Nombre, Dictionary<string, string> Atributos, decimal PrecioExtra = 0, decimal StockActual = 0, decimal StockMinimo = 3);
public sealed record AsignarCodigoRequest(string? CodigoBarras = null); // null = generar automático
public sealed record Pagina<T>(IReadOnlyList<T> Data, int Page, int PageSize, int TotalItems, int TotalPages);

public sealed class ProductosModule : IEndpointModule
{
    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/productos").WithTags("Productos");
        g.MapGet("", List).RequireAuthorization("productos.ver");
        g.MapGet("/buscar", Search).RequireAuthorization("productos.ver");
        g.MapGet("/{id:int}/variantes", Variants).RequireAuthorization("productos.ver");
        g.MapPost("/{id:int}/variantes", AddVariant).RequireAuthorization("productos.editar");
        g.MapPut("/{id:int}/variantes/{varianteId:int}", UpdateVariant).RequireAuthorization("productos.editar");
        g.MapDelete("/{id:int}/variantes/{varianteId:int}", DeleteVariant).RequireAuthorization("productos.editar");
        g.MapPost("/{id:int}/variantes/{varianteId:int}/asignar-codigo", AsignarCodigoVariante).RequireAuthorization("productos.editar");
        g.MapPost("/ajuste-stock", AdjustStock).RequireAuthorization("productos.editar");
        g.MapPost("", Create).RequireAuthorization("productos.editar");
        g.MapGet("/{id:int}", Get).RequireAuthorization("productos.ver");
        g.MapPut("/{id:int}", Update).RequireAuthorization("productos.editar");
        g.MapPatch("/{id:int}", Update).RequireAuthorization("productos.editar");
        g.MapDelete("/{id:int}", Delete).RequireAuthorization("productos.editar");
    }

    private static IQueryable<Producto> Base(AppDbContext db, ITenantContext tenant) => db.Productos.Where(p => p.SucursalId == tenant.SucursalId);
    private static async Task<IResult> List(AppDbContext db, ITenantContext tenant, int page = 1, int pageSize = 20, string? q = null, bool? activo = null, bool? stockBajo = null, bool? tieneVariantes = null, string? unidad = null, CancellationToken ct = default)
    {
        if (!PageValid(page, pageSize) || tenant.SucursalId < 1) return ApiProblemDetails.Validation("Sucursal y paginación inválidas.");
        var query = Base(db, tenant);
        if (!string.IsNullOrWhiteSpace(q)) query = Match(db, query, q.Trim());
        if (activo.HasValue) query = query.Where(p => p.Activo == activo);
        if (stockBajo == true) query = query.Where(p => p.StockActual <= p.StockMinimo);
        if (tieneVariantes.HasValue) query = query.Where(p => p.TieneVariantes == tieneVariantes);
        if (Enum.TryParse<UnidadMedida>(unidad, true, out var u)) query = query.Where(p => p.Unidad == u); else if (unidad is not null) return ApiProblemDetails.Validation("Unidad inválida.");
        var total = await query.CountAsync(ct); var rows = await query.OrderBy(p => p.Nombre).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        return Results.Ok(new Pagina<Producto>(rows, page, pageSize, total, (int)Math.Ceiling(total / (double)pageSize)));
    }
    private static IQueryable<Producto> Match(AppDbContext db, IQueryable<Producto> query, string q)
    {
        // Nombre/código por ILike; codigoBarras vive en el jsonb Atributos y el indexer/ContainsKey
        // del Dictionary NO se traducen a SQL en EF (500 en runtime), así que esa parte va con
        // SQL raw parameterizado usando el operador jsonb ->> de Postgres y se une con UNION.
        var porTexto = query.Where(p => EF.Functions.ILike(p.Nombre, $"%{q}%") || EF.Functions.ILike(p.Codigo, $"%{q}%"));
        var porCodigoBarras = db.Productos
            .FromSql($"""SELECT * FROM "Productos" WHERE "Atributos" ->> 'codigoBarras' ILIKE {"%" + q + "%"}""");
        return porTexto.Concat(porCodigoBarras).Distinct();
    }
    private static async Task<IResult> Search(AppDbContext db, ITenantContext tenant, string q, int limite = 20, CancellationToken ct = default)
    {
        if (tenant.SucursalId < 1 || string.IsNullOrWhiteSpace(q) || q.Length > 100 || limite is < 1 or > 50) return ApiProblemDetails.Validation("Búsqueda inválida.");
        return Results.Ok(await Match(db, Base(db, tenant).Where(p => p.Activo), q.Trim()).OrderBy(p => p.Nombre).Take(limite).ToListAsync(ct));
    }
    private static async Task<IResult> Get(int id, AppDbContext db, ITenantContext tenant, CancellationToken ct) => id < 1 ? ApiProblemDetails.Validation("ID inválido.") : await Base(db, tenant).Include(p => p.Variantes).FirstOrDefaultAsync(p => p.Id == id, ct) is { } p ? Results.Ok(p) : Results.NotFound();
    private static async Task<IResult> Create(ProductoRequest req, AppDbContext db, ITenantContext tenant, CancellationToken ct)
    {
        var error = Validate(req, true); if (error != null || tenant.SucursalId < 1) return ApiProblemDetails.Validation(error ?? "Sucursal inválida.");
        if (await Base(db, tenant).AnyAsync(p => p.Codigo == req.Codigo.Trim(), ct)) return Results.Conflict();
        var p = Map(req, tenant.SucursalId); db.Productos.Add(p); await db.SaveChangesAsync(ct); return Results.Created($"/api/v1/productos/{p.Id}", p);
    }
    private static async Task<IResult> Update(int id, ProductoRequest req, AppDbContext db, ITenantContext tenant, CancellationToken ct)
    {
        var error = Validate(req, false); if (error != null) return ApiProblemDetails.Validation(error);
        var p = await Base(db, tenant).FirstOrDefaultAsync(x => x.Id == id, ct); if (p is null) return Results.NotFound();
        if (await Base(db, tenant).AnyAsync(x => x.Id != id && x.Codigo == req.Codigo.Trim(), ct)) return Results.Conflict();
        p.Codigo = req.Codigo.Trim(); p.Nombre = req.Nombre.Trim(); p.Descripcion = req.Descripcion; p.PrecioLista = req.PrecioLista; p.PrecioCosto = req.PrecioCosto; p.StockMinimo = req.StockMinimo; p.Unidad = Enum.Parse<UnidadMedida>(req.Unidad, true); p.TieneVariantes = req.TieneVariantes; p.Atributos = Attributes(req); await db.SaveChangesAsync(ct); return Results.Ok(p);
    }
    private static async Task<IResult> Delete(int id, AppDbContext db, ITenantContext tenant, CancellationToken ct) { var p = await Base(db, tenant).FirstOrDefaultAsync(x => x.Id == id, ct); if (p is null) return Results.NotFound(); p.Activo = false; await db.SaveChangesAsync(ct); return Results.NoContent(); }
    private static async Task<IResult> AdjustStock(AjusteStockRequest req, AppDbContext db, ITenantContext tenant, System.Security.Claims.ClaimsPrincipal user, StockService stockService, CancellationToken ct)
    {
        // Validar motivo contra enum TipoMovimientoStock (Ajuste es el tipo para ajustes manuales)
        var motivosValidos = new[] { "InventarioInicial", "RecepcionCompra", "DevolucionCliente", "AjusteManual", "Merma", "TransferenciaEntrada", "TransferenciaSalida" };
        if (req.ProductoId < 1 || req.Cantidad == 0 || decimal.Round(req.Cantidad, 3) != req.Cantidad || !motivosValidos.Contains(req.Motivo) || tenant.SucursalId < 1) 
            return ApiProblemDetails.Validation("Ajuste inválido.");
        
        var p = await Base(db, tenant).FirstOrDefaultAsync(x => x.Id == req.ProductoId, ct); 
        if (p is null) return Results.NotFound();
        
        Variante? v = null; 
        if (req.VarianteId.HasValue) 
        { 
            v = await db.Variantes.FirstOrDefaultAsync(x => x.Id == req.VarianteId && x.ProductoId == p.Id, ct); 
            if (v is null) return Results.NotFound(); 
        }
        
        var userId = int.TryParse(user.FindFirst("sub")?.Value, out var uid) ? uid : 0;
        if (userId <= 0) return ApiProblemDetails.Validation("Usuario inválido.");
        
        try
        {
            await stockService.AplicarAsync(
                sucursalId: tenant.SucursalId,
                productoId: p.Id,
                varianteId: v?.Id,
                cantidad: req.Cantidad, // Positivo = ingreso, negativo = salida
                tipo: TipoMovimientoStock.Ajuste,
                usuarioId: userId,
                motivo: req.Motivo, // Obligatorio para Ajuste
                referencia: $"AjusteManual:{req.Motivo}",
                ct: ct);
        }
        catch (InvalidOperationException ex)
        {
            return Results.Conflict(ex.Message);
        }
        
        await db.Entry(p).ReloadAsync(ct); 
        if (v is not null) await db.Entry(v).ReloadAsync(ct);
        return Results.Ok(p);
    }
    private static async Task<IResult> Variants(int id, AppDbContext db, ITenantContext tenant, CancellationToken ct) => !await Base(db, tenant).AnyAsync(p => p.Id == id, ct) ? Results.NotFound() : Results.Ok(await db.Variantes.Where(v => v.ProductoId == id).ToListAsync(ct));
    private static async Task<IResult> AddVariant(int id, VarianteRequest req, AppDbContext db, ITenantContext tenant, CancellationToken ct) { if (VariantError(req) is { } err) return ApiProblemDetails.Validation(err); var p = await Base(db, tenant).FirstOrDefaultAsync(x => x.Id == id, ct); if (p is null) return Results.NotFound(); var v = new Variante { ProductoId = id, Sku = req.Sku.Trim(), Nombre = req.Nombre.Trim(), Atributos = req.Atributos, PrecioExtra = req.PrecioExtra, StockActual = req.StockActual, StockMinimo = req.StockMinimo }; db.Variantes.Add(v); p.TieneVariantes = true; await db.SaveChangesAsync(ct); return Results.Created($"/api/v1/productos/{id}/variantes/{v.Id}", v); }
    private static async Task<IResult> UpdateVariant(int id, int varianteId, VarianteRequest req, AppDbContext db, ITenantContext tenant, CancellationToken ct) { if (VariantError(req) is { } err) return ApiProblemDetails.Validation(err); if (!await Base(db, tenant).AnyAsync(x => x.Id == id, ct)) return Results.NotFound(); var v = await db.Variantes.FirstOrDefaultAsync(x => x.Id == varianteId && x.ProductoId == id, ct); if (v is null) return Results.NotFound(); v.Sku = req.Sku.Trim(); v.Nombre = req.Nombre.Trim(); v.Atributos = req.Atributos; v.PrecioExtra = req.PrecioExtra; v.StockMinimo = req.StockMinimo; await db.SaveChangesAsync(ct); return Results.Ok(v); }
    private static async Task<IResult> DeleteVariant(int id, int varianteId, AppDbContext db, ITenantContext tenant, CancellationToken ct) { if (!await Base(db, tenant).AnyAsync(x => x.Id == id, ct)) return Results.NotFound(); var v = await db.Variantes.FirstOrDefaultAsync(x => x.Id == varianteId && x.ProductoId == id, ct); if (v is null) return Results.NotFound(); v.Activa = false; await db.SaveChangesAsync(ct); return Results.NoContent(); }

    private static async Task<IResult> AsignarCodigoVariante(int id, int varianteId, AsignarCodigoRequest req, AppDbContext db, ITenantContext tenant, BarcodeService barcodeService, CancellationToken ct)
    {
        if (tenant.SucursalId < 1) return ApiProblemDetails.Validation("Sucursal inválida.");
        if (!await Base(db, tenant).AnyAsync(x => x.Id == id, ct)) return Results.NotFound();

        var result = await barcodeService.AsignarCodigoAVarianteAsync(varianteId, req.CodigoBarras, ct);
        return result.IsSuccess ? Results.Ok(new { codigo = result.Value }) : Results.Conflict(result.Error);
    }

    private static string? VariantError(VarianteRequest r) => string.IsNullOrWhiteSpace(r.Sku) || r.Sku.Length > 64 || string.IsNullOrWhiteSpace(r.Nombre) || r.Nombre.Length > 200 || r.Atributos is null || r.Atributos.Count == 0 || r.Atributos.Any(a => a.Key.Length > 100 || a.Value.Length > 200) || r.PrecioExtra < 0 || r.StockActual < 0 || r.StockMinimo < 0 ? "Variante inválida." : null;
    private static Producto Map(ProductoRequest r, int sucursal) => new() { SucursalId = sucursal, Codigo = r.Codigo.Trim(), Nombre = r.Nombre.Trim(), Descripcion = r.Descripcion, PrecioLista = r.PrecioLista, PrecioCosto = r.PrecioCosto, StockActual = r.TieneVariantes ? 0 : r.StockActual, StockMinimo = r.StockMinimo, Unidad = Enum.Parse<UnidadMedida>(r.Unidad, true), TieneVariantes = r.TieneVariantes, Atributos = Attributes(r) };
    private static Dictionary<string, string> Attributes(ProductoRequest r) { var a = r.Atributos is null ? new Dictionary<string, string>() : new(r.Atributos); if (!string.IsNullOrWhiteSpace(r.Categoria)) a["categoria"] = r.Categoria.Trim(); if (!string.IsNullOrWhiteSpace(r.CodigoBarras)) a["codigoBarras"] = r.CodigoBarras.Trim(); a["permiteSinStock"] = r.PermiteSinStock.ToString(); return a; }
    private static string? Validate(ProductoRequest r, bool create) => string.IsNullOrWhiteSpace(r.Codigo) || r.Codigo.Length > 64 || string.IsNullOrWhiteSpace(r.Nombre) || r.Nombre.Length > 200 || r.PrecioLista < 0 || r.PrecioCosto < 0 || r.StockMinimo < 0 || (create && r.StockActual < 0) || decimal.Round(r.StockMinimo, 3) != r.StockMinimo || decimal.Round(r.StockActual, 3) != r.StockActual || !Enum.TryParse<UnidadMedida>(r.Unidad, true, out _) || (r.Descripcion?.Length > 1000) || (r.Categoria?.Length > 100) || (r.CodigoBarras?.Length > 64) ? "Datos del producto inválidos." : null;
    private static bool PageValid(int page, int size) => page is >= 1 and <= 1_000_000 && size is >= 1 and <= 100;
}
