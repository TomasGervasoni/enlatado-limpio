namespace Ecommerce.Domain.Entities;

public class Usuario : IAuditable
{
    public int Id { get; set; }
    public int EmpresaId { get; set; }
    public Empresa Empresa { get; set; } = null!;
    public int? SucursalId { get; set; }
    public Sucursal? Sucursal { get; set; }
    public string Email { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public string NombreCompleto { get; set; } = "";
    public RolTipo Rol { get; set; } = RolTipo.Vendedor;
    public bool Activo { get; set; } = true;
    public bool Requiere2FA { get; set; }
    public DateTime? UltimoLogin { get; set; }
    public DateTime Creado { get; set; } = DateTime.UtcNow;
    public DateTime? Actualizado { get; set; }
    public ICollection<RefreshToken> RefreshTokens { get; set; } = new List<RefreshToken>();
    public TotpSecret? TotpSecret { get; set; }
}

public enum RolTipo { SuperAdmin, Admin, Vendedor, Cajero, Contador }

public class Cliente : ITenantEntity, IAuditable
{
    public int Id { get; set; }
    public int SucursalId { get; set; }
    public Sucursal Sucursal { get; set; } = null!;
    public string? Documento { get; set; }
    public string Nombre { get; set; } = "";
    public string? Email { get; set; }
    public string? Telefono { get; set; }
    public string? Direccion { get; set; }
    public DateTime? FechaNacimiento { get; set; }
    public decimal SaldoCuentaCorriente { get; set; }
    public int PuntosFidelidad { get; set; }
    public bool Activo { get; set; } = true;
    public DateTime Creado { get; set; } = DateTime.UtcNow;
    public DateTime? Actualizado { get; set; }
    public ICollection<Venta> Ventas { get; set; } = new List<Venta>();
    public ICollection<CuentaCorrienteMovimiento> CtaCteMovimientos { get; set; } = new List<CuentaCorrienteMovimiento>();
}

public class Venta : ITenantEntity, IAuditable
{
    public int Id { get; set; }
    public int SucursalId { get; set; }
    public Sucursal Sucursal { get; set; } = null!;
    public int? ClienteId { get; set; }
    public Cliente? Cliente { get; set; }
    public int? UsuarioId { get; set; } // Nullable: ventas online no tienen vendedor asignado
    public Usuario? Usuario { get; set; }
    public int CajaId { get; set; }
    public Caja Caja { get; set; } = null!;
    public DateTime Fecha { get; set; } = DateTime.UtcNow;
    public decimal Subtotal { get; set; }
    public decimal Descuento { get; set; }
    public decimal Total { get; set; }
    public EstadoVenta Estado { get; set; } = EstadoVenta.Pendiente;
    public string? Observaciones { get; set; }
    public DateTime Creado { get; set; } = DateTime.UtcNow;
    public DateTime? Actualizado { get; set; }
    public ICollection<VentaDetalle> Detalles { get; set; } = new List<VentaDetalle>();
    public ICollection<Pago> Pagos { get; set; } = new List<Pago>();
    public FacturaArca? FacturaArca { get; set; }
}
public enum EstadoVenta { Pendiente, Confirmada, Cancelada, Devuelta }

public class VentaDetalle : ITenantEntity
{
    public int Id { get; set; }
    public int SucursalId { get; set; }
    public int VentaId { get; set; }
    public Venta Venta { get; set; } = null!;
    public int ProductoId { get; set; }
    public Producto Producto { get; set; } = null!;
    public int? VarianteId { get; set; }
    public Variante? Variante { get; set; }
    public decimal Cantidad { get; set; }
    public decimal PrecioUnitario { get; set; }
    public decimal CostoUnitario { get; set; }
    public decimal Descuento { get; set; }
    public decimal Subtotal { get; set; }
    public decimal AlicuotaIva { get; set; } = 21m;
}

public class Pago : ITenantEntity
{
    public int Id { get; set; }
    public int SucursalId { get; set; }
    public int? VentaId { get; set; } // Nullable: pagos tardíos sin stock (ADevolver) no tienen venta asociada
    public Venta? Venta { get; set; }
    public MedioPago Medio { get; set; }
    public decimal Monto { get; set; }
    public string? ReferenciaExterna { get; set; }
    public EstadoPago Estado { get; set; } = EstadoPago.Pendiente;
    public DateTime Fecha { get; set; } = DateTime.UtcNow;
    public Dictionary<string, string> Metadatos { get; set; } = new();
}
public enum MedioPago { Efectivo, MercadoPago, Toque, Transferencia, TarjetaDebito, TarjetaCredito, Cheque, CuentaCorriente }
public enum EstadoPago { Pendiente, Aprobado, Rechazado, Devuelto }

public class FacturaArca : ITenantEntity
{
    public int Id { get; set; }
    public int SucursalId { get; set; }
    public int VentaId { get; set; }
    public Venta Venta { get; set; } = null!;
    public long Cae { get; set; }
    public DateTime VencimientoCae { get; set; }
    public int PuntoVenta { get; set; }
    public int NumeroComprobante { get; set; }
    public ComprobanteTipo Tipo { get; set; }
    public EstadoFacturaArca Estado { get; set; } = EstadoFacturaArca.Pendiente;
    public string? Observaciones { get; set; }
    public string? XmlRequest { get; set; }
    public string? XmlResponse { get; set; }
    public string? PdfUrl { get; set; }
    public DateTime Autorizada { get; set; } = DateTime.UtcNow;
}
public enum EstadoFacturaArca { Pendiente, Autorizada, Rechazada }
public enum ComprobanteTipo { FacturaA = 1, FacturaB = 6, FacturaC = 11, NotaCreditoA = 3, NotaCreditoB = 8, NotaCreditoC = 13 }

public class Caja : ITenantEntity
{
    public int Id { get; set; }
    public int SucursalId { get; set; }
    public Sucursal Sucursal { get; set; } = null!;
    public string Nombre { get; set; } = "";
    public bool Activa { get; set; } = true;
    public ICollection<Venta> Ventas { get; set; } = new List<Venta>();
    public ICollection<MovimientoCaja> Movimientos { get; set; } = new List<MovimientoCaja>();
    public ICollection<ArqueoCaja> Arqueos { get; set; } = new List<ArqueoCaja>();
}

public class MovimientoCaja : ITenantEntity, IAuditable
{
    public int Id { get; set; }
    public int SucursalId { get; set; }
    public int CajaId { get; set; }
    public Caja Caja { get; set; } = null!;
    public int UsuarioId { get; set; }
    public Usuario Usuario { get; set; } = null!;
    public string Tipo { get; set; } = "";
    public string Descripcion { get; set; } = "";
    public MedioPago? MedioPago { get; set; }
    public decimal Monto { get; set; }
    public DateTime Fecha { get; set; } = DateTime.UtcNow;
    public DateTime Creado { get; set; } = DateTime.UtcNow;
    public DateTime? Actualizado { get; set; }
}

public class ArqueoCaja : ITenantEntity, IAuditable
{
    public int Id { get; set; }
    public int SucursalId { get; set; }
    public int CajaId { get; set; }
    public Caja Caja { get; set; } = null!;
    public int UsuarioId { get; set; }
    public Usuario Usuario { get; set; } = null!;
    public DateTime Apertura { get; set; }
    public DateTime? Cierre { get; set; }
    public decimal EfectivoInicial { get; set; }
    public decimal EfectivoFinal { get; set; }
    public decimal EfectivoSistema { get; set; }
    public decimal Diferencia { get; set; }
    public string? Observaciones { get; set; }
    public EstadoArqueo Estado { get; set; } = EstadoArqueo.Abierto;
    public DateTime Creado { get; set; } = DateTime.UtcNow;
    public DateTime? Actualizado { get; set; }
}
public enum EstadoArqueo { Abierto, Cerrado, ConDiferencia }

public class Proveedor : ITenantEntity, IAuditable
{
    public int Id { get; set; }
    public int SucursalId { get; set; }
    public Sucursal Sucursal { get; set; } = null!;
    public string Nombre { get; set; } = "";
    public string? Cuit { get; set; }
    public string? Email { get; set; }
    public string? Telefono { get; set; }
    public string? Direccion { get; set; }
    public bool Activo { get; set; } = true;
    public DateTime Creado { get; set; } = DateTime.UtcNow;
    public DateTime? Actualizado { get; set; }
    public ICollection<Compra> Compras { get; set; } = new List<Compra>();
}

public class Compra : ITenantEntity, IAuditable
{
    public int Id { get; set; }
    public int SucursalId { get; set; }
    public Sucursal Sucursal { get; set; } = null!;
    public int ProveedorId { get; set; }
    public Proveedor Proveedor { get; set; } = null!;
    public DateTime Fecha { get; set; } = DateTime.UtcNow;
    public decimal Total { get; set; }
    public EstadoCompra Estado { get; set; } = EstadoCompra.Pendiente;
    public ICollection<CompraDetalle> Detalles { get; set; } = new List<CompraDetalle>();
    public DateTime Creado { get; set; } = DateTime.UtcNow;
    public DateTime? Actualizado { get; set; }
}
public enum EstadoCompra { Pendiente, Recibida, Facturada, Cancelada }

public class CompraDetalle : ITenantEntity
{
    public int Id { get; set; }
    public int SucursalId { get; set; }
    public int CompraId { get; set; }
    public Compra Compra { get; set; } = null!;
    public int ProductoId { get; set; }
    public Producto Producto { get; set; } = null!;
    public int? VarianteId { get; set; }
    public Variante? Variante { get; set; }
    public decimal Cantidad { get; set; }
    public decimal CantidadSolicitada { get; set; }
    public decimal CantidadRecibida { get; set; }
    public decimal PrecioUnitario { get; set; }
    public decimal Subtotal { get; set; }
}

// Tipos de movimiento de stock (p7a)
public enum TipoMovimientoStock
{
    Venta,
    Ingreso,
    Ajuste,
    Devolucion,
    Cambio,
    ReservaOnline,
    LiberacionReserva,
    ConteoFisico
}

public class MovimientoStock : ITenantEntity, IAuditable
{
    public int Id { get; set; }
    public int SucursalId { get; set; }
    public int ProductoId { get; set; }
    public Producto Producto { get; set; } = null!;
    public int? VarianteId { get; set; }
    public Variante? Variante { get; set; }
    public decimal Cantidad { get; set; } // + ingresa, - sale
    public TipoMovimientoStock Tipo { get; set; }
    public decimal StockResultante { get; set; } // Stock después de aplicar el movimiento
    public int? UsuarioId { get; set; } // Nullable para operaciones de sistema (checkout anónimo, BackgroundService)
    public Usuario? Usuario { get; set; }
    public DateTime FechaUtc { get; set; } = DateTime.UtcNow;
    
    // Motivo obligatorio para Ajuste y ConteoFisico
    public string? Motivo { get; set; }
    
    // Referencia: VentaId, CompraId, PagoId, etc. (formato "Venta:123", "Compra:456")
    public string? Referencia { get; set; }
    
    // Auditoría (IAuditable)
    public DateTime Creado { get; set; } = DateTime.UtcNow;
    public DateTime? Actualizado { get; set; }
}

// Alertas de stock (p7a): stock negativo, discrepancia suma movimientos vs stock real, etc.
public class Alerta : ITenantEntity, IAuditable
{
    public int Id { get; set; }
    public int SucursalId { get; set; }
    public string Tipo { get; set; } = ""; // Ej: "StockNegativo", "DiscrepanciaStock", "StockBajoMinimo", "PagoTardioSinStock"
    public string Mensaje { get; set; } = "";
    public DateTime FechaUtc { get; set; } = DateTime.UtcNow;
    public bool Leida { get; set; } = false;
    
    // Auditoría (IAuditable)
    public DateTime Creado { get; set; } = DateTime.UtcNow;
    public DateTime? Actualizado { get; set; }
}

// Estado de una reserva de stock para pedidos online (p7c)
public enum EstadoReservaStock
{
    Activa,       // Reserva creada, stock descontado, venciendo en VenceUtc
    Confirmada,   // Pago aprobado, reserva convertida en venta
    Liberada,     // Reserva liberada (vencida o cancelada), stock restaurado
    Vencida       // Expiró sin confirmar (BackgroundService la marca y libera)
}

// Reserva de stock para pedidos online (p7c)
// La reserva DESCUENTA StockActual vía movimiento ReservaOnline (Opción A).
// Disponible = StockActual (ya incluye reservas activas restadas).
// Al confirmar pago: movimiento cambia a Venta, reserva → Confirmada.
// Al vencer/cancelar: movimiento LiberacionReserva restaura stock, reserva → Liberada.
public class ReservaStock : ITenantEntity, IAuditable
{
    public int Id { get; set; }
    public int SucursalId { get; set; }
    public int ProductoId { get; set; }
    public Producto Producto { get; set; } = null!;
    public int? VarianteId { get; set; }
    public Variante? Variante { get; set; }
    public decimal Cantidad { get; set; }
    public EstadoReservaStock Estado { get; set; } = EstadoReservaStock.Activa;
    public DateTime VenceUtc { get; set; } // Cuándo expira la reserva (configurable Stock:MinutosReserva)
    public int? PedidoId { get; set; }
    public Pedido? Pedido { get; set; }
    public int? MovimientoStockId { get; set; } // Movimiento ReservaOnline que descontó el stock
    public MovimientoStock? MovimientoStock { get; set; }
    public string? ReferenciaPago { get; set; } // payment_id de MercadoPago u otro proveedor
    
    // Auditoría (IAuditable)
    public DateTime Creado { get; set; } = DateTime.UtcNow;
    public DateTime? Actualizado { get; set; }
}

// ============================================================
// CONTEO FÍSICO (p7d)
// ============================================================

// Estado de una sesión de conteo físico
public enum EstadoConteoFisico
{
    Abierta,    // Se están escaneando items
    Cerrada,    // Se cerró y aplicaron ajustes
    Cancelada   // Se canceló sin aplicar ajustes
}

// Sesión de conteo físico por sucursal
// Se van sumando escaneos; al cerrar compara con el sistema y muestra diferencias
public class ConteoFisico : ITenantEntity, IAuditable
{
    public int Id { get; set; }
    public int SucursalId { get; set; }
    public Sucursal Sucursal { get; set; } = null!;
    public int UsuarioId { get; set; } // Quién abrió el conteo
    public Usuario Usuario { get; set; } = null!;
    public DateTime FechaApertura { get; set; } = DateTime.UtcNow;
    public DateTime? FechaCierre { get; set; }
    public EstadoConteoFisico Estado { get; set; } = EstadoConteoFisico.Abierta;
    public string? Observaciones { get; set; }

    // Stock del sistema al momento de cerrar (snapshot para comparar contra ventas durante el conteo)
    // JSON serializado: [{ProductoId, VarianteId?, StockSistema}]
    public string StockSnapshotJson { get; set; } = "[]";

    // Auditoría (IAuditable)
    public DateTime Creado { get; set; } = DateTime.UtcNow;
    public DateTime? Actualizado { get; set; }

    // Navegación
    public ICollection<ConteoFisicoItem> Items { get; set; } = new List<ConteoFisicoItem>();
}

// Item escaneado durante un conteo físico
// Se van acumulando cantidades por variante/producto
public class ConteoFisicoItem : ITenantEntity, IAuditable
{
    public int Id { get; set; }
    public int SucursalId { get; set; }
    public int ConteoFisicoId { get; set; }
    public ConteoFisico ConteoFisico { get; set; } = null!;
    public int ProductoId { get; set; }
    public Producto Producto { get; set; } = null!;
    public int? VarianteId { get; set; }
    public Variante? Variante { get; set; }
    public decimal CantidadContada { get; set; } // Lo que se contó físicamente (se va sumando)
    public decimal StockSistema { get; set; } // Stock del sistema al momento del escaneo (para detectar ventas durante conteo)
    public decimal Diferencia => CantidadContada - StockSistema; // Positivo = sobra, Negativo = falta

    // Auditoría (IAuditable)
    public DateTime Creado { get; set; } = DateTime.UtcNow;
    public DateTime? Actualizado { get; set; }
}

// Resultado de diferencia al cerrar conteo
public sealed record ConteoFisicoDiferencia(
    int ProductoId,
    string ProductoNombre,
    int? VarianteId,
    string? VarianteNombre,
    string? Talle,
    string? Color,
    decimal StockSistema,
    decimal CantidadContada,
    decimal Diferencia // Positivo = sobra, Negativo = falta
);

// Ajuste de conteo físico a aplicar (con motivo obligatorio)
public sealed record ConteoFisicoAjuste(
    int ProductoId,
    int? VarianteId,
    decimal Diferencia, // Cantidad a ajustar (puede ser + o -)
    string Motivo // Obligatorio
);

// ============================================================
// CAMBIO DE TALLE (p7d)
// ============================================================

// Cambio de talle: devolución variante A + venta variante B en una operación atómica
public class CambioTalle : ITenantEntity, IAuditable
{
    public int Id { get; set; }
    public int SucursalId { get; set; }
    public Sucursal Sucursal { get; set; } = null!;
    public int UsuarioId { get; set; }
    public Usuario Usuario { get; set; } = null!;
    public DateTime Fecha { get; set; } = DateTime.UtcNow;

    // Variante devuelta (entra stock)
    public int VarianteDevueltaId { get; set; }
    public Variante VarianteDevuelta { get; set; } = null!;
    public decimal CantidadDevuelta { get; set; }
    public decimal PrecioDevuelta { get; set; }

    // Variante vendida (sale stock)
    public int VarianteVendidaId { get; set; }
    public Variante VarianteVendida { get; set; } = null!;
    public decimal CantidadVendida { get; set; }
    public decimal PrecioVendida { get; set; }

    // Diferencia de precio: positivo = cliente paga más, negativo = a favor cliente
    public decimal DiferenciaPrecio { get; set; }

    // Referencias a movimientos de stock creados
    public int MovimientoDevolucionId { get; set; }
    public MovimientoStock MovimientoDevolucion { get; set; } = null!;
    public int MovimientoVentaId { get; set; }
    public MovimientoStock MovimientoVenta { get; set; } = null!;

    public string? Observaciones { get; set; }

    // Auditoría (IAuditable)
    public DateTime Creado { get; set; } = DateTime.UtcNow;
    public DateTime? Actualizado { get; set; }
}

// DTO para request de cambio de talle
public sealed record CambioTalleRequest(
    int VarianteDevueltaId,
    int VarianteVendidaId,
    decimal Cantidad = 1,
    string? Observaciones = null
);

// Pedido online (p7c)
// Flujo: Checkout crea Pedido (Pendiente) + ReservaStock (Activa) por cada variante.
// Webhook MP aprobado → ReservaStock.Confirmada + se crea Venta + Pago.Aprobado.
// Webhook MP rechazado/cancelado → ReservaStock.Liberada.
// Vencimiento BackgroundService → ReservaStock.Liberada + Alerta si pago tardío sin stock.
public class Pedido : ITenantEntity, IAuditable
{
    public int Id { get; set; }
    public int SucursalId { get; set; }
    public int? ClienteId { get; set; }
    public Cliente? Cliente { get; set; }
    public EstadoPedido Estado { get; set; } = EstadoPedido.Pendiente;
    public decimal Total { get; set; }
    public string ItemsJson { get; set; } = "[]"; // Serializado: [{ProductoId, VarianteId?, Cantidad, PrecioUnitario, Nombre}]
    public List<int> ReservaStockIds { get; set; } = new(); // IDs de reservas asociadas
    public int? PagoId { get; set; }
    public Pago? Pago { get; set; }
    public string? Observaciones { get; set; }
    
    // Auditoría (IAuditable)
    public DateTime Creado { get; set; } = DateTime.UtcNow;
    public DateTime? Actualizado { get; set; }
}

public enum EstadoPedido
{
    Pendiente,      // Esperando pago (reservas activas)
    Confirmado,     // Pago aprobado, venta creada
    Cancelado,      // Cancelado por usuario o pago rechazado (reservas liberadas)
    Devuelto,       // Venta realizada y luego devuelta
    ADevolver       // Pago aprobado llegó tarde (reserva vencida) y no hay stock → alerta dueño, pedido queda para devolución manual
}

public class CuentaCorrienteMovimiento : ITenantEntity, IAuditable
{
    public int Id { get; set; }
    public int SucursalId { get; set; }
    public int ClienteId { get; set; }
    public Cliente Cliente { get; set; } = null!;
    public int? VentaId { get; set; }
    public Venta? Venta { get; set; }
    public decimal Monto { get; set; }
    public string Tipo { get; set; } = "";
    public string? Descripcion { get; set; }
    public DateTime Fecha { get; set; } = DateTime.UtcNow;
    public DateTime Creado { get; set; } = DateTime.UtcNow;
    public DateTime? Actualizado { get; set; }
}

public class RefreshToken : ITenantEntity
{
    public int Id { get; set; }
    public int SucursalId { get; set; }
    public int UsuarioId { get; set; }
    public Usuario Usuario { get; set; } = null!;
    public string TokenHash { get; set; } = "";
    public string? JwtId { get; set; }
    public DateTime Expira { get; set; }
    public DateTime Creado { get; set; } = DateTime.UtcNow;
    public DateTime? Revocado { get; set; }
    public string? RevocadoPor { get; set; }
    public string? ReemplazadoPor { get; set; }
}

public class TotpSecret : ITenantEntity
{
    public int Id { get; set; }
    public int SucursalId { get; set; }
    public int UsuarioId { get; set; }
    public Usuario Usuario { get; set; } = null!;
    public string SecretBase32 { get; set; } = "";
    public bool Verificado { get; set; }
    public DateTime? VerificadoEn { get; set; }
    public int VentanaPermitida { get; set; } = 1;
}

// ============================================================
// WEB PUSH - SUSCRIPCIONES (p7e)
// ============================================================

/// <summary>
/// Suscripción a notificaciones Web Push (VAPID) para un usuario en una sucursal.
/// Guarda el endpoint del push service y las claves de cifrado (p256dh, auth).
/// RFC 8292: https://datatracker.ietf.org/doc/html/rfc8292
/// MDN Push API: https://developer.mozilla.org/en-US/docs/Web/API/Push_API
/// </summary>
public class SuscripcionPush : ITenantEntity, IAuditable
{
    public int Id { get; set; }
    public int SucursalId { get; set; }
    public Sucursal Sucursal { get; set; } = null!;
    public int UsuarioId { get; set; }
    public Usuario Usuario { get; set; } = null!;
    
    // Endpoint del push service (ej. https://fcm.googleapis.com/fcm/send/... o https://updates.push.services.mozilla.com/...)
    public string Endpoint { get; set; } = "";
    
    // Claves de cifrado para el contenido del push (base64url sin padding)
    public string P256dh { get; set; } = "";  // Clave pública ECDH del cliente
    public string Auth { get; set; } = "";    // Secreto de autenticación (16 bytes)
    
    // Auditoría (IAuditable)
    public DateTime Creado { get; set; } = DateTime.UtcNow;
    public DateTime? Actualizado { get; set; }
}

// ============================================================
// IMPORTACIÓN CSV/EXCEL (p7d)
// ============================================================

// Fila de importación de productos/variantes
public sealed record ImportacionFila(
    string Producto,       // Nombre del producto
    string? Talle,         // Talle (ej: "42", "M", "Único")
    string? Color,         // Color (ej: "Rojo", "Negro")
    string? CodigoBarras,  // Código de barras (EAN-13)
    decimal Precio,        // Precio de lista
    decimal Costo,         // Precio de costo
    decimal StockInicial,  // Stock inicial (entra como movimiento Ingreso)
    decimal StockMinimo    // Stock mínimo
);

// Resultado de simulación de importación
public sealed record ImportacionSimulacionResultado(
    bool EsNuevo,                    // true = crea nuevo, false = actualiza existente
    int? ProductoId,                 // ID si ya existe
    int? VarianteId,                 // ID si ya existe
    string ProductoNombre,
    string? Talle,
    string? Color,
    string Accion,                   // "CrearProducto", "CrearVariante", "ActualizarProducto", "ActualizarVariante"
    string? Error                    // null si OK, mensaje de error si falla
);

// Resultado completo de importación (simular o aplicar)
public sealed record ImportacionResultado(
    IReadOnlyList<ImportacionSimulacionResultado> Filas,
    int TotalFilas,
    int FilasOk,
    int FilasError,
    bool ModoSimular // true = solo simulación, false = aplicado
);

// Request de importación
public sealed record ImportacionRequest(
    IReadOnlyList<ImportacionFila> Filas,
    bool Simular = true // true = solo simula, false = aplica
);
