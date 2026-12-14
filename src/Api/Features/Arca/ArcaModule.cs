using Ecommerce.Api.Common;
using Ecommerce.Api.Services.Arca;
using Ecommerce.Data;
using Ecommerce.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Ecommerce.Api.Features.Arca;

public sealed record FacturarRequest(string CondicionIvaReceptor, string? Documento = null);
public sealed record FacturaEstadoResponse(int VentaId, string Estado, int Tipo, int PuntoVenta, int Numero, long? Cae, DateTime? VencimientoCae, string? Observaciones);

public sealed class ArcaModule : IEndpointModule
{
    public static void Map(IEndpointRouteBuilder app)
    {
        var ventas = app.MapGroup("/api/v1/ventas").WithTags("Ventas");
        ventas.MapPost("/{id:int}/facturar", Emitir).RequireAuthorization("facturacion.emitir");
        ventas.MapGet("/{id:int}/factura", Estado).RequireAuthorization("facturacion.ver");
        var arca = app.MapGroup("/api/v1/arca").WithTags("ARCA");
        arca.MapGet("/ultimo-autorizado", UltimoAutorizado).RequireAuthorization("facturacion.ver");
        arca.MapGet("/comprobantes/{tipo:int}/{numero:int}", Consultar).RequireAuthorization("facturacion.ver");
        arca.MapGet("/parametros/alicuotas", Alicuotas).RequireAuthorization("facturacion.ver");
    }

    private static async Task<IResult> Emitir(int id, FacturarRequest? req, AppDbContext db, ITenantContext tenant, ArcaBillingService billing, CancellationToken ct)
    {
        if (id < 1 || tenant.SucursalId < 1 || req is null || !Enum.TryParse<CondicionIva>(req.CondicionIvaReceptor, true, out var condition) || !Enum.IsDefined(condition) || req.Documento?.Length > 20)
            return ApiProblemDetails.Validation("Datos de facturación inválidos.");
        var result = await billing.EmitirAsync(tenant.SucursalId, id, condition, req.Documento, ct);
        if (result.Factura is null) return result.Error == "Venta inexistente." ? Results.NotFound() : ApiProblemDetails.Validation(result.Error ?? "Solicitud inválida.");
        if (result.Factura.Estado == EstadoFacturaArca.Pendiente || result.Factura.Estado == EstadoFacturaArca.Rechazada) return Results.Json(ToResponse(result.Factura), statusCode: StatusCodes.Status202Accepted);
        return Results.Ok(ToResponse(result.Factura));
    }

    private static async Task<IResult> Estado(int id, AppDbContext db, ITenantContext tenant, CancellationToken ct)
    {
        if (id < 1 || tenant.SucursalId < 1) return ApiProblemDetails.Validation("ID inválido.");
        var f = await db.FacturasArca.AsNoTracking().FirstOrDefaultAsync(x => x.SucursalId == tenant.SucursalId && x.VentaId == id, ct);
        return f is null ? Results.NotFound() : Results.Ok(new FacturaEstadoResponse(f.VentaId, f.Estado.ToString(), (int)f.Tipo, f.PuntoVenta, f.NumeroComprobante, f.Cae > 0 ? f.Cae : null, f.Cae > 0 ? f.VencimientoCae : null, f.Observaciones));
    }

    // Tipos válidos: Facturas 1(A), 6(B), 11(C); Notas de Crédito 3(NC A), 8(NC B), 13(NC C)
    private static readonly HashSet<int> TiposValidos = [1, 3, 6, 8, 11, 13];

    private static async Task<IResult> UltimoAutorizado(int tipo, IArcaClient arca, IArcaTenantConfigProvider configs, ITenantContext tenant, CancellationToken ct)
    {
        if (tenant.SucursalId < 1 || !TiposValidos.Contains(tipo)) return ApiProblemDetails.Validation("Tipo de comprobante inválido.");
        var config = await configs.ObtenerAsync(tenant.SucursalId, ct); var last = await arca.ObtenerUltimoAutorizadoAsync(config, tipo, ct);
        return Results.Ok(new { puntoVenta = config.PuntoVenta, tipo, ultimoAutorizado = last });
    }

    private static async Task<IResult> Consultar(int tipo, int numero, IArcaClient arca, IArcaTenantConfigProvider configs, ITenantContext tenant, CancellationToken ct)
    {
        if (tenant.SucursalId < 1 || !TiposValidos.Contains(tipo) || numero < 1) return ApiProblemDetails.Validation("Tipo o número de comprobante inválido.");
        var config = await configs.ObtenerAsync(tenant.SucursalId, ct); return Results.Ok(await arca.ConsultarComprobanteAsync(config, tipo, numero, ct));
    }

    private static async Task<IResult> Alicuotas(IArcaClient arca, IArcaTenantConfigProvider configs, ITenantContext tenant, CancellationToken ct)
    {
        if (tenant.SucursalId < 1) return ApiProblemDetails.Validation("Sucursal inválida.");
        var config = await configs.ObtenerAsync(tenant.SucursalId, ct); return Results.Ok(await arca.ObtenerAlicuotasAsync(config, ct));
    }

    private static FacturaEstadoResponse ToResponse(FacturaArcaResultado f) => new(f.VentaId, f.Estado.ToString(), f.Tipo, f.PuntoVenta, f.Numero, f.Cae, f.VencimientoCae, f.Observaciones);
}
