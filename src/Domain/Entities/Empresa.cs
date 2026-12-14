namespace Ecommerce.Domain.Entities;

// Empresa dueña del sistema enlatado (licencia perpetua o SaaS, spec §1.2).
public class Empresa
{
    public int Id { get; set; }
    public string RazonSocial { get; set; } = "";
    public string Cuit { get; set; } = ""; // Único, ver índice en AppDbContext
    public string? LogoUrl { get; set; }
    public PlanTipo Plan { get; set; } = PlanTipo.SaaS; // Perpetua | SaaS
    public DateTime? PlanExpira { get; set; }
    public bool Activa { get; set; } = true;
    public DateTime Creada { get; set; } = DateTime.UtcNow;

    // Navegación
    public ICollection<Sucursal> Sucursales { get; set; } = new List<Sucursal>();
    public ICollection<Usuario> Usuarios { get; set; } = new List<Usuario>();
}

public enum PlanTipo { Perpetua, SaaS }
