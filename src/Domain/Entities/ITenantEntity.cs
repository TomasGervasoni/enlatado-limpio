namespace Ecommerce.Domain.Entities;

/// <summary>
/// Marca una entidad que pertenece a una sucursal.
/// AppDbContext la usa para aplicar el Global Query Filter por SucursalId.
/// </summary>
public interface ITenantEntity
{
    int SucursalId { get; set; }
}
