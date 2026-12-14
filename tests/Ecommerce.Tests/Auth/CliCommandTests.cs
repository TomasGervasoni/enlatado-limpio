using System.IO;
using System.Text;
using System.Threading.Tasks;
using Ecommerce.Api.Cli;
using Ecommerce.Api.Security;
using Ecommerce.Data;
using Ecommerce.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Ecommerce.Tests.Auth;

public sealed class CliCommandTests
{
    // Implementación simple de ICurrentSucursal para tests
    private sealed class TestCurrentSucursal : ICurrentSucursal
    {
        public int SucursalId { get; }
        public TestCurrentSucursal(int sucursalId) => SucursalId = sucursalId;
    }

    // DbContext de prueba que ignora propiedades no soportadas por InMemory (Dictionary<string,string>)
    private sealed class TestAppDbContext : AppDbContext
    {
        public TestAppDbContext(DbContextOptions<AppDbContext> options, ICurrentSucursal currentSucursal) : base(options, currentSucursal) { }

        protected override void OnModelCreating(ModelBuilder b)
        {
            base.OnModelCreating(b);
            // InMemory no soporta Dictionary<string,string> - ignorar Metadatos en Pago
            b.Entity<Pago>().Ignore(p => p.Metadatos);
            // También ignorar Atributos (jsonb) en Producto y Variante
            b.Entity<Producto>().Ignore(p => p.Atributos);
            b.Entity<Variante>().Ignore(v => v.Atributos);
        }
    }

    // Helper para crear un DbContext en memoria para tests
    private static TestAppDbContext CreateTestDbContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase("CliTest_" + Guid.NewGuid())
            // Provider interno de EF propio por uso (evita ManyServiceProvidersCreatedWarning en el proceso de tests)
            .UseInternalServiceProvider(Integracion.EfTestInternalProviders.InMemory())
            .Options;
        var currentSucursal = new TestCurrentSucursal(1); // sucursalId = 1 para tests
        var context = new TestAppDbContext(options, currentSucursal);
        // Seed data mínima: empresa y sucursal
        context.Empresas.Add(new Empresa { Id = 1, RazonSocial = "Test SA", Cuit = "20-12345678-9", Plan = PlanTipo.SaaS, Activa = true, Creada = DateTime.UtcNow });
        context.Sucursales.Add(new Sucursal { Id = 1, EmpresaId = 1, Nombre = "Sucursal Test", PuntoVentaArca = 1, EsPrincipal = true, Activa = true });
        context.Sucursales.Add(new Sucursal { Id = 2, EmpresaId = 1, Nombre = "Sucursal 2", PuntoVentaArca = 2, Activa = true });
        context.SaveChanges();
        return context;
    }

    private static IServiceProvider CreateServiceProvider(TestAppDbContext db)
    {
        var services = new ServiceCollection();
        services.AddSingleton<AppDbContext>(db);
        services.AddSingleton<PasswordHasher>();
        services.AddSingleton<ILoggerFactory>(NullLoggerFactory.Instance);
        return services.BuildServiceProvider();
    }

    [Fact]
    public async Task CrearAdminCommand_CreaUsuarioAdmin_ConHashValido()
    {
        // Arrange
        using var db = CreateTestDbContext();
        var services = CreateServiceProvider(db);
        var hasher = services.GetRequiredService<PasswordHasher>();
        var password = "Password-123!";
        var passwordFile = Path.GetTempFileName();
        await File.WriteAllTextAsync(passwordFile, password);

        // Set environment variables
        Environment.SetEnvironmentVariable("ADMIN_EMAIL", "admin@test.invalid");
        Environment.SetEnvironmentVariable("ADMIN_PASSWORD_FILE", passwordFile);
        Environment.SetEnvironmentVariable("ADMIN_SUCURSAL_ID", "1");
        Environment.SetEnvironmentVariable("ADMIN_NOMBRE_COMPLETO", "Admin Test");

        try
        {
            // Act
            var exitCode = await CrearAdminCommand.ExecuteAsync(["crear-admin"], services, NullLogger.Instance);

            // Assert
            Assert.Equal(0, exitCode);

            var user = await db.Usuarios.IgnoreQueryFilters().FirstOrDefaultAsync(u => u.Email == "admin@test.invalid");
            Assert.NotNull(user);
            Assert.Equal("admin@test.invalid", user.Email);
            Assert.Equal(RolTipo.Admin, user.Rol);
            Assert.True(user.Activo);
            Assert.True(user.Requiere2FA); // Admin debe requerir 2FA
            Assert.Equal(1, user.SucursalId);
            Assert.Equal(1, user.EmpresaId);
            Assert.Equal("Admin Test", user.NombreCompleto);

            // Verificar que el hash es válido y verificable por el login
            Assert.True(hasher.Verify(password, user.PasswordHash));
            Assert.False(hasher.Verify("wrong-password", user.PasswordHash));
            Assert.StartsWith("$argon2id$v=19$", user.PasswordHash); // Formato Argon2id
        }
        finally
        {
            // Cleanup
            Environment.SetEnvironmentVariable("ADMIN_EMAIL", null);
            Environment.SetEnvironmentVariable("ADMIN_PASSWORD_FILE", null);
            Environment.SetEnvironmentVariable("ADMIN_SUCURSAL_ID", null);
            Environment.SetEnvironmentVariable("ADMIN_NOMBRE_COMPLETO", null);
            if (File.Exists(passwordFile)) File.Delete(passwordFile);
        }
    }

    [Fact]
    public async Task CrearAdminCommand_Idempotente_SiUsuarioExiste()
    {
        // Arrange
        using var db = CreateTestDbContext();
        var services = CreateServiceProvider(db);
        var hasher = services.GetRequiredService<PasswordHasher>();

        // Usuario ya existe
        var existingUser = new Usuario
        {
            EmpresaId = 1,
            SucursalId = 1,
            Email = "admin@test.invalid",
            PasswordHash = hasher.Hash("Old-Password-123!"),
            NombreCompleto = "Old Admin",
            Rol = RolTipo.Admin,
            Activo = true,
            Requiere2FA = true,
            Creado = DateTime.UtcNow
        };
        db.Usuarios.Add(existingUser);
        await db.SaveChangesAsync();

        var passwordFile = Path.GetTempFileName();
        await File.WriteAllTextAsync(passwordFile, "New-Password-123!");

        Environment.SetEnvironmentVariable("ADMIN_EMAIL", "admin@test.invalid");
        Environment.SetEnvironmentVariable("ADMIN_PASSWORD_FILE", passwordFile);
        Environment.SetEnvironmentVariable("ADMIN_SUCURSAL_ID", "1");

        try
        {
            // Act
            var exitCode = await CrearAdminCommand.ExecuteAsync(["crear-admin"], services, NullLogger.Instance);

            // Assert - debe salir con 0 (idempotente)
            Assert.Equal(0, exitCode);

            // El usuario original no debe modificarse
            var user = await db.Usuarios.IgnoreQueryFilters().FirstOrDefaultAsync(u => u.Email == "admin@test.invalid");
            Assert.NotNull(user);
            Assert.Equal("Old Admin", user.NombreCompleto); // No cambió
            Assert.True(hasher.Verify("Old-Password-123!", user.PasswordHash)); // Password original
            Assert.False(hasher.Verify("New-Password-123!", user.PasswordHash)); // No es el nuevo
        }
        finally
        {
            Environment.SetEnvironmentVariable("ADMIN_EMAIL", null);
            Environment.SetEnvironmentVariable("ADMIN_PASSWORD_FILE", null);
            Environment.SetEnvironmentVariable("ADMIN_SUCURSAL_ID", null);
            if (File.Exists(passwordFile)) File.Delete(passwordFile);
        }
    }

    [Fact]
    public async Task CrearAdminCommand_Falla_SiFaltaEmail()
    {
        // Arrange
        using var db = CreateTestDbContext();
        var services = CreateServiceProvider(db);
        var passwordFile = Path.GetTempFileName();
        await File.WriteAllTextAsync(passwordFile, "Password-123!");

        Environment.SetEnvironmentVariable("ADMIN_PASSWORD_FILE", passwordFile);
        Environment.SetEnvironmentVariable("ADMIN_SUCURSAL_ID", "1");

        try
        {
            // Act
            var exitCode = await CrearAdminCommand.ExecuteAsync(["crear-admin"], services, NullLogger.Instance);

            // Assert
            Assert.Equal(1, exitCode); // Error por falta de email
        }
        finally
        {
            Environment.SetEnvironmentVariable("ADMIN_PASSWORD_FILE", null);
            Environment.SetEnvironmentVariable("ADMIN_SUCURSAL_ID", null);
            if (File.Exists(passwordFile)) File.Delete(passwordFile);
        }
    }

    [Fact]
    public async Task CrearAdminCommand_Falla_SiPasswordMuyCorta()
    {
        // Arrange
        using var db = CreateTestDbContext();
        var services = CreateServiceProvider(db);
        var passwordFile = Path.GetTempFileName();
        await File.WriteAllTextAsync(passwordFile, "corta"); // < 12 chars

        Environment.SetEnvironmentVariable("ADMIN_EMAIL", "admin@test.invalid");
        Environment.SetEnvironmentVariable("ADMIN_PASSWORD_FILE", passwordFile);
        Environment.SetEnvironmentVariable("ADMIN_SUCURSAL_ID", "1");

        try
        {
            // Act
            var exitCode = await CrearAdminCommand.ExecuteAsync(["crear-admin"], services, NullLogger.Instance);

            // Assert
            Assert.Equal(1, exitCode);
        }
        finally
        {
            Environment.SetEnvironmentVariable("ADMIN_EMAIL", null);
            Environment.SetEnvironmentVariable("ADMIN_PASSWORD_FILE", null);
            Environment.SetEnvironmentVariable("ADMIN_SUCURSAL_ID", null);
            if (File.Exists(passwordFile)) File.Delete(passwordFile);
        }
    }

    [Fact]
    public async Task CrearUsuarioCommand_CreaVendedor_Sin2FA()
    {
        // Arrange
        using var db = CreateTestDbContext();
        var services = CreateServiceProvider(db);
        var hasher = services.GetRequiredService<PasswordHasher>();
        var password = "Vendedor-Pass-123!";
        var passwordFile = Path.GetTempFileName();
        await File.WriteAllTextAsync(passwordFile, password);

        Environment.SetEnvironmentVariable("USUARIO_EMAIL", "vendedor@test.invalid");
        Environment.SetEnvironmentVariable("USUARIO_PASSWORD_FILE", passwordFile);
        Environment.SetEnvironmentVariable("USUARIO_SUCURSAL_ID", "2");
        Environment.SetEnvironmentVariable("USUARIO_ROL", "Vendedor");
        Environment.SetEnvironmentVariable("USUARIO_NOMBRE_COMPLETO", "Vendedor Test");
        Environment.SetEnvironmentVariable("USUARIO_REQUIERE_2FA", "false");

        try
        {
            // Act
            var exitCode = await CrearUsuarioCommand.ExecuteAsync(["crear-usuario"], services, NullLogger.Instance);

            // Assert
            Assert.Equal(0, exitCode);

            var user = await db.Usuarios.IgnoreQueryFilters().FirstOrDefaultAsync(u => u.Email == "vendedor@test.invalid");
            Assert.NotNull(user);
            Assert.Equal(RolTipo.Vendedor, user.Rol);
            Assert.Equal(2, user.SucursalId);
            Assert.False(user.Requiere2FA); // Vendedor no requiere 2FA por defecto
            Assert.True(user.Activo);
            Assert.True(hasher.Verify(password, user.PasswordHash));
        }
        finally
        {
            Environment.SetEnvironmentVariable("USUARIO_EMAIL", null);
            Environment.SetEnvironmentVariable("USUARIO_PASSWORD_FILE", null);
            Environment.SetEnvironmentVariable("USUARIO_SUCURSAL_ID", null);
            Environment.SetEnvironmentVariable("USUARIO_ROL", null);
            Environment.SetEnvironmentVariable("USUARIO_NOMBRE_COMPLETO", null);
            Environment.SetEnvironmentVariable("USUARIO_REQUIERE_2FA", null);
            if (File.Exists(passwordFile)) File.Delete(passwordFile);
        }
    }

    [Fact]
    public async Task CrearUsuarioCommand_Falla_SiRolInvalido()
    {
        // Arrange
        using var db = CreateTestDbContext();
        var services = CreateServiceProvider(db);
        var passwordFile = Path.GetTempFileName();
        await File.WriteAllTextAsync(passwordFile, "Password-123!");

        Environment.SetEnvironmentVariable("USUARIO_EMAIL", "user@test.invalid");
        Environment.SetEnvironmentVariable("USUARIO_PASSWORD_FILE", passwordFile);
        Environment.SetEnvironmentVariable("USUARIO_SUCURSAL_ID", "1");
        Environment.SetEnvironmentVariable("USUARIO_ROL", "Invalido");

        try
        {
            // Act
            var exitCode = await CrearUsuarioCommand.ExecuteAsync(["crear-usuario"], services, NullLogger.Instance);

            // Assert
            Assert.Equal(1, exitCode);
        }
        finally
        {
            Environment.SetEnvironmentVariable("USUARIO_EMAIL", null);
            Environment.SetEnvironmentVariable("USUARIO_PASSWORD_FILE", null);
            Environment.SetEnvironmentVariable("USUARIO_SUCURSAL_ID", null);
            Environment.SetEnvironmentVariable("USUARIO_ROL", null);
            if (File.Exists(passwordFile)) File.Delete(passwordFile);
        }
    }
}