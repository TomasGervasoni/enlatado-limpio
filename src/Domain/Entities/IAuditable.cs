namespace Ecommerce.Domain.Entities;

/// <summary>
/// Entidad con auditoría simple de creación/modificación.
/// AppDbContext completa Creado/Actualizado en SaveChanges.
/// </summary>
public interface IAuditable
{
    DateTime Creado { get; set; }
    DateTime? Actualizado { get; set; }
}
