using Ecommerce.Api.Services.Notificaciones;
using Ecommerce.Data;
using Ecommerce.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;
using System.Collections.Concurrent;
using System.IO;

namespace Ecommerce.Api.Services.Stock;

/// <summary>
/// Opciones de configuración para el servicio de stock (p7c).
/// </summary>
public sealed class StockOptions
{
    public const string SectionName = "Stock";
    
    /// <summary>
    /// Minutos de vigencia de una reserva de stock online (default 15).
    /// </summary>
    public int MinutosReserva { get; init; } = 15;
    
    /// <summary>
    /// Habilitar notificaciones de stock mínimo (default true).
    /// </summary>
    public bool NotificarStockMinimo { get; init; } = true;
}

/// <summary>
/// Servicio único para aplicación de movimientos de stock.
/// Garantiza: transacción atómica, bloqueo de fila mediante UPDATE condicional,
/// nunca stock negativo, registro de MovimientoStock, y alertas ante inconsistencias.
/// 
/// RESERVAS ONLINE (p7c): Opción A - La reserva DESCUENTA StockActual vía movimiento ReservaOnline.
/// Disponible = StockActual (ya incluye reservas activas restadas).
/// - Crear reserva: AplicarAsync(tipo=ReservaOnline, cantidad negativa) + crear ReservaStock(Estado=Activa, VenceUtc=now+MinutosReserva)
/// - Confirmar reserva (pago aprobado): Cambiar movimiento a Venta, ReservaStock.Estado=Confirmada
/// - Liberar reserva (vencida/cancelada): AplicarAsync(tipo=LiberacionReserva, cantidad positiva) + ReservaStock.Estado=Liberada
/// 
/// NOTIFICACIONES STOCK MÍNIMO (p7e): Dispara UNA vez por cruce cuando stock baja A StockMinimo.
/// Usa caché en memoria (HashSet) por instancia; en multi-instancia puede duplicar (aceptable).
/// </summary>
public sealed class StockService
{
    private readonly AppDbContext _db;
    private readonly ILogger<StockService> _logger;
    private readonly StockOptions _options;
    private readonly NotificationService _notifications;
    
    // Caché en memoria para evitar notificaciones duplicadas de stock mínimo por instancia.
    // Key: "productoId:varianteId" (varianteId=0 si es producto sin variantes).
    // Se limpia cuando el stock vuelve a subir por encima del mínimo (Ingreso, Devolución, etc.).
    private static readonly ConcurrentDictionary<string, bool> _stockMinimoNotificado = new();

    public StockService(
        AppDbContext db, 
        ILogger<StockService> logger, 
        IOptions<StockOptions> options,
        NotificationService notifications)
    {
        _db = db;
        _logger = logger;
        _options = options.Value;
        _notifications = notifications;
    }

    /// <summary>
    /// Aplica un movimiento de stock en una transacción atómica.
    /// - Usa UPDATE condicional atómico (WHERE StockActual >= requerido) para evitar race conditions.
    /// - Verifica que el stock resultante no sea negativo.
    /// - Inserta el MovimientoStock con StockResultante, UsuarioId, FechaUtc, Motivo, Referencia.
    /// - Si falla por stock insuficiente o discrepancia, registra Alerta.
    /// </summary>
    public async Task<decimal> AplicarAsync(
        int sucursalId,
        int productoId,
        int? varianteId,
        decimal cantidad,
        TipoMovimientoStock tipo,
        int usuarioId,
        string? motivo,
        string? referencia,
        CancellationToken ct = default)
        => (await AplicarInternoAsync(sucursalId, productoId, varianteId, cantidad, tipo, usuarioId, motivo, referencia, ct)).stockResultante;

    /// <summary>
    /// Igual que <see cref="AplicarAsync"/> pero además retorna el MovimientoStock creado
    /// (para vincularlo desde ReservaStock sin re-consultar la tabla).
    /// </summary>
    private async Task<(decimal stockResultante, MovimientoStock movimiento)> AplicarInternoAsync(
        int sucursalId,
        int productoId,
        int? varianteId,
        decimal cantidad,
        TipoMovimientoStock tipo,
        int usuarioId,
        string? motivo,
        string? referencia,
        CancellationToken ct = default)
    {
        // Validaciones de entrada
        if (cantidad == 0)
            throw new ArgumentException("La cantidad no puede ser cero.", nameof(cantidad));

        // usuarioId <= 0 = operación de sistema (checkout anónimo, BackgroundService).
        // Se guarda como NULL porque la FK de MovimientosStock.UsuarioId apunta a Usuarios(Id)
        // y no existe usuario 0: guardar 0 rompía la FK (500 en checkout).
        if (usuarioId < 0)
            throw new ArgumentException("UsuarioId inválido.", nameof(usuarioId));

        // Motivo obligatorio para Ajuste y ConteoFisico
        if ((tipo == TipoMovimientoStock.Ajuste || tipo == TipoMovimientoStock.ConteoFisico)
            && string.IsNullOrWhiteSpace(motivo))
        {
            throw new InvalidOperationException($"El motivo es obligatorio para movimientos de tipo {tipo}.");
        }

        var motivoFinal = string.IsNullOrWhiteSpace(motivo) ? null : motivo.Trim();

        decimal stockAnterior;
        decimal stockResultante;

        if (varianteId.HasValue)
        {
            (stockAnterior, stockResultante) = await ActualizarStockVarianteAsync(
                sucursalId, productoId, varianteId.Value, cantidad, ct);
        }
        else
        {
            (stockAnterior, stockResultante) = await ActualizarStockProductoAsync(
                sucursalId, productoId, cantidad, ct);
        }

        // Verificar que el stock no sea negativo (doble check: BD tiene CHECK constraint)
        if (stockResultante < 0)
        {
            await RegistrarAlertaAsync(sucursalId, "StockNegativo",
                $"Intento de dejar stock negativo: producto={productoId}, variante={varianteId}, cantidad={cantidad}, stockAnterior={stockAnterior}", ct);
            throw new InvalidOperationException("Stock insuficiente.");
        }

        // Registrar movimiento
        var movimiento = new MovimientoStock
        {
            SucursalId = sucursalId,
            ProductoId = productoId,
            VarianteId = varianteId,
            Cantidad = cantidad,
            Tipo = tipo,
            StockResultante = stockResultante,
            UsuarioId = usuarioId > 0 ? usuarioId : null, // 0 = sistema → NULL (FK a Usuarios)
            FechaUtc = DateTime.UtcNow,
            Motivo = motivoFinal,
            Referencia = referencia?.Trim(),
            Creado = DateTime.UtcNow
        };
        _db.MovimientosStock.Add(movimiento);

        await _db.SaveChangesAsync(ct);

        _logger.LogInformation("Stock aplicado: Producto={ProductoId}, Variante={VarianteId}, Cantidad={Cantidad}, Tipo={Tipo}, StockResultante={StockResultante}, Usuario={UsuarioId}",
            productoId, varianteId, cantidad, tipo, stockResultante, movimiento.UsuarioId);

        // Verificar cruce de stock mínimo (solo en salidas: Venta, ReservaOnline, Ajuste negativo, etc.)
        if (_options.NotificarStockMinimo && cantidad < 0)
        {
            await VerificarYNotificarStockMinimoAsync(sucursalId, productoId, varianteId, stockResultante, ct);
        }
        // Limpiar flag de notificación si el stock sube por encima del mínimo (Ingreso, Devolución, LiberacionReserva, etc.)
        else if (cantidad > 0)
        {
            LimpiarFlagStockMinimo(productoId, varianteId);
        }

        return (stockResultante, movimiento);
    }

    /// <summary>
    /// Actualiza stock de una variante usando UPDATE condicional atómico vía ExecuteUpdateAsync.
    /// Retorna (stockAnterior, stockResultante).
    /// </summary>
    private async Task<(decimal anterior, decimal resultante)> ActualizarStockVarianteAsync(
        int sucursalId, int productoId, int varianteId, decimal cantidad, CancellationToken ct)
    {
        // Leer stock actual ANTES (dentro de la transacción, con lock implícito por el UPDATE posterior)
        var stockAnterior = await _db.Variantes
            .Where(v => v.Id == varianteId && v.ProductoId == productoId)
            .Select(v => v.StockActual)
            .FirstOrDefaultAsync(ct);

        if (stockAnterior == 0 && cantidad < 0)
        {
            // Variante no existe o stock 0 y queremos restar
            throw new InvalidOperationException($"Variante no encontrada o stock insuficiente. Stock actual: {stockAnterior}, solicitado: {Math.Abs(cantidad)}");
        }

        // UPDATE condicional atómico: solo actualiza si hay stock suficiente (para salidas)
        // Para ingresos (cantidad > 0), no hay restricción.
        int affected;
        if (cantidad < 0)
        {
            var requerido = Math.Abs(cantidad);
            affected = await _db.Variantes
                .Where(v => v.Id == varianteId && v.ProductoId == productoId && v.StockActual >= requerido)
                .ExecuteUpdateAsync(s => s.SetProperty(v => v.StockActual, v => v.StockActual + cantidad), ct);
        }
        else
        {
            affected = await _db.Variantes
                .Where(v => v.Id == varianteId && v.ProductoId == productoId)
                .ExecuteUpdateAsync(s => s.SetProperty(v => v.StockActual, v => v.StockActual + cantidad), ct);
        }

        if (affected == 0)
        {
            // No se actualizó ninguna fila: stock insuficiente (race condition) o variante no existe
            var stockActual = await _db.Variantes
                .Where(v => v.Id == varianteId && v.ProductoId == productoId)
                .Select(v => v.StockActual)
                .FirstOrDefaultAsync(ct);
            
            throw new InvalidOperationException($"Stock insuficiente. Stock actual: {stockActual}, solicitado: {Math.Abs(cantidad)}");
        }

        // Leer stock resultante DESPUÉS
        var stockResultante = await _db.Variantes
            .Where(v => v.Id == varianteId && v.ProductoId == productoId)
            .Select(v => v.StockActual)
            .FirstOrDefaultAsync(ct);

        return (stockAnterior, stockResultante);
    }

    /// <summary>
    /// Actualiza stock de un producto (sin variantes) usando UPDATE condicional atómico.
    /// Retorna (stockAnterior, stockResultante).
    /// </summary>
    private async Task<(decimal anterior, decimal resultante)> ActualizarStockProductoAsync(
        int sucursalId, int productoId, decimal cantidad, CancellationToken ct)
    {
        // Leer stock actual ANTES
        var stockAnterior = await _db.Productos
            .Where(p => p.Id == productoId && p.SucursalId == sucursalId)
            .Select(p => p.StockActual)
            .FirstOrDefaultAsync(ct);

        if (stockAnterior == 0 && cantidad < 0)
        {
            throw new InvalidOperationException($"Producto no encontrado o stock insuficiente. Stock actual: {stockAnterior}, solicitado: {Math.Abs(cantidad)}");
        }

        // UPDATE condicional atómico
        int affected;
        if (cantidad < 0)
        {
            var requerido = Math.Abs(cantidad);
            affected = await _db.Productos
                .Where(p => p.Id == productoId && p.SucursalId == sucursalId && p.StockActual >= requerido)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.StockActual, p => p.StockActual + cantidad), ct);
        }
        else
        {
            affected = await _db.Productos
                .Where(p => p.Id == productoId && p.SucursalId == sucursalId)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.StockActual, p => p.StockActual + cantidad), ct);
        }

        if (affected == 0)
        {
            var stockActual = await _db.Productos
                .Where(p => p.Id == productoId && p.SucursalId == sucursalId)
                .Select(p => p.StockActual)
                .FirstOrDefaultAsync(ct);
            
            throw new InvalidOperationException($"Stock insuficiente. Stock actual: {stockActual}, solicitado: {Math.Abs(cantidad)}");
        }

        // Leer stock resultante DESPUÉS
        var stockResultante = await _db.Productos
            .Where(p => p.Id == productoId && p.SucursalId == sucursalId)
            .Select(p => p.StockActual)
            .FirstOrDefaultAsync(ct);

        return (stockAnterior, stockResultante);
    }

    /// <summary>
    /// Registra una alerta de stock para el dueño.
    /// </summary>
    private async Task RegistrarAlertaAsync(int sucursalId, string tipo, string mensaje, CancellationToken ct)
    {
        var alerta = new Alerta
        {
            SucursalId = sucursalId,
            Tipo = tipo,
            Mensaje = mensaje,
            FechaUtc = DateTime.UtcNow,
            Leida = false,
            Creado = DateTime.UtcNow
        };
        _db.Alertas.Add(alerta);
        await _db.SaveChangesAsync(ct);
        
        _logger.LogWarning("Alerta de stock registrada: Sucursal={SucursalId}, Tipo={Tipo}, Mensaje={Mensaje}", 
            sucursalId, tipo, mensaje);
    }

    // ============================================================
    // RESERVAS ONLINE (p7c) - Opción A: La reserva mueve StockActual
    // ============================================================

    /// <summary>
    /// Calcula el stock DISPONIBLE para venta (StockActual ya incluye reservas activas restadas).
    /// Como usamos Opción A, el StockActual ya refleja lo disponible realmente.
    /// Este método existe para consultas de UI que quieran mostrar "disponible" explícitamente.
    /// </summary>
    public async Task<decimal> ObtenerDisponibleAsync(int sucursalId, int productoId, int? varianteId, CancellationToken ct = default)
    {
        if (varianteId.HasValue)
        {
            return await _db.Variantes
                .Where(v => v.Id == varianteId.Value && v.ProductoId == productoId)
                .Select(v => v.StockActual)
                .FirstOrDefaultAsync(ct);
        }
        else
        {
            return await _db.Productos
                .Where(p => p.Id == productoId && p.SucursalId == sucursalId)
                .Select(p => p.StockActual)
                .FirstOrDefaultAsync(ct);
        }
    }

    /// <summary>
    /// Crea una reserva de stock para pedido online.
    /// Descuenta StockActual vía movimiento ReservaOnline (cantidad negativa).
    /// Crea registro ReservaStock con Estado=Activa y VenceUtc = ahora + MinutosReserva.
    /// Retorna (ReservaStock creado, stockResultante).
    /// Lanza InvalidOperationException si no hay stock suficiente.
    /// </summary>
    public async Task<(ReservaStock reserva, decimal stockResultante)> CrearReservaAsync(
        int sucursalId,
        int productoId,
        int? varianteId,
        decimal cantidad,
        int usuarioId,
        int pedidoId,
        string? referenciaPago,
        CancellationToken ct = default)
    {
        if (cantidad <= 0)
            throw new ArgumentException("La cantidad de reserva debe ser positiva.", nameof(cantidad));

        // Aplicar movimiento ReservaOnline (cantidad negativa = salida de stock).
        // El UPDATE condicional dentro de AplicarInternoAsync (WHERE StockActual >= requerido)
        // es la guarda atómica: si otro proceso (venta local u otro checkout) se llevó la
        // última unidad, esto tira InvalidOperationException y nadie vende lo reservado.
        var (stockResultante, movimiento) = await AplicarInternoAsync(
            sucursalId: sucursalId,
            productoId: productoId,
            varianteId: varianteId,
            cantidad: -cantidad, // Negativo = salida
            tipo: TipoMovimientoStock.ReservaOnline,
            usuarioId: usuarioId,
            motivo: "Reserva online para checkout",
            referencia: $"Pedido:{pedidoId}",
            ct: ct);

        // Crear registro de reserva vinculado al movimiento recién creado
        var reserva = new ReservaStock
        {
            SucursalId = sucursalId,
            ProductoId = productoId,
            VarianteId = varianteId,
            Cantidad = cantidad,
            Estado = EstadoReservaStock.Activa,
            VenceUtc = DateTime.UtcNow.AddMinutes(_options.MinutosReserva),
            PedidoId = pedidoId,
            MovimientoStockId = movimiento.Id,
            ReferenciaPago = referenciaPago?.Trim(),
            Creado = DateTime.UtcNow
        };
        _db.ReservasStock.Add(reserva);
        await _db.SaveChangesAsync(ct);

        _logger.LogInformation("Reserva stock creada: ReservaId={ReservaId}, Producto={ProductoId}, Variante={VarianteId}, Cantidad={Cantidad}, VenceUtc={VenceUtc}, StockResultante={StockResultante}",
            reserva.Id, productoId, varianteId, cantidad, reserva.VenceUtc, stockResultante);

        return (reserva, stockResultante);
    }

    /// <summary>
    /// Confirma una reserva (pago aprobado).
    /// Cambia el movimiento ReservaOnline → Venta (actualiza Tipo y Referencia).
    /// Actualiza ReservaStock.Estado = Confirmada.
    /// Retorna true si se confirmó, false si ya estaba confirmada/liberada.
    /// </summary>
    public async Task<bool> ConfirmarReservaAsync(int reservaId, string referenciaPago, int usuarioId, CancellationToken ct = default)
    {
        // Reclamo atómico: solo una transacción puede pasar la reserva de Activa → Confirmada.
        // Seguro ante webhooks concurrentes / varias instancias (idempotencia real).
        // Si ya hay una transacción ambiente (ej: webhook), nos unimos y NO hacemos commit acá.
        var ownsTx = _db.Database.CurrentTransaction is null;
        await using var tx = ownsTx ? await _db.Database.BeginTransactionAsync(ct) : null;

        var reclamada = await _db.ReservasStock
            .IgnoreQueryFilters()
            .Where(r => r.Id == reservaId && r.Estado == EstadoReservaStock.Activa)
            .ExecuteUpdateAsync(s => s
                .SetProperty(r => r.Estado, EstadoReservaStock.Confirmada)
                .SetProperty(r => r.ReferenciaPago, referenciaPago.Trim())
                .SetProperty(r => r.Actualizado, DateTime.UtcNow), ct);

        if (reclamada == 0)
        {
            // Ya estaba confirmada/liberada/vencida: idempotente
            if (ownsTx) await tx!.CommitAsync(ct);
            _logger.LogWarning("Intento confirmar reserva no activa: ReservaId={ReservaId}", reservaId);
            return false;
        }

        var reserva = await _db.ReservasStock
            .IgnoreQueryFilters()
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.Id == reservaId, ct);

        if (reserva is null)
            throw new InvalidOperationException($"Reserva {reservaId} no encontrada.");

        // Actualizar movimiento: ReservaOnline → Venta (el stock YA se descontó al reservar;
        // acá solo se reclasifica el movimiento, nunca se descuenta dos veces).
        if (reserva.MovimientoStockId is int movId)
        {
            await _db.MovimientosStock
                .Where(m => m.Id == movId)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(m => m.Tipo, TipoMovimientoStock.Venta)
                    .SetProperty(m => m.Referencia, $"Venta:Pago-{referenciaPago.Trim()}")
                    .SetProperty(m => m.Actualizado, DateTime.UtcNow), ct);
        }

        if (ownsTx) await tx!.CommitAsync(ct);
        await RefrescarReservaTrackeadaAsync(reservaId, ct);

        _logger.LogInformation("Reserva confirmada: ReservaId={ReservaId}, ReferenciaPago={ReferenciaPago}", reservaId, referenciaPago);
        return true;
    }

    /// <summary>
    /// Libera una reserva (vencida, cancelada, o pago rechazado).
    /// Aplica movimiento LiberacionReserva (cantidad positiva = entrada de stock).
    /// Actualiza ReservaStock.Estado = Liberada.
    /// Retorna true si se liberó, false si ya estaba liberada/confirmada.
    /// </summary>
    public async Task<bool> LiberarReservaAsync(int reservaId, string motivo, int usuarioId, CancellationToken ct = default)
    {
        // Reclamo atómico: solo una transacción puede pasar la reserva de Activa → Liberada
        // (UPDATE condicional con WHERE Estado='Activa'). Seguro ante varias instancias.
        // Si ya hay una transacción ambiente (ej: webhook), nos unimos y NO hacemos commit acá.
        var ownsTx = _db.Database.CurrentTransaction is null;
        await using var tx = ownsTx ? await _db.Database.BeginTransactionAsync(ct) : null;

        var reserva = await _db.ReservasStock
            .IgnoreQueryFilters()
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.Id == reservaId, ct);

        if (reserva is null)
            throw new InvalidOperationException($"Reserva {reservaId} no encontrada.");

        var reclamada = await _db.ReservasStock
            .IgnoreQueryFilters()
            .Where(r => r.Id == reservaId && r.Estado == EstadoReservaStock.Activa)
            .ExecuteUpdateAsync(s => s
                .SetProperty(r => r.Estado, EstadoReservaStock.Liberada)
                .SetProperty(r => r.Actualizado, DateTime.UtcNow), ct);

        if (reclamada == 0)
        {
            // Ya estaba liberada/confirmada: idempotente
            if (ownsTx) await tx!.CommitAsync(ct);
            _logger.LogWarning("Intento liberar reserva no activa: ReservaId={ReservaId}", reservaId);
            return false;
        }

        // Aplicar movimiento LiberacionReserva (cantidad positiva = restaura stock)
        await AplicarAsync(
            sucursalId: reserva.SucursalId,
            productoId: reserva.ProductoId,
            varianteId: reserva.VarianteId,
            cantidad: reserva.Cantidad, // Positivo = entrada
            tipo: TipoMovimientoStock.LiberacionReserva,
            usuarioId: usuarioId,
            motivo: motivo,
            referencia: $"Reserva:{reservaId}",
            ct: ct);

        // Si el pedido quedó sin reservas activas y seguía pendiente → Cancelado
        if (reserva.PedidoId is int pedidoId)
        {
            var pedido = await _db.Pedidos
                .IgnoreQueryFilters()
                .FirstOrDefaultAsync(p => p.Id == pedidoId, ct);

            if (pedido is not null && pedido.Estado == EstadoPedido.Pendiente)
            {
                var quedanActivas = await _db.ReservasStock
                    .IgnoreQueryFilters()
                    .AnyAsync(r => r.PedidoId == pedidoId && r.Estado == EstadoReservaStock.Activa, ct);

                if (!quedanActivas)
                {
                    pedido.Estado = EstadoPedido.Cancelado;
                    pedido.Actualizado = DateTime.UtcNow;
                }
            }
        }

        await _db.SaveChangesAsync(ct);
        if (ownsTx) await tx!.CommitAsync(ct);

        // Refrescar la entidad trackeada (si el llamador la tenía cargada) para que
        // no quede con el estado viejo en memoria.
        await RefrescarReservaTrackeadaAsync(reservaId, ct);


        _logger.LogInformation("Reserva liberada: ReservaId={ReservaId}, Motivo={Motivo}", reservaId, motivo);
        return true;
    }

    /// <summary>
    /// Libera reservas vencidas (BackgroundService lo llama cada minuto).
    /// Seguro ante varias instancias: UPDATE atómico con RETURNING reclama las filas
    /// (Estado='Activa' AND VenceUtc &lt; now) en UNA sentencia; solo una instancia gana.
    /// Retorna lista de reservas liberadas.
    /// </summary>
    public async Task<List<ReservaStock>> LiberarReservasVencidasAsync(int usuarioSistemaId, CancellationToken ct = default)
    {
        var ahora = DateTime.UtcNow;

        // 1) Reclamo atómico multi-instancia: UPDATE ... WHERE Estado='Activa' AND VenceUtc < now RETURNING Id
        var idsReclamadas = new List<int>();
        await using (var tx = await _db.Database.BeginTransactionAsync(ct))
        {
            var conn = _db.Database.GetDbConnection();
            await using var cmd = conn.CreateCommand();
            cmd.Transaction = (NpgsqlTransaction?)_db.Database.CurrentTransaction!.GetDbTransaction();
            cmd.CommandText = """
                UPDATE "ReservasStock"
                SET "Estado" = 'Vencida', "Actualizado" = @ahora
                WHERE "Estado" = 'Activa' AND "VenceUtc" < @ahora
                RETURNING "Id";
                """;
            var p = cmd.CreateParameter();
            p.ParameterName = "@ahora";
            p.Value = ahora;
            cmd.Parameters.Add(p);

            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
                idsReclamadas.Add(reader.GetInt32(0));
            await reader.DisposeAsync(); // cerrar antes del commit (si no: "command already in progress")

            await tx.CommitAsync(ct);
        }

        var liberadas = new List<ReservaStock>();

        // 2) Por cada reserva reclamada, aplicar el movimiento LiberacionReserva y marcar Liberada
        foreach (var id in idsReclamadas)
        {
            try
            {
                var reserva = await _db.ReservasStock
                    .IgnoreQueryFilters()
                    .AsNoTracking()
                    .FirstOrDefaultAsync(r => r.Id == id, ct);

                if (reserva is null || reserva.Estado != EstadoReservaStock.Vencida)
                    continue; // otra instancia ya la procesó

                await using var tx = await _db.Database.BeginTransactionAsync(ct);

                // Aplicar movimiento LiberacionReserva (restaura stock)
                await AplicarAsync(
                    sucursalId: reserva.SucursalId,
                    productoId: reserva.ProductoId,
                    varianteId: reserva.VarianteId,
                    cantidad: reserva.Cantidad,
                    tipo: TipoMovimientoStock.LiberacionReserva,
                    usuarioId: usuarioSistemaId,
                    motivo: "Vencimiento automático (BackgroundService)",
                    referencia: $"Reserva:{id}",
                    ct: ct);

                // Pasar Vencida → Liberada (doble chequeo atómico por si otra instancia avanzó)
                var actualizada = await _db.ReservasStock
                    .IgnoreQueryFilters()
                    .Where(r => r.Id == id && r.Estado == EstadoReservaStock.Vencida)
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(r => r.Estado, EstadoReservaStock.Liberada)
                        .SetProperty(r => r.Actualizado, DateTime.UtcNow), ct);

                if (actualizada == 0)
                {
                    await tx.RollbackAsync(ct); // otra instancia la agarró: no tocamos el stock
                    continue;
                }

                // Pedido pendiente sin reservas activas → Cancelado
                if (reserva.PedidoId is int pedidoId)
                {
                    var pedido = await _db.Pedidos
                        .IgnoreQueryFilters()
                        .FirstOrDefaultAsync(p => p.Id == pedidoId, ct);

                    if (pedido is not null && pedido.Estado == EstadoPedido.Pendiente)
                    {
                        var quedanActivas = await _db.ReservasStock
                            .IgnoreQueryFilters()
                            .AnyAsync(r => r.PedidoId == pedidoId && r.Estado == EstadoReservaStock.Activa, ct);

                        if (!quedanActivas)
                        {
                            pedido.Estado = EstadoPedido.Cancelado;
                            pedido.Actualizado = DateTime.UtcNow;
                        }
                    }
                }

                await _db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);

                // Refrescar entidad trackeada si existe (tests la leen después con el mismo contexto)
                await RefrescarReservaTrackeadaAsync(id, ct);


                liberadas.Add(new ReservaStock
                {
                    Id = reserva.Id,
                    SucursalId = reserva.SucursalId,
                    ProductoId = reserva.ProductoId,
                    VarianteId = reserva.VarianteId,
                    Cantidad = reserva.Cantidad,
                    Estado = EstadoReservaStock.Liberada,
                    VenceUtc = reserva.VenceUtc,
                    PedidoId = reserva.PedidoId,
                    MovimientoStockId = reserva.MovimientoStockId,
                    ReferenciaPago = reserva.ReferenciaPago,
                    Creado = reserva.Creado,
                    Actualizado = DateTime.UtcNow
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error liberando reserva vencida {ReservaId}", id);
            }
        }

        if (liberadas.Count > 0)
        {
            _logger.LogInformation("Liberadas {Count} reservas vencidas", liberadas.Count);
        }

        return liberadas;
    }

    /// <summary>
    /// ExecuteUpdate escribe directo en la base y NO toca las entidades que el DbContext ya tiene en memoria.
    /// Si el llamador (webhook, test) tenía cargada esa reserva, la recargamos desde la base para que no quede
    /// con el estado viejo y un SaveChanges posterior no la pise.
    /// </summary>
    private async Task RefrescarReservaTrackeadaAsync(int reservaId, CancellationToken ct)
    {
        foreach (var entry in _db.ChangeTracker.Entries<ReservaStock>().Where(e => e.Entity.Id == reservaId).ToList())
            await entry.ReloadAsync(ct);
    }

    /// <summary>
    /// Verifica si el stock resultante cruzó el mínimo y notifica UNA sola vez por cruce.
    /// Usa caché en memoria (_stockMinimoNotificado) para evitar duplicados.
    /// </summary>
    private async Task VerificarYNotificarStockMinimoAsync(
        int sucursalId, int productoId, int? varianteId, decimal stockResultante, CancellationToken ct)
    {
        // Obtener StockMinimo y nombres
        string productoNombre;
        string? varianteNombre;
        decimal stockMinimo;

        if (varianteId.HasValue)
        {
            var variante = await _db.Variantes
                .AsNoTracking()
                .Where(v => v.Id == varianteId.Value && v.ProductoId == productoId)
                .Select(v => new { VarianteNombre = v.Nombre, v.StockMinimo, ProductoNombre = v.Producto!.Nombre })
                .FirstOrDefaultAsync(ct);

            if (variante is null) return;
            productoNombre = variante.ProductoNombre;
            varianteNombre = variante.VarianteNombre;
            stockMinimo = variante.StockMinimo;
        }
        else
        {
            var producto = await _db.Productos
                .AsNoTracking()
                .Where(p => p.Id == productoId && p.SucursalId == sucursalId)
                .Select(p => new { p.Nombre, p.StockMinimo })
                .FirstOrDefaultAsync(ct);

            if (producto is null) return;
            productoNombre = producto.Nombre;
            varianteNombre = null;
            stockMinimo = producto.StockMinimo;
        }

        // Si stock está en o por debajo del mínimo Y no hemos notificado este cruce aún
        var key = $"{productoId}:{varianteId.GetValueOrDefault(0)}";
        if (stockResultante <= stockMinimo && !_stockMinimoNotificado.ContainsKey(key))
        {
            _stockMinimoNotificado.TryAdd(key, true);
            
            await _notifications.EnqueueStockMinimoAsync(
                sucursalId, productoId, varianteId, stockResultante, stockMinimo,
                productoNombre, varianteNombre, ct);
            
            _logger.LogWarning("Stock mínimo alcanzado (cruce): Producto={ProductoId}, Variante={VarianteId}, Stock={Stock}, Minimo={Minimo}",
                productoId, varianteId, stockResultante, stockMinimo);
        }
    }

    /// <summary>
    /// Limpia el flag de notificación cuando el stock sube por encima del mínimo.
    /// Permite notificar de nuevo si vuelve a bajar.
    /// </summary>
    private void LimpiarFlagStockMinimo(int productoId, int? varianteId)
    {
        var key = $"{productoId}:{varianteId.GetValueOrDefault(0)}";
        _stockMinimoNotificado.TryRemove(key, out _);
    }
}
