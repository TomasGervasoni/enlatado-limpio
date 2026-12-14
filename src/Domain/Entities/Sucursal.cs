namespace Ecommerce.Domain.Entities;

// Local físico de una empresa. Es el "tenant" del aislamiento por SucursalId (ADR-005).
public class Sucursal
{
    public int Id { get; set; }
    public int EmpresaId { get; set; }
    public Empresa Empresa { get; set; } = null!;
    public string Nombre { get; set; } = "";
    public string? Direccion { get; set; }
    public string? Telefono { get; set; }
    public string? Email { get; set; }
    public int PuntoVentaArca { get; set; } = 1; // 1-9999 para WSFEv1
    public string? CuitArca { get; set; }
    public string CondicionIva { get; set; } = "ResponsableInscripto";
    public string? AmbienteArca { get; set; }
    public string? CertificadoArcaSecretRef { get; set; }
    public string? ClavePrivadaArcaSecretRef { get; set; }
    public bool EsPrincipal { get; set; }
    public bool Activa { get; set; } = true;

    // Navegación
    public ICollection<Producto> Productos { get; set; } = new List<Producto>();
    public ICollection<Usuario> Usuarios { get; set; } = new List<Usuario>();
    public ICollection<Venta> Ventas { get; set; } = new List<Venta>();
    public ICollection<Caja> Cajas { get; set; } = new List<Caja>();
    public ICollection<Cliente> Clientes { get; set; } = new List<Cliente>();
    public ICollection<Proveedor> Proveedores { get; set; } = new List<Proveedor>();
    public ICollection<Compra> Compras { get; set; } = new List<Compra>();
}
