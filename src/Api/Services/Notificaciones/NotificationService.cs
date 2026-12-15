using Ecommerce.Data;
using Ecommerce.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Ecommerce.Api.Services.Notificaciones;

/// <summary>
/// Servicio de alto nivel para crear y encolar notificaciones push.
/// Lo usan: StockService (stock mínimo), VentasModule (ventas), Alertas (fase 7a/7c).
/// </summary>
public sealed class NotificationService
{
    private readonly AppDbContext _db;
    private readonly NotificationQueue _queue;
    private readonly ILogger<NotificationService> _logger;

    public NotificationService(AppDbContext db, NotificationQueue queue, ILogger<NotificationService> logger)
    {
        _db = db;
        _queue = queue;
        _logger = logger;
    }

    /// <summary>
    /// Encola notificación de "Venta confirmada" para todos los usuarios Admin/SuperAdmin de la sucursal.
    /// Configurable on/off por dueño (se puede extender con tabla de preferencias).
    /// </summary>
    public async Task EnqueueVentaConfirmadaAsync(
        int sucursalId,
        int ventaId,
        decimal total,
        int cantidadItems,
        CancellationToken ct = default)
    {
        // Buscar usuarios que deben recibir avisos de venta (Admin/SuperAdmin de la sucursal)
        var usuariosIds = await _db.Usuarios
            .Where(u => u.SucursalId == sucursalId
                && u.Activo
                && (u.Rol == RolTipo.Admin || u.Rol == RolTipo.SuperAdmin))
            .Select(u => u.Id)
            .ToListAsync(ct);

        if (usuariosIds.Count == 0)
        {
            _logger.LogDebug("No hay admins en sucursal {SucursalId} para notificar venta {VentaId}", sucursalId, ventaId);
            return;
        }

        var payload = CreateVentaPayload(ventaId, total, cantidadItems);

        foreach (var usuarioId in usuariosIds)
        {
            await EnqueueForUsuarioAsync(usuarioId, sucursalId, payload, NotificationTypes.VentaConfirmada, ct);
        }
    }

    /// <summary>
    /// Encola notificación de "Stock mínimo alcanzado" para una variante/producto.
    /// Se dispara UNA VEZ por cruce (cuando stock baja A StockMinimo, no en cada venta posterior).
    /// </summary>
    public async Task EnqueueStockMinimoAsync(
        int sucursalId,
        int productoId,
        int? varianteId,
        decimal stockActual,
        decimal stockMinimo,
        string productoNombre,
        string? varianteNombre,
        CancellationToken ct = default)
    {
        // Buscar admins de la sucursal
        var usuariosIds = await _db.Usuarios
            .Where(u => u.SucursalId == sucursalId
                && u.Activo
                && (u.Rol == RolTipo.Admin || u.Rol == RolTipo.SuperAdmin))
            .Select(u => u.Id)
            .ToListAsync(ct);

        if (usuariosIds.Count == 0) return;

        var payload = CreateStockMinimoPayload(productoId, varianteId, stockActual, stockMinimo, productoNombre, varianteNombre);

        foreach (var usuarioId in usuariosIds)
        {
            await EnqueueForUsuarioAsync(usuarioId, sucursalId, payload, NotificationTypes.StockMinimo, ct);
        }
    }

    /// <summary>
    /// Encola notificación genérica de alerta (fase 7a/7c: StockNegativo, DiscrepanciaStock, etc.)
    /// </summary>
    public async Task EnqueueAlertaAsync(
        int sucursalId,
        string tipoAlerta,
        string mensaje,
        CancellationToken ct = default)
    {
        var usuariosIds = await _db.Usuarios
            .Where(u => u.SucursalId == sucursalId
                && u.Activo
                && (u.Rol == RolTipo.Admin || u.Rol == RolTipo.SuperAdmin))
            .Select(u => u.Id)
            .ToListAsync(ct);

        if (usuariosIds.Count == 0) return;

        var payload = CreateAlertaPayload(tipoAlerta, mensaje);

        foreach (var usuarioId in usuariosIds)
        {
            await EnqueueForUsuarioAsync(usuarioId, sucursalId, payload, NotificationTypes.AlertaSistema, ct);
        }
    }

    /// <summary>
    /// Encola una notificación para un usuario específico (busca sus suscripciones push activas).
    /// </summary>
    private async Task EnqueueForUsuarioAsync(
        int usuarioId,
        int sucursalId,
        string payloadJson,
        string tipoNotificacion,
        CancellationToken ct)
    {
        // Obtener suscripciones push del usuario en esta sucursal
        var suscripciones = await _db.SuscripcionesPush
            .AsNoTracking()
            .Where(s => s.UsuarioId == usuarioId && s.SucursalId == sucursalId)
            .Select(s => s.Id)
            .ToListAsync(ct);

        if (suscripciones.Count == 0)
        {
            _logger.LogDebug("Usuario {UsuarioId} no tiene suscripciones push en sucursal {SucursalId}", usuarioId, sucursalId);
            return;
        }

        foreach (var subId in suscripciones)
        {
            var item = new NotificationWorkItem(
                SuscripcionPushId: subId,
                SucursalId: sucursalId,
                PayloadJson: payloadJson);

            await _queue.EnqueueAsync(item, ct);
        }

        _logger.LogInformation("Notificación {Tipo} encolada para usuario {UsuarioId} ({Count} suscripciones)",
            tipoNotificacion, usuarioId, suscripciones.Count);
    }

    // ===== Builders de payload JSON (formato Web Push estándar) =====

    private static string CreateVentaPayload(int ventaId, decimal total, int cantidadItems)
        => $$"""
        {
          "title": "Nueva venta",
          "body": "Vendiste {{cantidadItems}} item{{(cantidadItems != 1 ? "s" : "")}} por ${{total:N2}}",
          "icon": "/icons/icon-192.png",
          "badge": "/icons/badge-72.png",
          "tag": "venta-{{ventaId}}",
          "data": {
            "type": "venta",
            "ventaId": {{ventaId}},
            "total": {{total}},
            "cantidadItems": {{cantidadItems}},
            "url": "/ventas/{{ventaId}}"
          },
          "requireInteraction": true
        }
        """;

    private static string CreateStockMinimoPayload(
        int productoId, int? varianteId, decimal stockActual, decimal stockMinimo,
        string productoNombre, string? varianteNombre)
    {
        var varianteInfo = varianteId.HasValue ? $" (variante: {varianteNombre})" : "";
        return $$"""
        {
          "title": "Stock mínimo alcanzado",
          "body": "{{productoNombre}}{{varianteInfo}}: stock {{stockActual}} (mín: {{stockMinimo}})",
          "icon": "/icons/icon-192.png",
          "badge": "/icons/badge-72.png",
          "tag": "stockmin-{{productoId}}-{{varianteId.GetValueOrDefault(0)}}",
          "data": {
            "type": "stock_minimo",
            "productoId": {{productoId}},
            "varianteId": {{varianteId.GetValueOrDefault(0)}},
            "stockActual": {{stockActual}},
            "stockMinimo": {{stockMinimo}},
            "url": "/productos/{{productoId}}
          },
          "requireInteraction": true
        }
        """;
    }

    private static string CreateAlertaPayload(string tipo, string mensaje)
        => $$"""
        {
          "title": "Alerta: {{tipo}}",
          "body": "{{mensaje}}",
          "icon": "/icons/icon-192.png",
          "badge": "/icons/badge-72.png",
          "tag": "alerta-{{Guid.NewGuid():N}}",
          "data": {
            "type": "alerta",
            "alertaTipo": "{{tipo}}",
            "mensaje": "{{mensaje}}",
            "url": "/alertas"
          },
          "requireInteraction": true
        }
        """;
}