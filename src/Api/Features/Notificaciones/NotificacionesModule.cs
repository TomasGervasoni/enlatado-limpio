using Ecommerce.Api.Common;
using Ecommerce.Api.Security;
using Ecommerce.Data;
using Ecommerce.Domain.Entities;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Ecommerce.Api.Features.Notificaciones;

public sealed record SuscripcionPushRequest(string Endpoint, string P256dh, string Auth);
public sealed record SuscripcionPushResponse(int Id, string Endpoint, DateTime Creado);
public sealed record VapidPublicKeyResponse(string PublicKey, string Subject);
public sealed record AlertaResponse(int Id, string Tipo, string Mensaje, DateTime FechaUtc, bool Leida);

public sealed class NotificacionesModule : IEndpointModule
{
    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/notificaciones").WithTags("Notificaciones");
        
        // VAPID public key (público, para que el frontend se suscriba)
        g.MapGet("/vapid-public-key", GetVapidPublicKey)
            .AllowAnonymous()
            .WithName("GetVapidPublicKey")
            .WithSummary("Obtiene la clave pública VAPID para Web Push");
        
        // Suscribirse a notificaciones push
        g.MapPost("/suscribir", Suscribir)
            .RequireAuthorization("admin") // Solo usuarios autenticados (Admin/SuperAdmin/Vendedor/Cajero/Contador)
            .WithName("SuscribirPush")
            .WithSummary("Suscribe al usuario actual a notificaciones Web Push");
        
        // Desuscribirse
        g.MapDelete("/desuscribir", Desuscribir)
            .RequireAuthorization("admin")
            .WithName("DesuscribirPush")
            .WithSummary("Elimina la suscripción push del usuario actual");
        
        // Listar alertas no leídas (solo dueño/admin)
        g.MapGet("/alertas", ListarAlertas)
            .RequireAuthorization("admin") // Admin/SuperAdmin
            .WithName("ListarAlertas")
            .WithSummary("Lista alertas no leídas para el dueño/admin");
        
        // Marcar alerta como leída
        g.MapPost("/alertas/{id:int}/leer", MarcarAlertaLeida)
            .RequireAuthorization("admin")
            .WithName("MarcarAlertaLeida")
            .WithSummary("Marca una alerta como leída");
    }

    /// <summary>
    /// GET /api/v1/notificaciones/vapid-public-key
    /// Devuelve la clave pública VAPID (base64url) y el subject para que el frontend pueda suscribirse.
    /// Público: el frontend necesita esto antes de pedir permiso al usuario.
    /// </summary>
    private static async Task<Results<Ok<VapidPublicKeyResponse>, ProblemHttpResult>> GetVapidPublicKey(
        [FromServices] Ecommerce.Api.Services.Notificaciones.VapidOptions vapidOptions,
        CancellationToken ct)
    {
        // Las claves ya se cargaron y validaron al inicio (IValidateOptions)
        if (string.IsNullOrEmpty(vapidOptions.PublicKeyBase64Url))
        {
            return TypedResults.Problem(
                title: "VAPID no configurado",
                detail: "La clave pública VAPID no está disponible. Verifique configuración.",
                statusCode: 503);
        }

        return TypedResults.Ok(new VapidPublicKeyResponse(
            PublicKey: vapidOptions.PublicKeyBase64Url,
            Subject: vapidOptions.Subject));
    }

    /// <summary>
    /// POST /api/v1/notificaciones/suscribir
    /// Guarda la suscripción push del usuario actual (endpoint, p256dh, auth).
    /// Requiere autenticación (claim sub = UsuarioId).
    /// </summary>
    private static async Task<Results<Created<SuscripcionPushResponse>, BadRequest<string>, ProblemHttpResult>> Suscribir(
        SuscripcionPushRequest request,
        AppDbContext db,
        Ecommerce.Api.Common.ITenantContext tenant,
        System.Security.Claims.ClaimsPrincipal user,
        CancellationToken ct)
    {
        var userId = int.TryParse(user.FindFirst("sub")?.Value, out var uid) ? uid : 0;
        var sucursalId = tenant.SucursalId;

        if (userId < 1 || sucursalId < 1)
            return TypedResults.BadRequest("Usuario o sucursal inválidos.");

        if (string.IsNullOrWhiteSpace(request.Endpoint) ||
            string.IsNullOrWhiteSpace(request.P256dh) ||
            string.IsNullOrWhiteSpace(request.Auth))
        {
            return TypedResults.BadRequest("Endpoint, P256dh y Auth son requeridos.");
        }

        // Validar formato básico del endpoint (URL HTTPS)
        if (!Uri.TryCreate(request.Endpoint, UriKind.Absolute, out var uri) || uri.Scheme != "https")
            return TypedResults.BadRequest("Endpoint debe ser una URL HTTPS válida.");

        // Validar longitudes razonables (base64url)
        if (request.P256dh.Length > 100 || request.Auth.Length > 50)
            return TypedResults.BadRequest("Claves de cifrado demasiado largas.");

        // Upsert: si ya existe el mismo endpoint para este usuario, actualizar claves
        var existente = await db.SuscripcionesPush
            .FirstOrDefaultAsync(s => s.UsuarioId == userId && s.SucursalId == sucursalId && s.Endpoint == request.Endpoint, ct);

        if (existente is not null)
        {
            existente.P256dh = request.P256dh;
            existente.Auth = request.Auth;
            existente.Actualizado = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
            return TypedResults.Created($"/api/v1/notificaciones/suscribir", new SuscripcionPushResponse(existente.Id, existente.Endpoint, existente.Creado));
        }

        var suscripcion = new SuscripcionPush
        {
            SucursalId = sucursalId,
            UsuarioId = userId,
            Endpoint = request.Endpoint,
            P256dh = request.P256dh,
            Auth = request.Auth,
            Creado = DateTime.UtcNow
        };

        db.SuscripcionesPush.Add(suscripcion);
        await db.SaveChangesAsync(ct);

        return TypedResults.Created($"/api/v1/notificaciones/suscribir", new SuscripcionPushResponse(suscripcion.Id, suscripcion.Endpoint, suscripcion.Creado));
    }

    /// <summary>
    /// DELETE /api/v1/notificaciones/desuscribir
    /// Elimina la suscripción push del usuario actual por endpoint.
    /// </summary>
    private static async Task<Results<NoContent, NotFound, ProblemHttpResult>> Desuscribir(
        string endpoint, // Query parameter: ?endpoint=...
        AppDbContext db,
        Ecommerce.Api.Common.ITenantContext tenant,
        System.Security.Claims.ClaimsPrincipal user,
        CancellationToken ct)
    {
        var userId = int.TryParse(user.FindFirst("sub")?.Value, out var uid) ? uid : 0;
        var sucursalId = tenant.SucursalId;

        if (userId < 1 || sucursalId < 1)
            return TypedResults.Problem(title: "No autorizado", statusCode: 401);

        if (string.IsNullOrWhiteSpace(endpoint))
            return TypedResults.Problem(title: "Endpoint requerido", detail: "Debe proporcionar el endpoint como query parameter.", statusCode: 400);

        var suscripcion = await db.SuscripcionesPush
            .FirstOrDefaultAsync(s => s.UsuarioId == userId && s.SucursalId == sucursalId && s.Endpoint == endpoint, ct);

        if (suscripcion is null)
            return TypedResults.NotFound();

        db.SuscripcionesPush.Remove(suscripcion);
        await db.SaveChangesAsync(ct);

        return TypedResults.NoContent();
    }

    /// <summary>
    /// GET /api/v1/notificaciones/alertas
    /// Lista alertas no leídas para el dueño/admin de la sucursal.
    /// Solo Admin/SuperAdmin (policy "admin").
    /// </summary>
    private static async Task<Results<Ok<IReadOnlyList<AlertaResponse>>, ProblemHttpResult>> ListarAlertas(
        AppDbContext db,
        Ecommerce.Api.Common.ITenantContext tenant,
        CancellationToken ct)
    {
        var sucursalId = tenant.SucursalId;
        if (sucursalId < 1)
            return TypedResults.Problem(title: "Sucursal inválida", statusCode: 400);

        // Solo alertas no leídas, ordenadas por fecha descendente
        var alertas = await db.Alertas
            .AsNoTracking()
            .Where(a => a.SucursalId == sucursalId && !a.Leida)
            .OrderByDescending(a => a.FechaUtc)
            .Take(100) // Límite razonable
            .Select(a => new AlertaResponse(a.Id, a.Tipo, a.Mensaje, a.FechaUtc, a.Leida))
            .ToListAsync(ct);

        IReadOnlyList<AlertaResponse> result = alertas;
        return TypedResults.Ok(result);
    }

    /// <summary>
    /// POST /api/v1/notificaciones/alertas/{id}/leer
    /// Marca una alerta como leída.
    /// Solo Admin/SuperAdmin de la misma sucursal.
    /// </summary>
    private static async Task<Results<NoContent, NotFound, ProblemHttpResult>> MarcarAlertaLeida(
        int id,
        AppDbContext db,
        Ecommerce.Api.Common.ITenantContext tenant,
        CancellationToken ct)
    {
        var sucursalId = tenant.SucursalId;
        if (sucursalId < 1)
            return TypedResults.Problem(title: "Sucursal inválida", statusCode: 400);

        var alerta = await db.Alertas
            .FirstOrDefaultAsync(a => a.Id == id && a.SucursalId == sucursalId, ct);

        if (alerta is null)
            return TypedResults.NotFound();

        if (!alerta.Leida)
        {
            alerta.Leida = true;
            alerta.Actualizado = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
        }

        return TypedResults.NoContent();
    }
}