namespace Ecommerce.Domain.Entities;

// Variante de un producto: talle, color, medida comercial, etc.
// Sin SucursalId propio: la fuente de verdad es Producto.SucursalId
// (duplicarla acá sería una segunda copia que puede desincronizarse).
public class Variante
{
    public int Id { get; set; }
    public int ProductoId { get; set; }
    public Producto Producto { get; set; } = null!;
    public string Sku { get; set; } = ""; // Único por producto (AppDbContext)
    public string Nombre { get; set; } = ""; // Ej: "Talle 42 / Rojo"
    
    // Columnas explícitas para filtrar y reportar (Atributos queda para extras)
    public string? Talle { get; set; }      // Ej: "42", "M", "Único"
    public string? Color { get; set; }      // Ej: "Rojo", "Negro", "Sin color"
    
    public Dictionary<string, string> Atributos { get; set; } = new(); // Extras: material, género, etc. (jsonb)
    public decimal PrecioExtra { get; set; } // Sobre el precio del padre; puede ser 0
    public decimal StockActual { get; set; } // decimal por el mismo motivo que en Producto
    public decimal StockMinimo { get; set; } = 3m;
    public bool Activa { get; set; } = true;
    
    // Código de barras (nullable hasta que AsignaCodigoVariante lo setea).
    // Hay índice filtrado WHERE CodigoBarras IS NOT NULL para escaneo rápido (AppDbContext);
    // la unicidad POR sucursal se impone en BarcodeService (no en índice, porque Variante
    // no tiene SucursalId propio y un índice único global impediría repetir un EAN de
    // fábrica en otra sucursal).
    public string? CodigoBarras { get; set; }
}
