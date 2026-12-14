namespace Ecommerce.Domain.Entities;

// Producto vendible en una sucursal. El stock se guarda por sucursal (SucursalId),
// no en una tabla de stock separada, porque este enlatado es un local por instalación.
//
// REGLA DE STOCK (p7a):
// - Todo producto VENDIBLE tiene al menos una variante "única".
//   * Si TieneVariantes == false: el producto ES su única variante; stock vive en Producto.StockActual.
//   * Si TieneVariantes == true: el stock ÚTIL vive en Variante.StockActual;
//     Producto.StockActual se mantiene en 0 (no se usa para venta).
// - NO se permite editar StockActual a mano: solo cambia vía MovimientoStock (StockService).
public class Producto : ITenantEntity, IAuditable
{
    public int Id { get; set; }
    public int SucursalId { get; set; }
    public Sucursal Sucursal { get; set; } = null!;
    public string Codigo { get; set; } = ""; // SKU / código de barras, único por sucursal (AppDbContext)
    public string Nombre { get; set; } = "";
    public string? Descripcion { get; set; }
    public string? ImagenUrl { get; set; }
    public string? Modelo3dUrl { get; set; } // .glb/.gltf para la UI 3D
    public string? VideoReelUrl { get; set; } // .mp4 vertical <30s
    public decimal PrecioLista { get; set; }
    public decimal PrecioCosto { get; set; }
    public decimal AlicuotaIva { get; set; } = 21m;

    // decimal, NO int: kg y m admiten fracciones (2,5 kg, 3,5 m). Escala 3 en AppDbContext.
    // REGLA: si TieneVariantes==true, este StockActual DEBE ser 0 (stock vive en variantes).
    // Si TieneVariantes==false, este es el stock real del producto.
    public decimal StockActual { get; set; }
    public decimal StockMinimo { get; set; } = 5m;
    public UnidadMedida Unidad { get; set; } = UnidadMedida.Unidad;
    public bool TieneVariantes { get; set; }
    public bool Activo { get; set; } = true;
    public DateTime Creado { get; set; } = DateTime.UtcNow;
    public DateTime? Actualizado { get; set; }

    // Atributos dinámicos por rubro, columna jsonb en PostgreSQL (AppDbContext).
    // string->string a propósito: determinista en seeds y materialización.
    public Dictionary<string, string> Atributos { get; set; } = new();

    // Navegación
    public ICollection<Variante> Variantes { get; set; } = new List<Variante>();
    public ICollection<VentaDetalle> VentasDetalle { get; set; } = new List<VentaDetalle>();
    public ICollection<CompraDetalle> ComprasDetalle { get; set; } = new List<CompraDetalle>();
}

// Multi-unidad de la tarea: u / kg / m / pack, más Litro y Caja de la spec §3.2.
public enum UnidadMedida { Unidad, Kilogramo, Metro, Litro, Pack, Caja }
