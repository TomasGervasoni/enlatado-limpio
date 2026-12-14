using Ecommerce.Api.Common;
using Ecommerce.Data;
using Ecommerce.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Ecommerce.Api.Features.Caja;

using CajaEntity = Ecommerce.Domain.Entities.Caja;

public sealed record CajaRequest(string Nombre);
public sealed record ArqueoAbrirRequest(decimal EfectivoInicial, string? Observaciones);
public sealed record ArqueoCerrarRequest(decimal EfectivoFinal, string? Observaciones);
public sealed record MovimientoCajaRequest(string Tipo, string? MedioPago, decimal Monto, string? Observaciones);
public sealed record CajaPagina<T>(IReadOnlyList<T> Data, int Page, int PageSize, int TotalItems, int TotalPages);

public sealed class CajaModule : IEndpointModule
{
    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/cajas").WithTags("Caja");
        g.MapGet("", List).RequireAuthorization("caja.operar");
        g.MapPost("", Create).RequireAuthorization("caja.operar");
        g.MapGet("/{id:int}", Get).RequireAuthorization("caja.operar");
        g.MapPut("/{id:int}", Update).RequireAuthorization("caja.operar");
        g.MapDelete("/{id:int}", Delete).RequireAuthorization("caja.operar");
        g.MapGet("/{id:int}/arqueo", GetArqueo).RequireAuthorization("caja.operar");
        g.MapPost("/{id:int}/arqueo", AbrirArqueo).RequireAuthorization("caja.operar");
        g.MapPut("/{id:int}/arqueo", CerrarArqueo).RequireAuthorization("caja.operar");
        g.MapGet("/{id:int}/movimientos", ListMovimientos).RequireAuthorization("caja.operar");
        g.MapPost("/{id:int}/movimientos", AddMovimiento).RequireAuthorization("caja.operar");
    }

    private static IQueryable<CajaEntity> Base(AppDbContext db, ITenantContext tenant)
        => db.Cajas.Where(c => c.SucursalId == tenant.SucursalId);

    private static async Task<IResult> List(AppDbContext db, ITenantContext tenant,
        int page = 1, int pageSize = 20, bool? activa = null, CancellationToken ct = default)
    {
        if (!PageValid(page, pageSize) || tenant.SucursalId < 1)
            return ApiProblemDetails.Validation("Sucursal y paginación inválidas.");

        var query = Base(db, tenant);
        if (activa.HasValue) query = query.Where(c => c.Activa == activa);

        var total = await query.CountAsync(ct);
        var rows = await query.OrderBy(c => c.Nombre)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        return Results.Ok(new CajaPagina<CajaEntity>(rows, page, pageSize, total, (int)Math.Ceiling(total / (double)pageSize)));
    }

    private static async Task<IResult> Create(CajaRequest req, AppDbContext db, ITenantContext tenant, CancellationToken ct)
    {
        var error = ValidateCaja(req);
        if (error != null || tenant.SucursalId < 1)
            return ApiProblemDetails.Validation(error ?? "Sucursal inválida.");

        var caja = new CajaEntity
        {
            SucursalId = tenant.SucursalId,
            Nombre = req.Nombre.Trim(),
            Activa = true
        };

        db.Cajas.Add(caja);
        await db.SaveChangesAsync(ct);
        return Results.Created($"/api/v1/cajas/{caja.Id}", caja);
    }

    private static async Task<IResult> Get(int id, AppDbContext db, ITenantContext tenant, CancellationToken ct)
    {
        if (id < 1) return ApiProblemDetails.Validation("ID inválido.");
        var caja = await Base(db, tenant).FirstOrDefaultAsync(c => c.Id == id, ct);
        return caja is null ? Results.NotFound() : Results.Ok(caja);
    }

    private static async Task<IResult> Update(int id, CajaRequest req, AppDbContext db, ITenantContext tenant, CancellationToken ct)
    {
        var error = ValidateCaja(req);
        if (error != null) return ApiProblemDetails.Validation(error);

        var caja = await Base(db, tenant).FirstOrDefaultAsync(c => c.Id == id, ct);
        if (caja is null) return Results.NotFound();

        caja.Nombre = req.Nombre.Trim();
        await db.SaveChangesAsync(ct);
        return Results.Ok(caja);
    }

    private static async Task<IResult> Delete(int id, AppDbContext db, ITenantContext tenant, CancellationToken ct)
    {
        if (id < 1 || tenant.SucursalId < 1) return ApiProblemDetails.Validation("ID inválido.");
        var caja = await Base(db, tenant).FirstOrDefaultAsync(c => c.Id == id, ct);
        if (caja is null) return Results.NotFound();

        // Soft delete - solo desactivar
        caja.Activa = false;
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    // ===== ARQUEO =====

    private static async Task<IResult> GetArqueo(int id, AppDbContext db, ITenantContext tenant,
        EstadoArqueo? estado = null, int page = 1, int pageSize = 20, CancellationToken ct = default)
    {
        if (!PageValid(page, pageSize) || tenant.SucursalId < 1 || id < 1)
            return ApiProblemDetails.Validation("Parámetros inválidos.");

        var caja = await Base(db, tenant).FirstOrDefaultAsync(c => c.Id == id, ct);
        if (caja is null) return Results.NotFound();

        var query = db.ArqueosCaja.Where(a => a.SucursalId == tenant.SucursalId && a.CajaId == id);
        if (estado.HasValue) query = query.Where(a => a.Estado == estado);

        var total = await query.CountAsync(ct);
        var rows = await query.OrderByDescending(a => a.Apertura)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        return Results.Ok(new CajaPagina<ArqueoCaja>(rows, page, pageSize, total, (int)Math.Ceiling(total / (double)pageSize)));
    }

    private static async Task<IResult> AbrirArqueo(int id, ArqueoAbrirRequest req,
        AppDbContext db, ITenantContext tenant, System.Security.Claims.ClaimsPrincipal user,
        CancellationToken ct)
    {
        if (id < 1 || tenant.SucursalId < 1)
            return ApiProblemDetails.Validation("Parámetros inválidos.");

        var error = ValidateArqueoAbrir(req);
        if (error != null) return ApiProblemDetails.Validation(error);

        var caja = await Base(db, tenant).FirstOrDefaultAsync(c => c.Id == id, ct);
        if (caja is null) return Results.NotFound();
        if (!caja.Activa) return Results.Conflict("La caja está desactivada.");

        // Verificar que no haya ya un arqueo abierto en esta caja
        var arqueoAbierto = await db.ArqueosCaja
            .FirstOrDefaultAsync(a => a.SucursalId == tenant.SucursalId && a.CajaId == id && a.Estado == EstadoArqueo.Abierto, ct);
        if (arqueoAbierto is not null)
            return Results.Conflict("Ya hay un arqueo abierto en esta caja.");

        // Verificar que no haya otro arqueo abierto en OTRA caja de la misma sucursal
        var otraCajaAbierta = await db.ArqueosCaja
            .Include(a => a.Caja)
            .FirstOrDefaultAsync(a => a.SucursalId == tenant.SucursalId && a.Estado == EstadoArqueo.Abierto && a.CajaId != id, ct);
        if (otraCajaAbierta is not null)
            return Results.Conflict($"Ya hay un arqueo abierto en la caja '{otraCajaAbierta.Caja.Nombre}'. No se puede abrir más de una caja por sucursal.");

        var userId = int.TryParse(user.FindFirst("sub")?.Value, out var uid) ? uid : 0;
        var efectivoInicial = Math.Round(req.EfectivoInicial, 2, MidpointRounding.AwayFromZero);

        var arqueo = new ArqueoCaja
        {
            SucursalId = tenant.SucursalId,
            CajaId = id,
            UsuarioId = userId,
            Apertura = DateTime.UtcNow,
            EfectivoInicial = efectivoInicial,
            EfectivoFinal = 0,
            EfectivoSistema = 0,
            Diferencia = 0,
            Observaciones = req.Observaciones?.Trim(),
            Estado = EstadoArqueo.Abierto
        };

        db.ArqueosCaja.Add(arqueo);
        await db.SaveChangesAsync(ct);
        return Results.Created($"/api/v1/cajas/{id}/arqueo/{arqueo.Id}", arqueo);
    }

    private static async Task<IResult> CerrarArqueo(int id, ArqueoCerrarRequest req,
        AppDbContext db, ITenantContext tenant, System.Security.Claims.ClaimsPrincipal user,
        CancellationToken ct)
    {
        if (id < 1 || tenant.SucursalId < 1)
            return ApiProblemDetails.Validation("Parámetros inválidos.");

        var error = ValidateArqueoCerrar(req);
        if (error != null) return ApiProblemDetails.Validation(error);

        var caja = await Base(db, tenant).FirstOrDefaultAsync(c => c.Id == id, ct);
        if (caja is null) return Results.NotFound();

        var arqueo = await db.ArqueosCaja
            .FirstOrDefaultAsync(a => a.SucursalId == tenant.SucursalId && a.CajaId == id && a.Estado == EstadoArqueo.Abierto, ct);
        if (arqueo is null) return Results.Conflict("No hay arqueo abierto para cerrar.");

        var userId = int.TryParse(user.FindFirst("sub")?.Value, out var uid) ? uid : 0;
        var efectivoFinal = Math.Round(req.EfectivoFinal, 2, MidpointRounding.AwayFromZero);

        // Calcular efectivo del sistema: ventas en efectivo + entradas - salidas desde la apertura
        var movimientosEfectivo = await db.MovimientosCaja
            .Where(m => m.SucursalId == tenant.SucursalId && m.CajaId == id &&
                        m.Fecha >= arqueo.Apertura &&
                        (m.MedioPago == MedioPago.Efectivo || (m.MedioPago == null && m.Tipo != "Ajuste")) &&
                        (m.Tipo == "Entrada" || m.Tipo == "Salida" || m.Tipo == "Apertura"))
            .ToListAsync(ct);

        var ventasEfectivo = await db.Ventas
            .Where(v => v.SucursalId == tenant.SucursalId && v.CajaId == id &&
                        v.Fecha >= arqueo.Apertura && v.Estado == EstadoVenta.Confirmada)
            .SelectMany(v => v.Pagos.Where(p => p.Medio == MedioPago.Efectivo && p.Estado == EstadoPago.Aprobado))
            .ToListAsync(ct);

        var totalVentasEfectivo = ventasEfectivo.Sum(p => p.Monto);
        var totalEntradas = movimientosEfectivo.Where(m => m.Tipo == "Entrada" || m.Tipo == "Apertura").Sum(m => m.Monto);
        var totalSalidas = movimientosEfectivo.Where(m => m.Tipo == "Salida").Sum(m => m.Monto);

        var efectivoSistema = Math.Round(arqueo.EfectivoInicial + totalVentasEfectivo + totalEntradas - totalSalidas, 2, MidpointRounding.AwayFromZero);
        var diferencia = Math.Round(efectivoFinal - efectivoSistema, 2, MidpointRounding.AwayFromZero);

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        try
        {
            arqueo.Cierre = DateTime.UtcNow;
            arqueo.EfectivoFinal = efectivoFinal;
            arqueo.EfectivoSistema = efectivoSistema;
            arqueo.Diferencia = diferencia;
            arqueo.Observaciones = string.IsNullOrWhiteSpace(arqueo.Observaciones)
                ? req.Observaciones?.Trim()
                : $"{arqueo.Observaciones} | Cierre: {req.Observaciones?.Trim()}";
            arqueo.Estado = diferencia == 0 ? EstadoArqueo.Cerrado : EstadoArqueo.ConDiferencia;

            // Registrar movimiento de cierre
            db.MovimientosCaja.Add(new MovimientoCaja
            {
                SucursalId = tenant.SucursalId,
                CajaId = id,
                UsuarioId = userId,
                Tipo = "Cierre",
                Descripcion = "Cierre de arqueo",
                MedioPago = MedioPago.Efectivo,
                Monto = efectivoFinal,
                Fecha = DateTime.UtcNow
            });

            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return Results.Ok(arqueo);
        }
        catch
        {
            await tx.RollbackAsync(ct);
            throw;
        }
    }

    // ===== MOVIMIENTOS =====

    private static async Task<IResult> ListMovimientos(int id, AppDbContext db, ITenantContext tenant,
        int page = 1, int pageSize = 20, DateOnly? desde = null, DateOnly? hasta = null,
        string? tipo = null, CancellationToken ct = default)
    {
        if (!PageValid(page, pageSize) || tenant.SucursalId < 1 || id < 1)
            return ApiProblemDetails.Validation("Parámetros inválidos.");

        var caja = await Base(db, tenant).FirstOrDefaultAsync(c => c.Id == id, ct);
        if (caja is null) return Results.NotFound();

        var query = db.MovimientosCaja.Where(m => m.SucursalId == tenant.SucursalId && m.CajaId == id);
        if (desde.HasValue) query = query.Where(m => m.Fecha >= desde.Value.ToDateTime(TimeOnly.MinValue));
        if (hasta.HasValue) query = query.Where(m => m.Fecha <= hasta.Value.ToDateTime(TimeOnly.MaxValue));
        if (!string.IsNullOrEmpty(tipo)) query = query.Where(m => m.Tipo == tipo);

        var total = await query.CountAsync(ct);
        var rows = await query.OrderByDescending(m => m.Fecha)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        return Results.Ok(new CajaPagina<MovimientoCaja>(rows, page, pageSize, total, (int)Math.Ceiling(total / (double)pageSize)));
    }

    private static async Task<IResult> AddMovimiento(int id, MovimientoCajaRequest req,
        AppDbContext db, ITenantContext tenant, System.Security.Claims.ClaimsPrincipal user,
        CancellationToken ct)
    {
        if (id < 1 || tenant.SucursalId < 1)
            return ApiProblemDetails.Validation("Parámetros inválidos.");

        var error = ValidateMovimiento(req);
        if (error != null) return ApiProblemDetails.Validation(error);

        var caja = await Base(db, tenant).FirstOrDefaultAsync(c => c.Id == id, ct);
        if (caja is null) return Results.NotFound();
        if (!caja.Activa) return Results.Conflict("La caja está desactivada.");

        // Verificar que hay un arqueo abierto
        var arqueoAbierto = await db.ArqueosCaja
            .FirstOrDefaultAsync(a => a.SucursalId == tenant.SucursalId && a.CajaId == id && a.Estado == EstadoArqueo.Abierto, ct);
        if (arqueoAbierto is null)
            return Results.Conflict("No hay arqueo abierto. No se pueden registrar movimientos en caja cerrada.");

        var userId = int.TryParse(user.FindFirst("sub")?.Value, out var uid) ? uid : 0;
        var tipo = req.Tipo.Trim();
        var monto = Math.Round(req.Monto, 2, MidpointRounding.AwayFromZero);

        // Validar tipo de movimiento
        var tiposValidos = new[] { "Entrada", "Salida", "Ajuste" };
        if (!tiposValidos.Contains(tipo))
            return ApiProblemDetails.Validation("Tipo debe ser 'Entrada', 'Salida' o 'Ajuste'.");

        // Para Entrada/Salida, medio de pago es obligatorio
        if ((tipo == "Entrada" || tipo == "Salida") && string.IsNullOrWhiteSpace(req.MedioPago))
            return ApiProblemDetails.Validation("MedioPago obligatorio para Entrada/Salida.");

        MedioPago? medioPago = null;
        if (!string.IsNullOrWhiteSpace(req.MedioPago))
        {
            if (!Enum.TryParse<MedioPago>(req.MedioPago, true, out var mp))
                return ApiProblemDetails.Validation("MedioPago inválido.");
            medioPago = mp;
        }

        var movimiento = new MovimientoCaja
        {
            SucursalId = tenant.SucursalId,
            CajaId = id,
            UsuarioId = userId,
            Tipo = tipo,
            Descripcion = req.Observaciones?.Trim() ?? tipo,
            MedioPago = medioPago,
            Monto = monto,
            Fecha = DateTime.UtcNow
        };

        db.MovimientosCaja.Add(movimiento);
        await db.SaveChangesAsync(ct);
        return Results.Created($"/api/v1/cajas/{id}/movimientos/{movimiento.Id}", movimiento);
    }

    private static string? ValidateCaja(CajaRequest r)
        => string.IsNullOrWhiteSpace(r.Nombre) || r.Nombre.Length > 50 ? "Nombre obligatorio (máx 50)." : null;

    private static string? ValidateArqueoAbrir(ArqueoAbrirRequest r)
    {
        if (r.EfectivoInicial < 0 || r.EfectivoInicial > 100_000_000m) return "Efectivo inicial inválido.";
        if (r.Observaciones?.Length > 200) return "Observaciones máx 200 caracteres.";
        return null;
    }

    private static string? ValidateArqueoCerrar(ArqueoCerrarRequest r)
    {
        if (r.EfectivoFinal < 0 || r.EfectivoFinal > 100_000_000m) return "Efectivo final inválido.";
        if (r.Observaciones?.Length > 500) return "Observaciones máx 500 caracteres.";
        return null;
    }

    private static string? ValidateMovimiento(MovimientoCajaRequest r)
    {
        if (string.IsNullOrWhiteSpace(r.Tipo)) return "Tipo obligatorio.";
        if (r.Monto <= 0 || r.Monto > 100_000_000m) return "Monto inválido.";
        if (r.Observaciones?.Length > 200) return "Observaciones máx 200 caracteres.";
        return null;
    }

    private static bool PageValid(int page, int size) => page is >= 1 and <= 1_000_000 && size is >= 1 and <= 100;
}
