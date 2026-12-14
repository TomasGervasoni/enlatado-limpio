using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Npgsql;

namespace Ecommerce.Data;

// Solo para las herramientas de diseño (dotnet ef migrations add / database update).
// La connection string y la sucursal vienen de variables de entorno: NUNCA hardcodear
// contraseñas en archivos del repo. Para scaffoldear una migración EF ni siquiera
// abre la conexión, solo construye el modelo; por eso el fallback no lleva Password.
public class AppDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    // Implementación simple de ICurrentSucursal para design-time (migraciones EF)
    private sealed class DesignTimeCurrentSucursal : ICurrentSucursal
    {
        public int SucursalId { get; }
        public DesignTimeCurrentSucursal(int sucursalId) => SucursalId = sucursalId;
    }

    public AppDbContext CreateDbContext(string[] args)
    {
        var connectionString =
            Environment.GetEnvironmentVariable("ENLATADO_CONNECTION_STRING")
            ?? "Host=localhost;Database=enlatado;Username=enlatado";

        // EnableDynamicJson es OBLIGATORIO en Npgsql 8 para LEER columnas jsonb como
        // Dictionary<string,string> (Atributos). Sin esto la migración escribe bien,
        // pero materializar un Producto tira InvalidCastException. El registro de
        // servicios de la Api (cuando exista) tiene que usar el mismo builder.
        var dataSource = new NpgsqlDataSourceBuilder(connectionString)
            .EnableDynamicJson()
            .Build();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(dataSource)
            .Options;

        var sucursalId = int.TryParse(
            Environment.GetEnvironmentVariable("ENLATADO_SUCURSAL_ID"), out var id)
            ? id
            : 0;

        var currentSucursal = new DesignTimeCurrentSucursal(sucursalId);
        return new AppDbContext(options, currentSucursal);
    }
}
