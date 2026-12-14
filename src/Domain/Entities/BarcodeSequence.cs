namespace Ecommerce.Domain.Entities;

/// <summary>
/// Secuencia para generación de códigos de barras internos por sucursal y prefijo.
/// Garantiza unicidad y concurrencia segura usando lock de fila (FOR UPDATE).
/// </summary>
public class BarcodeSequence : ITenantEntity
{
    public int Id { get; set; }
    public int SucursalId { get; set; }
    public Sucursal Sucursal { get; set; } = null!;

    /// <summary>Prefijo GS1 de 2 dígitos (ej. "29" para códigos internos).</summary>
    public string Prefijo { get; set; } = "";

    /// <summary>Último número de secuencia asignado. Inicia en 0.</summary>
    public long UltimoNumero { get; set; } = 0;

    public DateTime Creado { get; set; } = DateTime.UtcNow;
    public DateTime? Actualizado { get; set; }
}