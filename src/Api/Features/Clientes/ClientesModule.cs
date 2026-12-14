using Ecommerce.Api.Common;
using Ecommerce.Data;
using Ecommerce.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Ecommerce.Api.Features.Clientes;

public sealed record ClienteRequest(
    string? Documento,
    string Nombre,
    string? Email,
    string? Telefono,
    string? Direccion,
    DateOnly? FechaNacimiento);

public sealed record CtaCteMovimientoRequest(
    string Tipo, // "Debito" o "Credito"
    decimal Monto,
    string? Observaciones);

public sealed record ClientePagina<T>(IReadOnlyList<T> Data, int Page, int PageSize, int TotalItems, int TotalPages);

public sealed class ClientesModule : IEndpointModule
{
    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/clientes").WithTags("Clientes");
        g.MapGet("", List).RequireAuthorization("clientes.ver");
        g.MapGet("/buscar", Search).RequireAuthorization("clientes.ver");
        g.MapPost("", Create).RequireAuthorization("clientes.editar");
        g.MapGet("/{id:int}", Get).RequireAuthorization("clientes.ver");
        g.MapPut("/{id:int}", Update).RequireAuthorization("clientes.editar");
        g.MapPatch("/{id:int}", Update).RequireAuthorization("clientes.editar");
        g.MapDelete("/{id:int}", Delete).RequireAuthorization("clientes.editar");
        g.MapGet("/{id:int}/cta-cte", GetCtaCte).RequireAuthorization("clientes.ver");
        g.MapPost("/{id:int}/cta-cte", AddCtaCteMovimiento).RequireAuthorization("clientes.editar");
        g.MapGet("/{id:int}/fidelidad", GetFidelidad).RequireAuthorization("clientes.ver");
    }

    private static IQueryable<Cliente> Base(AppDbContext db, ITenantContext tenant)
        => db.Clientes.Where(c => c.SucursalId == tenant.SucursalId);

    private static async Task<IResult> List(AppDbContext db, ITenantContext tenant,
        int page = 1, int pageSize = 20, string? q = null, bool? activo = null, bool? conSaldo = null,
        CancellationToken ct = default)
    {
        if (!PageValid(page, pageSize) || tenant.SucursalId < 1)
            return ApiProblemDetails.Validation("Sucursal y paginación inválidas.");

        var query = Base(db, tenant);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            query = query.Where(c =>
                EF.Functions.ILike(c.Nombre, $"%{term}%") ||
                (c.Documento != null && EF.Functions.ILike(c.Documento, $"%{term}%")) ||
                (c.Email != null && EF.Functions.ILike(c.Email, $"%{term}%")) ||
                (c.Telefono != null && EF.Functions.ILike(c.Telefono, $"%{term}%")));
        }
        if (activo.HasValue) query = query.Where(c => c.Activo == activo);
        if (conSaldo == true) query = query.Where(c => c.SaldoCuentaCorriente != 0);

        var total = await query.CountAsync(ct);
        var rows = await query.OrderBy(c => c.Nombre)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        return Results.Ok(new ClientePagina<Cliente>(rows, page, pageSize, total, (int)Math.Ceiling(total / (double)pageSize)));
    }

    private static async Task<IResult> Search(AppDbContext db, ITenantContext tenant,
        string q, int limite = 20, CancellationToken ct = default)
    {
        if (tenant.SucursalId < 1 || string.IsNullOrWhiteSpace(q) || q.Length > 100 || limite is < 1 or > 50)
            return ApiProblemDetails.Validation("Búsqueda inválida.");

        var term = q.Trim();
        var rows = await Base(db, tenant)
            .Where(c => c.Activo &&
                (EF.Functions.ILike(c.Nombre, $"%{term}%") ||
                 (c.Documento != null && EF.Functions.ILike(c.Documento, $"%{term}%")) ||
                 (c.Email != null && EF.Functions.ILike(c.Email, $"%{term}%")) ||
                 (c.Telefono != null && EF.Functions.ILike(c.Telefono, $"%{term}%"))))
            .OrderBy(c => c.Nombre)
            .Take(limite)
            .ToListAsync(ct);

        return Results.Ok(rows);
    }

    private static async Task<IResult> Get(int id, AppDbContext db, ITenantContext tenant, CancellationToken ct)
    {
        if (id < 1) return ApiProblemDetails.Validation("ID inválido.");
        var cliente = await Base(db, tenant).FirstOrDefaultAsync(c => c.Id == id, ct);
        return cliente is null ? Results.NotFound() : Results.Ok(cliente);
    }

    private static async Task<IResult> Create(ClienteRequest req, AppDbContext db, ITenantContext tenant, CancellationToken ct)
    {
        var error = Validate(req, true);
        if (error != null || tenant.SucursalId < 1)
            return ApiProblemDetails.Validation(error ?? "Sucursal inválida.");

        if (!string.IsNullOrWhiteSpace(req.Documento) &&
            await Base(db, tenant).AnyAsync(c => c.Documento == req.Documento.Trim(), ct))
            return Results.Conflict("El documento ya existe.");

        if (!string.IsNullOrWhiteSpace(req.Email) &&
            await Base(db, tenant).AnyAsync(c => c.Email == req.Email.Trim(), ct))
            return Results.Conflict("El email ya existe.");

        var cliente = new Cliente
        {
            SucursalId = tenant.SucursalId,
            Documento = string.IsNullOrWhiteSpace(req.Documento) ? null : req.Documento.Trim(),
            Nombre = req.Nombre.Trim(),
            Email = string.IsNullOrWhiteSpace(req.Email) ? null : req.Email.Trim(),
            Telefono = string.IsNullOrWhiteSpace(req.Telefono) ? null : req.Telefono.Trim(),
            Direccion = string.IsNullOrWhiteSpace(req.Direccion) ? null : req.Direccion.Trim(),
            FechaNacimiento = req.FechaNacimiento.HasValue ? req.FechaNacimiento.Value.ToDateTime(TimeOnly.MinValue) : null,
            SaldoCuentaCorriente = 0,
            PuntosFidelidad = 0,
            Activo = true
        };

        db.Clientes.Add(cliente);
        await db.SaveChangesAsync(ct);
        return Results.Created($"/api/v1/clientes/{cliente.Id}", cliente);
    }

    private static async Task<IResult> Update(int id, ClienteRequest req, AppDbContext db, ITenantContext tenant, CancellationToken ct)
    {
        var error = Validate(req, false);
        if (error != null) return ApiProblemDetails.Validation(error);

        var cliente = await Base(db, tenant).FirstOrDefaultAsync(c => c.Id == id, ct);
        if (cliente is null) return Results.NotFound();

        if (!string.IsNullOrWhiteSpace(req.Documento) && req.Documento.Trim() != cliente.Documento &&
            await Base(db, tenant).AnyAsync(c => c.Id != id && c.Documento == req.Documento.Trim(), ct))
            return Results.Conflict("El documento ya existe.");

        if (!string.IsNullOrWhiteSpace(req.Email) && req.Email.Trim() != cliente.Email &&
            await Base(db, tenant).AnyAsync(c => c.Id != id && c.Email == req.Email.Trim(), ct))
            return Results.Conflict("El email ya existe.");

        cliente.Documento = string.IsNullOrWhiteSpace(req.Documento) ? null : req.Documento.Trim();
        cliente.Nombre = req.Nombre.Trim();
        cliente.Email = string.IsNullOrWhiteSpace(req.Email) ? null : req.Email.Trim();
        cliente.Telefono = string.IsNullOrWhiteSpace(req.Telefono) ? null : req.Telefono.Trim();
        cliente.Direccion = string.IsNullOrWhiteSpace(req.Direccion) ? null : req.Direccion.Trim();
        cliente.FechaNacimiento = req.FechaNacimiento.HasValue ? req.FechaNacimiento.Value.ToDateTime(TimeOnly.MinValue) : null;
        // Activo no está en el request; se mantiene el valor actual

        await db.SaveChangesAsync(ct);
        return Results.Ok(cliente);
    }

    private static async Task<IResult> Delete(int id, AppDbContext db, ITenantContext tenant, CancellationToken ct)
    {
        if (id < 1 || tenant.SucursalId < 1) return ApiProblemDetails.Validation("ID inválido.");
        var cliente = await Base(db, tenant).FirstOrDefaultAsync(c => c.Id == id, ct);
        if (cliente is null) return Results.NotFound();

        // Soft delete - solo desactivar
        cliente.Activo = false;
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    private static async Task<IResult> GetCtaCte(int id, AppDbContext db, ITenantContext tenant,
        int page = 1, int pageSize = 20, DateOnly? desde = null, DateOnly? hasta = null,
        CancellationToken ct = default)
    {
        if (!PageValid(page, pageSize) || tenant.SucursalId < 1 || id < 1)
            return ApiProblemDetails.Validation("Parámetros inválidos.");

        var cliente = await Base(db, tenant).FirstOrDefaultAsync(c => c.Id == id, ct);
        if (cliente is null) return Results.NotFound();

        var query = db.CtaCteMovimientos.Where(m => m.SucursalId == tenant.SucursalId && m.ClienteId == id);
        if (desde.HasValue) query = query.Where(m => m.Fecha >= desde.Value.ToDateTime(TimeOnly.MinValue));
        if (hasta.HasValue) query = query.Where(m => m.Fecha <= hasta.Value.ToDateTime(TimeOnly.MaxValue));

        var total = await query.CountAsync(ct);
        var rows = await query.OrderByDescending(m => m.Fecha)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        return Results.Ok(new ClientePagina<CuentaCorrienteMovimiento>(rows, page, pageSize, total, (int)Math.Ceiling(total / (double)pageSize)));
    }

    private static async Task<IResult> AddCtaCteMovimiento(int id, CtaCteMovimientoRequest req,
        AppDbContext db, ITenantContext tenant, System.Security.Claims.ClaimsPrincipal user,
        CancellationToken ct)
    {
        if (id < 1 || tenant.SucursalId < 1)
            return ApiProblemDetails.Validation("Parámetros inválidos.");

        var error = ValidateCtaCte(req);
        if (error != null) return ApiProblemDetails.Validation(error);

        var cliente = await Base(db, tenant).FirstOrDefaultAsync(c => c.Id == id, ct);
        if (cliente is null) return Results.NotFound();

        var tipo = req.Tipo.Trim();
        if (!tipo.Equals("Debito", StringComparison.OrdinalIgnoreCase) &&
            !tipo.Equals("Credito", StringComparison.OrdinalIgnoreCase))
            return ApiProblemDetails.Validation("Tipo debe ser 'Debito' o 'Credito'.");

        var monto = Math.Round(req.Monto, 2, MidpointRounding.AwayFromZero);
        if (monto <= 0) return ApiProblemDetails.Validation("Monto debe ser mayor a cero.");

        // Calcular nuevo saldo: Débito = cliente debe más (suma), Crédito = cliente paga (resta)
        var nuevoSaldo = tipo.Equals("Debito", StringComparison.OrdinalIgnoreCase)
            ? cliente.SaldoCuentaCorriente + monto
            : cliente.SaldoCuentaCorriente - monto;

        var userId = int.TryParse(user.FindFirst("sub")?.Value, out var uid) ? uid : 0;

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        try
        {
            var movimiento = new CuentaCorrienteMovimiento
            {
                SucursalId = tenant.SucursalId,
                ClienteId = id,
                VentaId = null,
                Monto = monto,
                Tipo = tipo,
                Descripcion = req.Observaciones?.Trim(),
                Fecha = DateTime.UtcNow
            };
            db.CtaCteMovimientos.Add(movimiento);
            cliente.SaldoCuentaCorriente = nuevoSaldo;
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return Results.Created($"/api/v1/clientes/{id}/cta-cte/{movimiento.Id}", movimiento);
        }
        catch
        {
            await tx.RollbackAsync(ct);
            throw;
        }
    }

    private static async Task<IResult> GetFidelidad(int id, AppDbContext db, ITenantContext tenant, CancellationToken ct)
    {
        if (id < 1 || tenant.SucursalId < 1) return ApiProblemDetails.Validation("ID inválido.");
        var cliente = await Base(db, tenant).FirstOrDefaultAsync(c => c.Id == id, ct);
        if (cliente is null) return Results.NotFound();

        // Historial simple: por ahora solo devolvemos los puntos actuales y un historial vacío
        // En el futuro se podría agregar una tabla de historial de fidelidad
        var resultado = new
        {
            puntosActuales = cliente.PuntosFidelidad,
            historial = new List<object>()
        };
        return Results.Ok(resultado);
    }

    private static string? Validate(ClienteRequest r, bool create)
    {
        if (string.IsNullOrWhiteSpace(r.Nombre) || r.Nombre.Length > 150) return "Nombre obligatorio (máx 150).";
        if (r.Documento is not null && (r.Documento.Length < 7 || r.Documento.Length > 11 || !long.TryParse(r.Documento, out _)))
            return "Documento: 7-11 dígitos numéricos (DNI/CUIT sin guiones).";
        if (r.Email is not null && (r.Email.Length > 254 || !r.Email.Contains('@'))) return "Email inválido.";
        if (r.Telefono is not null && r.Telefono.Length > 50) return "Teléfono máx 50 caracteres.";
        if (r.Direccion is not null && r.Direccion.Length > 200) return "Dirección máx 200 caracteres.";
        return null;
    }

    private static string? ValidateCtaCte(CtaCteMovimientoRequest r)
    {
        if (string.IsNullOrWhiteSpace(r.Tipo)) return "Tipo obligatorio (Debito/Credito).";
        if (r.Monto <= 0 || r.Monto > 100_000_000m) return "Monto inválido.";
        if (r.Observaciones?.Length > 200) return "Observaciones máx 200 caracteres.";
        return null;
    }

    private static bool PageValid(int page, int size) => page is >= 1 and <= 1_000_000 && size is >= 1 and <= 100;
}