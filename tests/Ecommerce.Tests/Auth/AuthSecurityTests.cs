using System.Security.Claims;
using System.IdentityModel.Tokens.Jwt;
using System.Linq;
using System.Reflection;
using Ecommerce.Api.Security;
using Ecommerce.Data;
using Ecommerce.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Conventions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Ecommerce.Tests.Auth;

public sealed class AuthSecurityTests
{
    [Fact]
    public void Argon2id_hash_roundtrips_and_rejects_wrong_password()
    {
        var hasher = new PasswordHasher();
        var encoded = hasher.Hash("una-clave-larga-y-segura");
        Assert.StartsWith("$argon2id$v=19$", encoded);
        Assert.True(hasher.Verify("una-clave-larga-y-segura", encoded));
        Assert.False(hasher.Verify("otra-clave", encoded));
    }

    [Fact]
    public void Usuario_model_has_global_unique_email_index()
    {
        // Verifica que la migración EmailUnicoGlobal cree el índice único global en Email
        // Leemos el archivo de migración generado y validamos su contenido
        var testDir = AppContext.BaseDirectory;
        // Desde tests/Ecommerce.Tests/bin/Debug/net11.0/ -> subir 5 niveles hasta root -> src/Data/Migrations
        var migrationPath = Path.GetFullPath(Path.Combine(testDir, "..", "..", "..", "..", "..", "src", "Data", "Migrations"));
        var migrationFile = Directory.GetFiles(migrationPath, "*EmailUnicoGlobal.cs")
            .FirstOrDefault(f => !f.EndsWith(".Designer.cs"));
        Assert.NotNull(migrationFile);
        
        var content = File.ReadAllText(migrationFile!);
        // Verifica que elimina el índice compuesto viejo
        Assert.Contains("DropIndex", content);
        Assert.Contains("IX_Usuarios_EmpresaId_Email", content);
        // Verifica que crea el índice único global en Email
        Assert.Contains("CreateIndex", content);
        Assert.Contains("IX_Usuarios_Email", content);
        Assert.Contains("unique: true", content);
        // Verifica que NO crea índice compuesto por EmpresaId+Email
        Assert.DoesNotContain("EmpresaId, Email", content);
    }

    [Fact]
    public void Permission_sets_match_role_intent()
    {
        Assert.Contains(nameof(Permiso.Config_Arca), Permisos.ForRole(RolTipo.Admin));
        Assert.DoesNotContain(nameof(Permiso.Usuarios_Crear), Permisos.ForRole(RolTipo.Vendedor));
        Assert.Contains(nameof(Permiso.Cajas_Abrir), Permisos.ForRole(RolTipo.Cajero));
        Assert.Equal(Enum.GetNames<Permiso>().Length, Permisos.ForRole(RolTipo.SuperAdmin).Count);
    }

    [Fact]
    public void Jwt_has_rs256_and_required_tenant_role_permission_claims()
    {
        using var rsa = System.Security.Cryptography.RSA.Create(2048);
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Jwt:PrivateKeyPem"] = rsa.ExportPkcs8PrivateKeyPem(), ["Jwt:Issuer"] = "tests", ["Jwt:Audience"] = "tests"
        }).Build();
        var env = new TestEnvironment();
        var service = new JwtTokenService(config, env, NullLogger<JwtTokenService>.Instance);
        var user = new Usuario { Id = 7, EmpresaId = 3, SucursalId = 2, Email = "test@example.com", Rol = RolTipo.Cajero };
        var encoded = service.Create(user, [nameof(Permiso.Ventas_Crear)]);
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(encoded);
        Assert.Equal("RS256", jwt.Header.Alg);
        Assert.Contains(jwt.Claims, c => c.Type == "sub" && c.Value == "7");
        Assert.Contains(jwt.Claims, c => c.Type == "role" && c.Value == "Cajero");
        Assert.Contains(jwt.Claims, c => c.Type == "sucursal_id" && c.Value == "2");
        Assert.Contains(jwt.Claims, c => c.Type == "perm" && c.Value == nameof(Permiso.Ventas_Crear));
        Assert.Equal(TimeSpan.FromMinutes(15), jwt.ValidTo - jwt.ValidFrom);
    }

    // Implementación simple de ICurrentSucursal para tests
    private sealed class TestCurrentSucursal : ICurrentSucursal
    {
        public int SucursalId { get; }
        public TestCurrentSucursal(int sucursalId) => SucursalId = sucursalId;
    }

    private sealed class TestDbContext : AppDbContext
    {
        public TestDbContext(DbContextOptions<AppDbContext> options) : base(options, new TestCurrentSucursal(1)) { }
    }

    private sealed class TestEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Testing";
        public string ApplicationName { get; set; } = "Ecommerce.Tests";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = new Microsoft.Extensions.FileProviders.NullFileProvider();
    }
}