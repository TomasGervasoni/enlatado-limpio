namespace Ecommerce.Data;

/// <summary>
/// Interfaz para obtener el ID de la sucursal actual en el contexto de la request.
/// Se implementa en la capa Api (HttpTenantContext) y se inyecta en AppDbContext.
/// Esto permite que el Global Query Filter de EF Core use el tenant real en producción.
/// </summary>
public interface ICurrentSucursal
{
    int SucursalId { get; }
}