using Ecommerce.Domain.Entities;
using Microsoft.AspNetCore.Authorization;

namespace Ecommerce.Api.Security;

public enum Permiso
{
    Ventas_Crear, Ventas_Leer, Ventas_Anular, Ventas_Facturar, Stock_Crear, Stock_Leer, Stock_Actualizar, Stock_Ajustar, Stock_Eliminar,
    Productos_Crear, Productos_Leer, Productos_Actualizar, Productos_Eliminar, Variantes_Crear, Variantes_Leer, Variantes_Actualizar, Variantes_Eliminar,
    Clientes_Crear, Clientes_Leer, Clientes_Actualizar, Clientes_Eliminar, Cajas_Abrir, Cajas_Cerrar, Cajas_Arquear, Cajas_Ver,
    Pagos_Crear, Pagos_Leer, Pagos_Reconciliar, Facturacion_Emitir, Facturacion_Ver, Facturacion_Anular, Compras_Crear, Compras_Leer, Compras_Recibir,
    Compras_Facturar, Proveedores_Crear, Proveedores_Leer, Proveedores_Actualizar, Usuarios_Crear, Usuarios_Leer, Usuarios_Actualizar, Usuarios_Eliminar,
    Usuarios_Roles, Reportes_Ver, Reportes_Exportar, Config_Leer, Config_Escribir, Config_Arca, Config_Integraciones
}

public static class Permisos
{
    public static IReadOnlyCollection<string> ForRole(RolTipo role) => role switch
    {
        RolTipo.SuperAdmin => Enum.GetNames<Permiso>(),
        RolTipo.Admin => Enum.GetNames<Permiso>().Where(x => !x.StartsWith("Config_Integraciones", StringComparison.Ordinal)).ToArray(),
        RolTipo.Vendedor => ["Ventas_Crear", "Ventas_Leer", "Ventas_Anular", "Ventas_Facturar", "Clientes_Leer", "Productos_Leer", "Pagos_Crear", "Pagos_Leer"],
        RolTipo.Cajero => ["Ventas_Crear", "Ventas_Leer", "Ventas_Anular", "Ventas_Facturar", "Clientes_Leer", "Clientes_Crear", "Clientes_Actualizar", "Cajas_Abrir", "Cajas_Cerrar", "Cajas_Arquear", "Cajas_Ver", "Pagos_Crear", "Pagos_Leer", "Pagos_Reconciliar", "Productos_Leer"],
        RolTipo.Contador => ["Reportes_Ver", "Reportes_Exportar", "Facturacion_Emitir", "Facturacion_Ver", "Facturacion_Anular", "Compras_Leer", "Pagos_Leer", "Pagos_Reconciliar", "Clientes_Leer"],
        _ => []
    };

    public static void AddPermissionPolicies(this IServiceCollection services)
    {
        services.AddAuthorizationBuilder()
            .AddPolicy("ventas.crear", p => p.RequireClaim("perm", nameof(Permiso.Ventas_Crear)))
            .AddPolicy("ventas.anular", p => p.RequireClaim("perm", nameof(Permiso.Ventas_Anular)))
            .AddPolicy("productos.ver", p => p.RequireClaim("perm", nameof(Permiso.Productos_Leer)))
            .AddPolicy("productos.editar", p => p.RequireClaim("perm", nameof(Permiso.Productos_Crear), nameof(Permiso.Productos_Actualizar), nameof(Permiso.Productos_Eliminar), nameof(Permiso.Stock_Ajustar)))
            .AddPolicy("stock.actualizar", p => p.RequireClaim("perm", nameof(Permiso.Stock_Actualizar)))
            .AddPolicy("compras.ver", p => p.RequireClaim("perm", nameof(Permiso.Compras_Leer), nameof(Permiso.Proveedores_Leer), nameof(Permiso.Reportes_Ver)))
            .AddPolicy("compras.editar", p => p.RequireClaim("perm", nameof(Permiso.Compras_Crear), nameof(Permiso.Compras_Recibir), nameof(Permiso.Proveedores_Crear), nameof(Permiso.Proveedores_Actualizar)))
            .AddPolicy("reportes.ver", p => p.RequireClaim("perm", nameof(Permiso.Reportes_Ver)))
            .AddPolicy("clientes.ver", p => p.RequireClaim("perm", nameof(Permiso.Clientes_Leer)))
            .AddPolicy("clientes.editar", p => p.RequireClaim("perm", nameof(Permiso.Clientes_Crear), nameof(Permiso.Clientes_Actualizar), nameof(Permiso.Clientes_Eliminar)))
            .AddPolicy("caja.operar", p => p.RequireClaim("perm", nameof(Permiso.Cajas_Abrir), nameof(Permiso.Cajas_Cerrar), nameof(Permiso.Cajas_Arquear), nameof(Permiso.Cajas_Ver)))
            .AddPolicy("pagos.crear", p => p.RequireClaim("perm", nameof(Permiso.Pagos_Crear)))
            .AddPolicy("pagos.leer", p => p.RequireClaim("perm", nameof(Permiso.Pagos_Leer)))
            .AddPolicy("pagos.reconciliar", p => p.RequireClaim("perm", nameof(Permiso.Pagos_Reconciliar)))
            .AddPolicy("facturacion.emitir", p => p.RequireClaim("perm", nameof(Permiso.Facturacion_Emitir)))
            .AddPolicy("facturacion.ver", p => p.RequireClaim("perm", nameof(Permiso.Facturacion_Ver)))
            .AddPolicy("arca.config", p => p.RequireClaim("perm", nameof(Permiso.Config_Arca)))
            .AddPolicy("superadmin", p => p.RequireRole(nameof(RolTipo.SuperAdmin)))
            .AddPolicy("admin", p => p.RequireRole(nameof(RolTipo.Admin), nameof(RolTipo.SuperAdmin)));
    }
}
