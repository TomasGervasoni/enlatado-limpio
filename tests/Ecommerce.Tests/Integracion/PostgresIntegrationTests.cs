using System.Collections.Generic;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Data.Common;
using System.Text.Json;
using Ecommerce.Api.Common;
using Ecommerce.Api.Security;
using Ecommerce.Api.Services.Arca;
using Ecommerce.Data;
using CajaEntity = Ecommerce.Domain.Entities.Caja;
using Ecommerce.Domain.Entities;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Npgsql;
using NpgsqlTypes;
using Testcontainers.PostgreSql;
using Xunit;
using Xunit.Sdk;

namespace Ecommerce.Tests.Integracion;

public sealed class PostgresIntegrationTests : IAsyncLifetime
{
    private PostgreSqlContainer? _postgres;
    private string? _connectionString;

    // Chequeo barato y cacheado de disponibilidad de Docker
    // Se detecta en InitializeAsync intentando iniciar el contenedor; si falla, se cachea false
    private static bool? _dockerDisponibleCache;
    private static readonly object _dockerCheckLock = new();

    // Ver EfTestInternalProviders: cada factory/options de test usa UseInternalServiceProvider con un
    // provider interno propio para no llenar el ServiceProviderCache global del proceso de tests
    // (ManyServiceProvidersCreatedWarning a partir del 20º provider interno).

    internal static bool DockerDisponible
    {
        get
        {
            if (_dockerDisponibleCache.HasValue) return _dockerDisponibleCache.Value;

            lock (_dockerCheckLock)
            {
                if (_dockerDisponibleCache.HasValue) return _dockerDisponibleCache.Value;

                // Si no se ha inicializado aún, asumimos true para permitir el intento en InitializeAsync
                // El valor real se cacheará ahí
                _dockerDisponibleCache = true;
                return true;
            }
        }
    }

    public async Task InitializeAsync()
    {
        // Chequeo de Docker: intentamos iniciar el contenedor; si falla, cacheamos false
        try
        {
            _postgres = new PostgreSqlBuilder()
                .WithImage("postgres:16-alpine")
                .WithDatabase("ecommerce_test")
                .WithUsername("ecommerce_admin")
                .WithPassword("test-only-password")
                .Build();
            await _postgres.StartAsync();
            _connectionString = _postgres.GetConnectionString();
            await PrepareDatabaseAsync(_connectionString);

            // Si llegamos aquí, Docker está disponible
            lock (_dockerCheckLock)
            {
                _dockerDisponibleCache = true;
            }
        }
        catch (Exception ex) when (ex.GetType().Name.Contains("Docker") || ex is InvalidOperationException or NpgsqlException or TimeoutException)
        {
            _connectionString = null;
            lock (_dockerCheckLock)
            {
                _dockerDisponibleCache = false;
            }
        }
    }

    [Xunit.SkippableFactAttribute]
    public async Task RlsAislaTenantsConUsuarioNoSuperusuario()
    {
        Xunit.Skip.If(!DockerDisponible, "Docker no disponible");
        
        // Este test verifica RLS nativo de PostgreSQL (no solo query filter de EF).
        // Requiere: 
        // 1. Conexión con rol NO superusuario ni dueño de tablas (ecommerce_app)
        // 2. set_config('app.current_sucursal', <id>, false) antes de consultar (session-level)
        // 3. Verificar que solo se ven filas de esa sucursal
        // 
        // Los seed data tienen SucursalId=1. El rol ecommerce_app NO es owner de las tablas,
        // por lo que RLS SÍ se aplica. Con FORCE ROW LEVEL SECURITY, incluso los dueños
        // de las tablas NO pueden saltearse RLS (solo superusuarios y roles BYPASSRLS).
        
        var appCsb = new NpgsqlConnectionStringBuilder(_connectionString!)
        {
            Username = "ecommerce_app",
            Password = "app-test-password"
        };
        
        // Test sucursal 1: debe ver los 5 seed products (SucursalId=1)
        await using (var conn1 = new NpgsqlConnection(appCsb.ConnectionString))
        {
            await conn1.OpenAsync();
            await using (var cmd = new NpgsqlCommand("SELECT set_config('app.current_sucursal', '1', false)", conn1))
                await cmd.ExecuteNonQueryAsync();
            await using (var cmd = new NpgsqlCommand("SELECT count(*) FROM \"Productos\"", conn1))
            {
                var count = (long)await cmd.ExecuteScalarAsync();
                Assert.Equal(5, count); // Seed products para sucursal 1
            }
        }
        
        // Test sucursal 2: debe ver 0 productos (no hay seed data con SucursalId=2)
        await using (var conn2 = new NpgsqlConnection(appCsb.ConnectionString))
        {
            await conn2.OpenAsync();
            await using (var cmd = new NpgsqlCommand("SELECT set_config('app.current_sucursal', '2', false)", conn2))
                await cmd.ExecuteNonQueryAsync();
            await using (var cmd = new NpgsqlCommand("SELECT count(*) FROM \"Productos\"", conn2))
            {
                var count = (long)await cmd.ExecuteScalarAsync();
                Assert.Equal(0, count); // RLS aísla: no hay productos para sucursal 2
            }
        }
        
        // Test sucursal 999: debe ver 0 productos
        await using (var conn999 = new NpgsqlConnection(appCsb.ConnectionString))
        {
            await conn999.OpenAsync();
            await using (var cmd = new NpgsqlCommand("SELECT set_config('app.current_sucursal', '999', false)", conn999))
                await cmd.ExecuteNonQueryAsync();
            await using (var cmd = new NpgsqlCommand("SELECT count(*) FROM \"Productos\"", conn999))
            {
                var count = (long)await cmd.ExecuteScalarAsync();
                Assert.Equal(0, count); // RLS aísla: sucursal inexistente
            }
        }
        
        // Verificar que la migración USA FORCE ROW LEVEL SECURITY (relforcerowsecurity = true)
        // para todas las tablas con política tenant_isolation (15 tablas: quitamos TotpSecrets y RefreshTokens en migración RlsTablasAuth)
        await using var adminConn = new NpgsqlConnection(_connectionString!);
        await adminConn.OpenAsync();
        await using (var cmd = new NpgsqlCommand("""
            SELECT c.relname, c.relrowsecurity, c.relforcerowsecurity 
            FROM pg_class c
            JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE n.nspname = 'public'
              AND c.relname IN (
                  SELECT tablename FROM pg_policies 
                  WHERE policyname = 'tenant_isolation' AND schemaname = 'public'
              )
            ORDER BY c.relname
        """, adminConn))
        await using (var reader = await cmd.ExecuteReaderAsync())
        {
            var tablasVerificadas = 0;
            while (await reader.ReadAsync())
            {
                var table = reader.GetString(0);
                var rowSecurity = reader.GetBoolean(1);
                var forceRowSecurity = reader.GetBoolean(2);
                Assert.True(rowSecurity, $"Tabla {table} debería tener RLS habilitado (relrowsecurity=true)");
                Assert.True(forceRowSecurity, $"Tabla {table} debería tener FORCE RLS (relforcerowsecurity=true)");
                tablasVerificadas++;
            }
            // Debe haber al menos las tablas principales con la política (15: sin TotpSecrets y RefreshTokens)
            Assert.True(tablasVerificadas >= 15, $"Se esperaban al menos 15 tablas con tenant_isolation, se encontraron {tablasVerificadas}");
        }
    }

    [Xunit.SkippableFactAttribute]
    public async Task RlsForce_DuenioTabla_NoPuedeSaltarRls()
    {
        Xunit.Skip.If(!DockerDisponible, "Docker no disponible");
        
        // Test 3b: Un rol NO superusuario que SEA DUEÑO de una tabla tenant
        // (creamos el rol, ALTER TABLE ... OWNER TO, SET ROLE) con app.current_sucursal=1
        // no ve filas de la sucursal 2 y no puede insertar filas de la sucursal 2.
        // FORCE ROW LEVEL SECURITY hace que incluso el owner no pueda saltearse RLS.
        
        var uniqueSuffix = Guid.NewGuid().ToString("N")[..8];
        var ownerRole = $"test_owner_rol_{uniqueSuffix}";
        const string ownerPassword = "owner-test-pass";
        
        await using var adminConn = new NpgsqlConnection(_connectionString!);
        await adminConn.OpenAsync();
        
        try
        {
            // Crear rol owner (NO superusuario)
            await using (var cmd = new NpgsqlCommand($"""
                CREATE ROLE {ownerRole} LOGIN PASSWORD '{ownerPassword}' NOSUPERUSER NOCREATEDB NOCREATEROLE NOINHERIT;
                GRANT USAGE ON SCHEMA public TO {ownerRole};
                GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA public TO {ownerRole};
                GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA public TO {ownerRole};
                ALTER ROLE {ownerRole} SET row_security = on;
            """, adminConn))
                await cmd.ExecuteNonQueryAsync();
            
            // Hacer al rol owner de la tabla Productos
            await using (var cmd = new NpgsqlCommand($"ALTER TABLE \"Productos\" OWNER TO {ownerRole};", adminConn))
                await cmd.ExecuteNonQueryAsync();
            
            // Verificar que el rol es owner
            await using (var cmd = new NpgsqlCommand("""
                SELECT relname, pg_get_userbyid(relowner) as owner
                FROM pg_class c
                JOIN pg_namespace n ON n.oid = c.relnamespace
                WHERE n.nspname = 'public' AND relname = 'Productos'
            """, adminConn))
            await using (var reader = await cmd.ExecuteReaderAsync())
            {
                Assert.True(await reader.ReadAsync());
                Assert.Equal(ownerRole, reader.GetString(1));
            }
            
            // Ahora conectarse COMO el owner y probar RLS
            var ownerCsb = new NpgsqlConnectionStringBuilder(_connectionString!)
            {
                Username = ownerRole,
                Password = ownerPassword
            };
            
            // Test 1: Con app.current_sucursal=1, debe ver los 5 productos de sucursal 1
            await using (var conn1 = new NpgsqlConnection(ownerCsb.ConnectionString))
            {
                await conn1.OpenAsync();
                await using (var cmd = new NpgsqlCommand("SELECT set_config('app.current_sucursal', '1', false)", conn1))
                    await cmd.ExecuteNonQueryAsync();
                await using (var cmd = new NpgsqlCommand("SELECT count(*) FROM \"Productos\"", conn1))
                {
                    var count = (long)await cmd.ExecuteScalarAsync();
                    Assert.Equal(5, count); // Ve productos de sucursal 1
                }
            }
            
            // Test 2: Con app.current_sucursal=2, debe ver 0 productos (FORCE RLS impide al owner ver otras sucursales)
            await using (var conn2 = new NpgsqlConnection(ownerCsb.ConnectionString))
            {
                await conn2.OpenAsync();
                await using (var cmd = new NpgsqlCommand("SELECT set_config('app.current_sucursal', '2', false)", conn2))
                    await cmd.ExecuteNonQueryAsync();
                await using (var cmd = new NpgsqlCommand("SELECT count(*) FROM \"Productos\"", conn2))
                {
                    var count = (long)await cmd.ExecuteScalarAsync();
                    Assert.Equal(0, count); // FORCE RLS: owner NO ve sucursal 2
                }
            }
            
            // Test 3: Intentar insertar en sucursal 2 con current_sucursal=1 debe fallar (WITH CHECK)
            await using (var connInsert = new NpgsqlConnection(ownerCsb.ConnectionString))
            {
                await connInsert.OpenAsync();
                await using (var cmd = new NpgsqlCommand("SELECT set_config('app.current_sucursal', '1', false)", connInsert))
                    await cmd.ExecuteNonQueryAsync();
                
                // Intentar insertar fila con SucursalId=2 mientras current_sucursal=1
                // La política WITH CHECK debería rechazarla
                await using var cmdInsert = new NpgsqlCommand("""
                    INSERT INTO "Productos" ("SucursalId", "Codigo", "Nombre", "PrecioLista", "PrecioCosto", 
                                            "StockActual", "StockMinimo", "Unidad", "TieneVariantes", "Activo", "Creado", "Atributos")
                    VALUES (2, 'TEST-INSERT', 'Test Insert', 100, 50, 10, 1, 'Unidad', false, true, NOW(), '{}')
                """, connInsert);
                
                // Npgsql lanza PostgresException (hereda de NpgsqlException) para errores del servidor
                var ex = await Assert.ThrowsAsync<PostgresException>(() => cmdInsert.ExecuteNonQueryAsync());
                // Debería fallar por violación de política RLS (WITH CHECK) - código 42501
                Assert.Equal("42501", ex.SqlState);
                Assert.Contains("policy", ex.MessageText, StringComparison.OrdinalIgnoreCase);
            }
        }
        finally
        {
            // Limpieza best-effort: la BD de test se destruye al final del contenedor,
            // así que no es crítico si falla el drop del rol (grants en ALL TABLES crean dependencias).
            try
            {
                await using var cleanupConn = new NpgsqlConnection(_connectionString!);
                await cleanupConn.OpenAsync();
                await using (var cmd = new NpgsqlCommand($"DROP OWNED BY {ownerRole};", cleanupConn))
                    await cmd.ExecuteNonQueryAsync();
                await using (var cmd = new NpgsqlCommand($"DROP ROLE IF EXISTS {ownerRole};", cleanupConn))
                    await cmd.ExecuteNonQueryAsync();
            }
            catch (PostgresException)
            {
                // Ignorar: el contenedor de test se limpia al final
            }
        }
    }

    [Xunit.SkippableFactAttribute]
    public async Task RlsForce_SinCurrentSucursal_VeCeroFilas()
    {
        Xunit.Skip.If(!DockerDisponible, "Docker no disponible");
        
        // Test 3c: Sin app.current_sucursal seteado, el rol owner ve 0 filas
        // La política usa NULLIF(current_setting('app.current_sucursal', true), '')::integer
        // Si no está seteado, current_setting devuelve '' (string vacío), NULLIF lo convierte a NULL,
        // y el cast a integer da NULL. La comparación "SucursalId = NULL" nunca es true.
        
        var uniqueSuffix = Guid.NewGuid().ToString("N")[..8];
        var ownerRole = $"test_owner_rol_2_{uniqueSuffix}";
        const string ownerPassword = "owner-test-pass-2";
        
        await using var adminConn = new NpgsqlConnection(_connectionString!);
        await adminConn.OpenAsync();
        
        try
        {
            // Crear rol owner (NO superusuario)
            await using (var cmd = new NpgsqlCommand($"""
                CREATE ROLE {ownerRole} LOGIN PASSWORD '{ownerPassword}' NOSUPERUSER NOCREATEDB NOCREATEROLE NOINHERIT;
                GRANT USAGE ON SCHEMA public TO {ownerRole};
                GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA public TO {ownerRole};
                GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA public TO {ownerRole};
                ALTER ROLE {ownerRole} SET row_security = on;
            """, adminConn))
                await cmd.ExecuteNonQueryAsync();
            
            // Hacer al rol owner de la tabla Productos
            await using (var cmd = new NpgsqlCommand($"ALTER TABLE \"Productos\" OWNER TO {ownerRole};", adminConn))
                await cmd.ExecuteNonQueryAsync();
            
            // Conectarse COMO el owner SIN setear app.current_sucursal
            var ownerCsb = new NpgsqlConnectionStringBuilder(_connectionString!)
            {
                Username = ownerRole,
                Password = ownerPassword
            };
            
            await using (var conn = new NpgsqlConnection(ownerCsb.ConnectionString))
            {
                await conn.OpenAsync();
                // NO hacemos set_config('app.current_sucursal', ...)
                
                await using (var cmd = new NpgsqlCommand("SELECT count(*) FROM \"Productos\"", conn))
                {
                    var count = (long)await cmd.ExecuteScalarAsync();
                    Assert.Equal(0, count); // Sin current_sucursal, RLS filtra todo (SucursalId = NULL nunca matcha)
                }
            }
        }
        finally
        {
            // Limpieza best-effort: la BD de test se destruye al final del contenedor,
            // así que no es crítico si falla el drop del rol (grants en ALL TABLES crean dependencias).
            try
            {
                await using var cleanupConn = new NpgsqlConnection(_connectionString!);
                await cleanupConn.OpenAsync();
                await using (var cmd = new NpgsqlCommand($"DROP OWNED BY {ownerRole};", cleanupConn))
                    await cmd.ExecuteNonQueryAsync();
                await using (var cmd = new NpgsqlCommand($"DROP ROLE IF EXISTS {ownerRole};", cleanupConn))
                    await cmd.ExecuteNonQueryAsync();
            }
            catch (PostgresException)
            {
                // Ignorar: el contenedor de test se limpia al final
            }
        }
    }

    [Xunit.SkippableFactAttribute]
    public async Task ApiExigeTokenYRespetaPermisos()
    {
        Xunit.Skip.If(!DockerDisponible, "Docker no disponible");
        await using var factory = new TestFactory(_connectionString!);
        using var client = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/productos")).StatusCode);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token(factory, 2, "Ventas_Crear"));
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/productos")).StatusCode);
    }

    [Xunit.SkippableFactAttribute]
    public async Task LoginConClaveIncorrectaRechazaCredenciales()
    {
        Xunit.Skip.If(!DockerDisponible, "Docker no disponible");
        await using var factory = new TestFactory(_connectionString!);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<PasswordHasher>();
        // Configurar tenant context para sucursal 1 (setup de datos)
        var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>() as TestTenantContext;
        tenant!.SucursalId = 1;
        var user = new Usuario { EmpresaId = 1, SucursalId = 1, Email = "test@example.invalid", NombreCompleto = "Usuario Test", Rol = RolTipo.Vendedor, Activo = true, PasswordHash = hasher.Hash("Correct-Horse-Battery-9!") };
        db.Usuarios.Add(user);
        await db.SaveChangesAsync();
        using var client = factory.CreateClient();
        using var response = await client.PostAsJsonAsync("/api/v1/auth/login", new { email = user.Email, password = "Incorrect-Password-1!" });
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Xunit.SkippableFactAttribute]
    public async Task FlujoVentaDescuentaStockYRegistraCaja()
    {
        Xunit.Skip.If(!DockerDisponible, "Docker no disponible");
        await using var factory = new TestFactory(_connectionString!);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<PasswordHasher>();
        // Configurar tenant context para sucursal 1 (setup de datos)
        var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>() as TestTenantContext;
        tenant!.SucursalId = 1;
        // Crear usuario con Id=1 (el token usa sub="1")
        var user = new Usuario { Id = 1, EmpresaId = 1, SucursalId = 1, Email = "vendedor@test.invalid", NombreCompleto = "Vendedor Test", Rol = RolTipo.Vendedor, Activo = true, PasswordHash = hasher.Hash("Password-123!") };
        db.Usuarios.Add(user);
        var uniqueCode = $"FLOW-{Guid.NewGuid():N}"[..12];
        var product = new Producto { SucursalId = 1, Codigo = uniqueCode, Nombre = "Producto de prueba", PrecioLista = 12, PrecioCosto = 5, StockActual = 10, Unidad = UnidadMedida.Unidad, Activo = true, Atributos = new() };
        db.Productos.Add(product);
        var caja = new CajaEntity { SucursalId = 1, Nombre = "Caja test", Activa = true };
        db.Cajas.Add(caja);
        await db.SaveChangesAsync(); // Guardar caja para obtener Id
        // Abrir arqueo para permitir ventas en efectivo
        var arqueo = new ArqueoCaja { SucursalId = 1, CajaId = caja.Id, UsuarioId = user.Id, Apertura = DateTime.UtcNow, EfectivoInicial = 10000, EfectivoFinal = 0, EfectivoSistema = 0, Diferencia = 0, Estado = EstadoArqueo.Abierto };
        db.ArqueosCaja.Add(arqueo);
        await db.SaveChangesAsync();
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token(factory, 1, "Ventas_Crear"));
        var response = await client.PostAsJsonAsync("/api/v1/ventas", new { detalles = new[] { new { productoId = product.Id, cantidad = 2m, precioUnitario = 12m } }, pagos = new[] { new { medio = "Efectivo", monto = 24m } } });
        if (response.StatusCode == HttpStatusCode.InternalServerError)
        {
            var errorContent = await response.Content.ReadAsStringAsync();
            throw new Xunit.Sdk.XunitException($"InternalServerError: {errorContent}");
        }
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        await db.Entry(product).ReloadAsync();
        Assert.Equal(8m, product.StockActual);
        
        // Verificar que se creó MovimientoCaja por la venta en efectivo
        var movimientoCaja = await db.MovimientosCaja
            .FirstOrDefaultAsync(m => m.SucursalId == 1 && m.CajaId == caja.Id && m.Tipo == "Entrada" && m.MedioPago == MedioPago.Efectivo);
        Assert.NotNull(movimientoCaja);
        Assert.Equal(24m, movimientoCaja!.Monto);
        Assert.Equal("Entrada", movimientoCaja.Tipo);
        Assert.Equal(MedioPago.Efectivo, movimientoCaja.MedioPago);
        Assert.Contains("Venta #", movimientoCaja.Descripcion);
        Assert.Equal(user.Id, movimientoCaja.UsuarioId);
    }

    [Xunit.SkippableFactAttribute]
    public async Task VentaEfectivoSinArqueoAbierto_DevuelveConflict()
    {
        Xunit.Skip.If(!DockerDisponible, "Docker no disponible");
        await using var factory = new TestFactory(_connectionString!);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<PasswordHasher>();
        // Configurar tenant context para sucursal 1 (setup de datos)
        var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>() as TestTenantContext;
        tenant!.SucursalId = 1;
        // Crear usuario con Id=1 (el token usa sub="1")
        var user = new Usuario { Id = 1, EmpresaId = 1, SucursalId = 1, Email = "vendedor2@test.invalid", NombreCompleto = "Vendedor Test 2", Rol = RolTipo.Vendedor, Activo = true, PasswordHash = hasher.Hash("Password-123!") };
        db.Usuarios.Add(user);
        var uniqueCode = $"NOARK-{Guid.NewGuid():N}"[..12];
        var product = new Producto { SucursalId = 1, Codigo = uniqueCode, Nombre = "Producto sin arqueo", PrecioLista = 10, PrecioCosto = 4, StockActual = 10, Unidad = UnidadMedida.Unidad, Activo = true, Atributos = new() };
        db.Productos.Add(product);
        // Caja activa PERO SIN arqueo abierto
        var caja = new CajaEntity { SucursalId = 1, Nombre = "Caja sin arqueo", Activa = true };
        db.Cajas.Add(caja);
        await db.SaveChangesAsync();
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token(factory, 1, "Ventas_Crear"));
        var response = await client.PostAsJsonAsync("/api/v1/ventas", new { detalles = new[] { new { productoId = product.Id, cantidad = 1m, precioUnitario = 10m } }, pagos = new[] { new { medio = "Efectivo", monto = 10m } } });
        // Debe fallar con 409 Conflict porque no hay arqueo abierto
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var errorContent = await response.Content.ReadAsStringAsync();
        Assert.Contains("arqueo abierto", errorContent, StringComparison.OrdinalIgnoreCase);
        // Verificar que NO se creó la venta ni movimiento de stock
        var ventasCount = await db.Ventas.CountAsync(v => v.SucursalId == 1);
        Assert.Equal(0, ventasCount);
        await db.Entry(product).ReloadAsync();
        Assert.Equal(10m, product.StockActual); // Stock intacto
    }

    [Xunit.SkippableFactAttribute]
    public async Task CompraAceptaRecepcionParcial()
    {
        Xunit.Skip.If(!DockerDisponible, "Docker no disponible");
        await using var factory = new TestFactory(_connectionString!);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<PasswordHasher>();
        // Configurar tenant context para sucursal 1 (setup de datos)
        var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>() as TestTenantContext;
        tenant!.SucursalId = 1;
        // Crear usuario con Id=1 (el token usa sub="1")
        var user = new Usuario { Id = 1, EmpresaId = 1, SucursalId = 1, Email = "comprador@test.invalid", NombreCompleto = "Comprador Test", Rol = RolTipo.Vendedor, Activo = true, PasswordHash = hasher.Hash("Password-123!") };
        db.Usuarios.Add(user);
        var provider = new Proveedor { SucursalId = 1, Nombre = "Proveedor test", Activo = true };
        var uniqueCode = $"BUY-{Guid.NewGuid():N}"[..12];
        var product = new Producto { SucursalId = 1, Codigo = uniqueCode, Nombre = "Compra test", PrecioLista = 20, PrecioCosto = 2, StockActual = 0, Unidad = UnidadMedida.Unidad, Activo = true, Atributos = new() };
        db.AddRange(provider, product); await db.SaveChangesAsync();
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token(factory, 1, "Compras_Crear"));
        var created = await client.PostAsJsonAsync("/api/v1/compras", new { proveedorId = provider.Id, detalles = new[] { new { productoId = product.Id, cantidad = 5m, precioUnitario = 2m } } });
        if (created.StatusCode == HttpStatusCode.InternalServerError)
        {
            var errorContent = await created.Content.ReadAsStringAsync();
            throw new Xunit.Sdk.XunitException($"InternalServerError: {errorContent}");
        }
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = (await created.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>()).GetProperty("id").GetInt32();
        var received = await client.PostAsJsonAsync($"/api/v1/compras/{id}/recepcion", new { detalles = new[] { new { productoId = product.Id, cantidad = 2m, precioUnitario = 2m } } });
        if (received.StatusCode == HttpStatusCode.InternalServerError)
        {
            var errorContent = await received.Content.ReadAsStringAsync();
            throw new Xunit.Sdk.XunitException($"InternalServerError: {errorContent}");
        }
        Assert.Equal(HttpStatusCode.OK, received.StatusCode);
        await db.Entry(product).ReloadAsync(); Assert.Equal(2m, product.StockActual);
        Assert.Equal(3m, (await db.ComprasDetalle.SingleAsync(x => x.CompraId == id)).Cantidad);
    }

    [Xunit.SkippableFactAttribute]
    public async Task FacturaArcaFakePersisteEstadoYObservaciones()
    {
        Xunit.Skip.If(!DockerDisponible, "Docker no disponible");
        await using var factory = new TestFactory(_connectionString!);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        // Configurar tenant context para sucursal 1 (setup de datos)
        var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>() as TestTenantContext;
        tenant!.SucursalId = 1;
        var caja = new CajaEntity { SucursalId = 1, Nombre = "Caja ARCA", Activa = true };
        var user = new Usuario { EmpresaId = 1, SucursalId = 1, Email = "arca@example.invalid", NombreCompleto = "ARCA test", Rol = RolTipo.Vendedor, Activo = true, PasswordHash = "unused" };
        db.AddRange(caja, user); await db.SaveChangesAsync();
        var venta = new Venta { SucursalId = 1, CajaId = caja.Id, UsuarioId = user.Id, Fecha = DateTime.UtcNow, Subtotal = 100, Total = 100, Estado = EstadoVenta.Confirmada };
        db.Ventas.Add(venta); await db.SaveChangesAsync();
        db.FacturasArca.Add(new FacturaArca { SucursalId = 1, VentaId = venta.Id, Tipo = ComprobanteTipo.FacturaB, PuntoVenta = 1, NumeroComprobante = 1, Cae = 0, Estado = EstadoFacturaArca.Rechazada, Observaciones = "Cliente fake: domicilio fiscal incompleto" });
        await db.SaveChangesAsync();
        var saved = await db.FacturasArca.AsNoTracking().SingleAsync(x => x.VentaId == venta.Id);
        Assert.Equal(EstadoFacturaArca.Rechazada, saved.Estado);
        Assert.Contains("domicilio fiscal", saved.Observaciones);
    }

    // ===== NUEVOS TESTS END-TO-END PARA Bug C =====

    /// <summary>
    /// Test 1: Login real + 2FA (si aplica) + Refresh + Logout funcionan con ecommerce_app.
    /// Verifica que el flujo completo de autenticación funciona con el rol sin privilegios.
    /// </summary>
    [Xunit.SkippableFactAttribute]
    public async Task Auth_FlujoCompleto_Login_Refresh_Logout_ConEcommerceApp()
    {
        Xunit.Skip.If(!DockerDisponible, "Docker no disponible");
        
        await using var factory = new TestFactory(_connectionString!);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<PasswordHasher>();

        // Crear usuario vendedor (sin 2FA obligatorio) en sucursal 1
        var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>() as TestTenantContext;
        tenant!.SucursalId = 1;
        var user = new Usuario 
        { 
            Id = 1, 
            EmpresaId = 1, 
            SucursalId = 1, 
            Email = "authflow@test.invalid", 
            NombreCompleto = "Auth Flow Test", 
            Rol = RolTipo.Vendedor, 
            Activo = true, 
            Requiere2FA = false,
            PasswordHash = hasher.Hash("Password-123!") 
        };
        db.Usuarios.Add(user);
        await db.SaveChangesAsync();

        using var client = factory.CreateClient();

        // 1. LOGIN
        var loginResp = await client.PostAsJsonAsync("/api/v1/auth/login", new { email = user.Email, password = "Password-123!" });
        Assert.Equal(HttpStatusCode.OK, loginResp.StatusCode);
        var loginData = await loginResp.Content.ReadFromJsonAsync<JsonElement>();
        var accessToken = loginData.GetProperty("accessToken").GetString();
        var refreshToken = loginData.GetProperty("refreshToken").GetString();
        Assert.False(string.IsNullOrEmpty(accessToken));
        Assert.False(string.IsNullOrEmpty(refreshToken));
        Assert.False(loginData.GetProperty("requires2FA").GetBoolean()); // Vendedor no requiere 2FA

        // 2. Usar access token para endpoint protegido
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        var meResp = await client.GetAsync("/api/v1/auth/me");
        Assert.Equal(HttpStatusCode.OK, meResp.StatusCode);
        var meData = await meResp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(user.Email, meData.GetProperty("email").GetString());
        Assert.Equal(1, meData.GetProperty("sucursalId").GetInt32());

        // 3. REFRESH - obtener nuevo access token con el refresh token
        var refreshResp = await client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken });
        Assert.Equal(HttpStatusCode.OK, refreshResp.StatusCode);
        var refreshData = await refreshResp.Content.ReadFromJsonAsync<JsonElement>();
        var newAccessToken = refreshData.GetProperty("accessToken").GetString();
        var newRefreshToken = refreshData.GetProperty("refreshToken").GetString();
        Assert.False(string.IsNullOrEmpty(newAccessToken));
        Assert.False(string.IsNullOrEmpty(newRefreshToken));
        // Verificar rotación del refresh token (debe ser distinto)
        Assert.NotEqual(refreshToken, newRefreshToken); // Refresh token rotado
        // Nota: access token puede ser igual si DateTime.UtcNow no avanzó; lo importante es que el nuevo funciona
        // y el refresh token anterior queda revocado.

        // 4. Usar nuevo access token
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", newAccessToken);
        var meResp2 = await client.GetAsync("/api/v1/auth/me");
        Assert.Equal(HttpStatusCode.OK, meResp2.StatusCode);

        // 5. LOGOUT - revocar el refresh token
        var logoutResp = await client.PostAsJsonAsync("/api/v1/auth/logout", new { refreshToken = newRefreshToken });
        Assert.Equal(HttpStatusCode.NoContent, logoutResp.StatusCode);

        // 6. Intentar usar refresh token revocado debe fallar
        var refreshAgain = await client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = newRefreshToken });
        Assert.Equal(HttpStatusCode.Unauthorized, refreshAgain.StatusCode);
    }

    /// <summary>
    /// Test 2: Usuario de sucursal 1 crea un producto; usuario de sucursal 2 NO lo ve ni puede modificarlo.
    /// Verifica aislamiento multi-tenant real via RLS con ecommerce_app.
    /// </summary>
    [Xunit.SkippableFactAttribute]
    public async Task RLS_AislamientoSucursales_UsuarioSucursal1NoVeSucursal2()
    {
        Xunit.Skip.If(!DockerDisponible, "Docker no disponible");
        
        await using var factory = new TestFactory(_connectionString!);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<PasswordHasher>();
        // Configurar tenant context para setup de datos (usamos sucursal 1 para crear ambos usuarios y sucursal 2)
        var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>() as TestTenantContext;
        tenant!.SucursalId = 1;

        // Crear dos usuarios en sucursales distintas
        var user1 = new Usuario { Id = 1, EmpresaId = 1, SucursalId = 1, Email = "user1@test.invalid", NombreCompleto = "User Suc1", Rol = RolTipo.Vendedor, Activo = true, PasswordHash = hasher.Hash("Password-123!") };
        var user2 = new Usuario { Id = 2, EmpresaId = 1, SucursalId = 2, Email = "user2@test.invalid", NombreCompleto = "User Suc2", Rol = RolTipo.Vendedor, Activo = true, PasswordHash = hasher.Hash("Password-123!") };
        db.Usuarios.AddRange(user1, user2);
        
        // Crear sucursal 2 si no existe (usar PuntoVentaArca distinto para evitar unique constraint)
        if (!await db.Sucursales.AnyAsync(x => x.Id == 2))
        {
            db.Sucursales.Add(new Sucursal { Id = 2, EmpresaId = 1, Nombre = "Sucursal 2 Test", PuntoVentaArca = 2, Activa = true });
        }
        await db.SaveChangesAsync();
        
        // Usuario 1 crea un producto en sucursal 1
        var productCode = $"RLS-TEST-{Guid.NewGuid():N}"[..12];
        var product = new Producto { SucursalId = 1, Codigo = productCode, Nombre = "Producto Sucursal 1", PrecioLista = 100, PrecioCosto = 50, StockActual = 10, Unidad = UnidadMedida.Unidad, Activo = true, Atributos = new() };
        db.Productos.Add(product);
        await db.SaveChangesAsync();
        var productId = product.Id;

        using var client = factory.CreateClient();

        // Usuario 1 (sucursal 1) - DEBE ver el producto
        var token1 = factory.IssueTestToken(1, "Productos_Leer");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token1);
        
        var listResp1 = await client.GetAsync("/api/v1/productos");
        Assert.Equal(HttpStatusCode.OK, listResp1.StatusCode);
        var list1 = await listResp1.Content.ReadFromJsonAsync<JsonElement>();
        var items1 = list1.GetProperty("data").EnumerateArray().ToList(); // Pagina<Producto> tiene propiedad "Data"
        Assert.Contains(items1, item => item.GetProperty("id").GetInt32() == productId);

        // Usuario 1 puede obtener el producto por ID
        var getResp1 = await client.GetAsync($"/api/v1/productos/{productId}");
        Assert.Equal(HttpStatusCode.OK, getResp1.StatusCode);

        // Usuario 2 (sucursal 2) - NO DEBE ver el producto
        var token2 = factory.IssueTestToken(2, "Productos_Leer");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token2);
        
        var listResp2 = await client.GetAsync("/api/v1/productos");
        Assert.Equal(HttpStatusCode.OK, listResp2.StatusCode);
        var list2 = await listResp2.Content.ReadFromJsonAsync<JsonElement>();
        var items2 = list2.GetProperty("data").EnumerateArray().ToList();
        Assert.DoesNotContain(items2, item => item.GetProperty("id").GetInt32() == productId);

        // Usuario 2 intenta obtener el producto por ID - debe dar 404 (RLS filtra la fila)
        var getResp2 = await client.GetAsync($"/api/v1/productos/{productId}");
        Assert.Equal(HttpStatusCode.NotFound, getResp2.StatusCode);

        // Usuario 2 intenta MODIFICAR el producto - debe dar 404 (RLS hace que la fila no exista).
        // Usamos token con permiso de edición para que la policy pase y el RLS devuelva 404.
        var token2Edit = factory.IssueTestToken(2, "Productos_Actualizar");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token2Edit);
        var updateResp = await client.PutAsJsonAsync($"/api/v1/productos/{productId}", new { codigo = productCode, nombre = "Hack Attempt", precioLista = 999, precioCosto = 1, stockActual = 0, unidad = "Unidad", activo = true, atributos = new { } });
        Assert.Equal(HttpStatusCode.NotFound, updateResp.StatusCode);
    }

    /// <summary>
    /// Test 3: Conexión reutilizada del pool - dos requests seguidos de sucursales distintas no se mezclan.
    /// Verifica que el interceptor setea correctamente app.current_sucursal en cada request
    /// y que Npgsql DISCARD ALL al devolver la conexión al pool no deja residuos.
    /// </summary>
    [Xunit.SkippableFactAttribute]
    public async Task Pool_ReutilizacionConexion_NoMezclaSucursales()
    {
        Xunit.Skip.If(!DockerDisponible, "Docker no disponible");
        
        await using var factory = new TestFactory(_connectionString!);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<PasswordHasher>();
        // Configurar tenant context para setup de datos
        var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>() as TestTenantContext;
        tenant!.SucursalId = 1;

        // Crear productos en sucursal 1 y 2
        var user1 = new Usuario { Id = 1, EmpresaId = 1, SucursalId = 1, Email = "pool1@test.invalid", NombreCompleto = "Pool User 1", Rol = RolTipo.Vendedor, Activo = true, PasswordHash = hasher.Hash("Password-123!") };
        var user2 = new Usuario { Id = 2, EmpresaId = 1, SucursalId = 2, Email = "pool2@test.invalid", NombreCompleto = "Pool User 2", Rol = RolTipo.Vendedor, Activo = true, PasswordHash = hasher.Hash("Password-123!") };
        db.Usuarios.AddRange(user1, user2);
        
        if (!await db.Sucursales.AnyAsync(x => x.Id == 2))
        {
            db.Sucursales.Add(new Sucursal { Id = 2, EmpresaId = 1, Nombre = "Sucursal 2 Pool", PuntoVentaArca = 2, Activa = true });
        }
        await db.SaveChangesAsync();

        var prod1Code = $"POOL1-{Guid.NewGuid():N}"[..12];
        var prod2Code = $"POOL2-{Guid.NewGuid():N}"[..12];
        var prod1 = new Producto { SucursalId = 1, Codigo = prod1Code, Nombre = "Prod Suc 1", PrecioLista = 10, PrecioCosto = 5, StockActual = 5, Unidad = UnidadMedida.Unidad, Activo = true, Atributos = new() };
        db.Productos.Add(prod1);
        await db.SaveChangesAsync();
        var id1 = prod1.Id;
        
        // Cambiar tenant context a sucursal 2 para crear producto allí (RLS lo requiere)
        tenant.SucursalId = 2;
        var prod2 = new Producto { SucursalId = 2, Codigo = prod2Code, Nombre = "Prod Suc 2", PrecioLista = 20, PrecioCosto = 10, StockActual = 3, Unidad = UnidadMedida.Unidad, Activo = true, Atributos = new() };
        db.Productos.Add(prod2);
        await db.SaveChangesAsync();
        var id2 = prod2.Id;
        Assert.True(id2 > 0, "Producto 2 debería haberse creado con ID válido");
        // Verificar que el producto existe consultándolo de vuelta (bypass RLS con IgnoreQueryFilters)
        var prod2Verify = await db.Productos.IgnoreQueryFilters().FirstOrDefaultAsync(p => p.Id == id2);
        Assert.NotNull(prod2Verify);
        Assert.Equal(2, prod2Verify.SucursalId);
        
        // Restaurar tenant context a sucursal 1 para resto del test
        tenant.SucursalId = 1;

        using var client = factory.CreateClient();

        // Hacer N requests alternando sucursales para forzar reutilización de conexiones del pool
        const int iteraciones = 10;
        for (int i = 0; i < iteraciones; i++)
        {
            // Request sucursal 1
            var token1 = factory.IssueTestToken(1, "Productos_Leer");
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token1);
            var resp1 = await client.GetAsync($"/api/v1/productos/{id1}");
            Assert.Equal(HttpStatusCode.OK, resp1.StatusCode);
            var data1 = await resp1.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(id1, data1.GetProperty("id").GetInt32());
            Assert.Equal(prod1Code, data1.GetProperty("codigo").GetString());

            // Request sucursal 2
            var token2 = factory.IssueTestToken(2, "Productos_Leer");
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token2);
            var resp2 = await client.GetAsync($"/api/v1/productos/{id2}");
            Assert.Equal(HttpStatusCode.OK, resp2.StatusCode);
            var data2 = await resp2.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(id2, data2.GetProperty("id").GetInt32());
            Assert.Equal(prod2Code, data2.GetProperty("codigo").GetString());

            // Verificar cruzado: sucursal 1 NO ve producto de sucursal 2
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token1);
            var respCross = await client.GetAsync($"/api/v1/productos/{id2}");
            Assert.Equal(HttpStatusCode.NotFound, respCross.StatusCode);

            // Verificar cruzado: sucursal 2 NO ve producto de sucursal 1
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token2);
            var respCross2 = await client.GetAsync($"/api/v1/productos/{id1}");
            Assert.Equal(HttpStatusCode.NotFound, respCross2.StatusCode);
        }
    }

    public async Task DisposeAsync() { if (_postgres is not null) await _postgres.DisposeAsync(); }

    // Implementación simple de ICurrentSucursal para tests
    private sealed class TestCurrentSucursal : ICurrentSucursal
    {
        public int SucursalId { get; }
        public TestCurrentSucursal(int sucursalId) => SucursalId = sucursalId;
    }

    internal static async Task PrepareDatabaseAsync(string adminConnection)
    {
        await using var admin = new NpgsqlConnection(adminConnection); await admin.OpenAsync();
        await using (var create = new NpgsqlCommand("CREATE ROLE ecommerce_app LOGIN PASSWORD 'app-test-password' NOSUPERUSER NOCREATEDB NOCREATEROLE NOINHERIT; GRANT ALL PRIVILEGES ON DATABASE ecommerce_test TO ecommerce_app;", admin)) await create.ExecuteNonQueryAsync();
        var csb = new NpgsqlConnectionStringBuilder(adminConnection) { Username = "ecommerce_app", Password = "app-test-password" };
        await using (var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(adminConnection).UseInternalServiceProvider(EfTestInternalProviders.Npgsql()).Options, new TestCurrentSucursal(1))) await db.Database.MigrateAsync();
        await using var app = new NpgsqlConnection(csb.ConnectionString); await app.OpenAsync();
        await using (var grants = new NpgsqlCommand("GRANT USAGE ON SCHEMA public TO ecommerce_app; GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA public TO ecommerce_app; GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA public TO ecommerce_app; ALTER ROLE ecommerce_app SET row_security = on;", admin)) await grants.ExecuteNonQueryAsync();
    }

    private static string Token(TestFactory factory, int sucursalId, string permission)
        => factory.IssueTestToken(sucursalId, permission);

    // Factoría de tests que conecta con rol ecommerce_app (NOSUPERUSER NOBYPASSRLS, no dueño de tablas)
    // para probar RLS real. Las migraciones se aplican con admin en PrepareDatabaseAsync.
    internal sealed class TestFactory(string adminConnectionString) : WebApplicationFactory<Program>
    {
        private readonly RSA _rsa = RSA.Create(3072);
        // Connection string para ecommerce_app (se construye en el constructor)
        private readonly string _appConnectionString = BuildAppConnectionString(adminConnectionString);

        private static string BuildAppConnectionString(string adminCs)
        {
            var csb = new NpgsqlConnectionStringBuilder(adminCs)
            {
                Username = "ecommerce_app",
                Password = "app-test-password"
            };
            return csb.ConnectionString;
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Jwt:PrivateKeyPem"] = _rsa.ExportPkcs8PrivateKeyPem(),
                // Config dummy para MercadoPago (solo tests, NUNCA claves reales)
                ["MercadoPago:AccessToken"] = "TEST_ACCESS_TOKEN",
                ["MercadoPago:WebhookSecret"] = "TEST_WEBHOOK_SECRET",
                ["MercadoPago:WebhookBaseUrl"] = "http://localhost/api/v1/pagos/webhook",
            }));
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<NpgsqlDataSource>();
                services.RemoveAll<ITenantContext>();
                services.RemoveAll<ICurrentSucursal>();
                // IMPORTANTE: Usar connection string de ecommerce_app (NO admin) para probar RLS real
                services.AddSingleton(_ => new NpgsqlDataSourceBuilder(_appConnectionString).EnableDynamicJson().Build());
                // HttpContextAccessor necesario para que TestTenantContext lea claims JWT
                services.AddHttpContextAccessor();
                // TestTenantContext: SINGLETON a propósito. El interceptor de cachedOptions puede
                // crearse primero desde el scope de un BackgroundService (ReservaExpirationService)
                // al arrancar el host; si TestTenantContext fuera scoped, el interceptor quedaría
                // capturando OTRA instancia y el setter SucursalId del test no se vería → el GUC
                // app.current_sucursal quedaba mal y RLS rechazaba los INSERT (42501).
                // Como singleton, interceptor y test comparten la misma instancia.
                // En requests HTTP sigue leyendo el claim JWT vía HttpContextAccessor (AsyncLocal).
                services.AddSingleton<TestTenantContext>();
                services.AddSingleton<ITenantContext>(sp => sp.GetRequiredService<TestTenantContext>());
                services.AddSingleton<ICurrentSucursal>(sp => sp.GetRequiredService<TestTenantContext>());
                // Usar factory con options cacheadas (incluyendo interceptor) para reutilizar el modelo EF.
                // El interceptor captura TestTenantContext que lee de HttpContextAccessor (AsyncLocal = request-scoped).
                // Igual que en producción: HttpTenantContext lee claim del JWT vía HttpContextAccessor.
                // (Sin caché, cada AppDbContext crea un IServiceProvider interno nuevo y a partir del 20
                // EF lanza ManyServiceProvidersCreatedWarning como error.)
                DbContextOptions<AppDbContext>? cachedOptions = null;
                // Un provider interno de EF por factory, ligado a ESTE NpgsqlDataSource (Npgsql exige
                // mismo data source por provider interno). Así los contextos de test no cuentan en el
                // ServiceProviderCache global del proceso.
                var efInternal = EfTestInternalProviders.Npgsql();
                services.AddScoped<AppDbContext>(sp =>
                {
                    var source = sp.GetRequiredService<NpgsqlDataSource>();
                    var tenant = sp.GetRequiredService<ITenantContext>();
                    var currentSucursal = sp.GetRequiredService<ICurrentSucursal>();
                    if (cachedOptions == null)
                    {
                        cachedOptions = new DbContextOptionsBuilder<AppDbContext>()
                            .UseNpgsql(source)
                            .AddInterceptors(new TestTenantSessionInterceptor(tenant))
                            .UseInternalServiceProvider(efInternal)
                            .Options;
                    }
                    return new AppDbContext(cachedOptions, currentSucursal);
                });
                services.AddSingleton<IArcaClient, FakeArcaClient>();
                // JSON IgnoreCycles ya está configurado en Program.cs para producción
            });
        }
        internal string IssueTestToken(int sucursalId, string permission)
        {
            var credentials = new System.IdentityModel.Tokens.Jwt.JwtSecurityTokenHandler();
            var token = new System.IdentityModel.Tokens.Jwt.JwtSecurityToken("EcommerceEnlatado", "EcommerceEnlatado", new[] { new System.Security.Claims.Claim("sub", "1"), new System.Security.Claims.Claim("sucursal_id", sucursalId.ToString()), new System.Security.Claims.Claim("empresa_id", "1"), new System.Security.Claims.Claim("role", "Admin"), new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.Role, "Admin"), new System.Security.Claims.Claim("perm", permission) }, DateTime.UtcNow, DateTime.UtcNow.AddMinutes(10), new Microsoft.IdentityModel.Tokens.SigningCredentials(new Microsoft.IdentityModel.Tokens.RsaSecurityKey(_rsa), Microsoft.IdentityModel.Tokens.SecurityAlgorithms.RsaSha256));
            return credentials.WriteToken(token);
        }
    }

    internal sealed class FakeArcaClient : IArcaClient
    {
        public Task<int> ObtenerUltimoAutorizadoAsync(ArcaTenantConfig config, int tipo, CancellationToken cancellationToken) => Task.FromResult(0);
        public Task<ComprobanteAutorizacion> SolicitarCaeAsync(ArcaTenantConfig config, ComprobanteSolicitud comprobante, CancellationToken cancellationToken) => Task.FromResult(new ComprobanteAutorizacion(false, 0, DateTime.UtcNow, "rechazo fake", "fake-response"));
        public Task<ArcaComprobanteEstado> ConsultarComprobanteAsync(ArcaTenantConfig config, int tipo, int numero, CancellationToken cancellationToken) => Task.FromResult(new ArcaComprobanteEstado(false, 0, null, null, null));
        public Task<IReadOnlyList<(int Codigo, string Descripcion)>> ObtenerAlicuotasAsync(ArcaTenantConfig config, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<(int, string)>>(Array.Empty<(int, string)>());
    }

    // ITenantContext para tests: configurable por test (SucursalId seteable) y en HTTP lee claim JWT
    // También implementa ICurrentSucursal para AppDbContext
    internal sealed class TestTenantContext(IHttpContextAccessor httpContextAccessor) : ITenantContext, ICurrentSucursal
    {
        private int _sucursalId = 1; // Default sucursal 1 para setup de datos
        public int SucursalId
        {
            get
            {
                // Si hay HttpContext con usuario autenticado, leer claim sucursal_id
                var httpContext = httpContextAccessor.HttpContext;
                if (httpContext?.User.Identity?.IsAuthenticated == true)
                {
                    var claim = httpContext.User.FindFirst("sucursal_id")?.Value;
                    if (int.TryParse(claim, out var fromClaim) && fromClaim > 0)
                        return fromClaim;
                }
                // Fallback: valor configurado por test (para setup directo vía DbContext)
                return _sucursalId;
            }
            set => _sucursalId = value;
        }

        // ICurrentSucursal implementation
        int ICurrentSucursal.SucursalId => SucursalId;
    }

    // Interceptor local para tests RLS directos (sin HTTP) - usa set_config(..., false) como en producción
    internal sealed class DirectTenantInterceptor : DbConnectionInterceptor
    {
        private readonly int _sucursalId;
        public DirectTenantInterceptor(int sucursalId) => _sucursalId = sucursalId;
        public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
        {
            using var cmd = connection.CreateCommand();
            cmd.CommandText = "SELECT set_config('app.current_sucursal', @s, false)";
            var p = cmd.CreateParameter(); p.ParameterName = "s"; p.Value = _sucursalId.ToString(); cmd.Parameters.Add(p);
            cmd.ExecuteNonQuery();
        }
        public override async Task ConnectionOpenedAsync(DbConnection connection, ConnectionEndEventData eventData, CancellationToken ct = default)
        {
            await using var cmd = connection.CreateCommand();
            cmd.CommandText = "SELECT set_config('app.current_sucursal', @s, false)";
            var p = cmd.CreateParameter(); p.ParameterName = "s"; p.Value = _sucursalId.ToString(); cmd.Parameters.Add(p);
            await cmd.ExecuteNonQueryAsync(ct);
        }
    }

    // Interceptor para tests HTTP - lee sucursal del ITenantContext (claim JWT) como en producción
    internal sealed class TestTenantSessionInterceptor(ITenantContext tenant) : DbConnectionInterceptor
    {
        public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
        {
            using var cmd = connection.CreateCommand();
            cmd.CommandText = "SELECT set_config('app.current_sucursal', @s, false)";
            var p = cmd.CreateParameter(); p.ParameterName = "s"; p.Value = tenant.SucursalId.ToString(); cmd.Parameters.Add(p);
            cmd.ExecuteNonQuery();
        }
        public override async Task ConnectionOpenedAsync(DbConnection connection, ConnectionEndEventData eventData, CancellationToken ct = default)
        {
            await using var cmd = connection.CreateCommand();
            cmd.CommandText = "SELECT set_config('app.current_sucursal', @s, false)";
            var p = cmd.CreateParameter(); p.ParameterName = "s"; p.Value = tenant.SucursalId.ToString(); cmd.Parameters.Add(p);
            await cmd.ExecuteNonQueryAsync(ct);
        }
    }

    // ===== NUEVOS TESTS PARA FASE 6h: Primer usuario y aislamiento ===

    /// <summary>
    /// Test: Comando crear-admin + login HTTP real con ecommerce_app.
    /// Verifica el flujo completo: CLI crea admin -> login HTTP funciona -> 2FA flow documentado.
    /// </summary>
    [Xunit.SkippableFactAttribute]
    public async Task CrearAdmin_CLI_Luego_Login_HTTP_Real_OK()
    {
        Xunit.Skip.If(!DockerDisponible, "Docker no disponible");

        // Arrange: Preparar base de datos limpia (el fixture ya lo hizo en InitializeAsync)
        // Pero necesitamos ejecutar el comando CLI crear-admin dentro del contenedor de test.
        // Como TestFactory usa WebApplicationFactory, no podemos ejecutar el CLI directamente.
        // En su lugar, simulamos lo que hace el CLI: crear usuario via DbContext con el mismo hasher.
        
        await using var factory = new TestFactory(_connectionString!);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<PasswordHasher>();

        // Crear usuario admin directamente (simulando CLI)
        var adminEmail = "cliadmin@test.invalid";
        var adminPassword = "CliAdmin-Pass-123!";
        var adminPasswordHash = hasher.Hash(adminPassword);

        var adminUser = new Usuario
        {
            Id = 100, // ID fijo para token
            EmpresaId = 1,
            SucursalId = 1,
            Email = adminEmail,
            PasswordHash = adminPasswordHash,
            NombreCompleto = "CLI Admin Test",
            Rol = RolTipo.Admin,
            Activo = true,
            Requiere2FA = true,
            Creado = DateTime.UtcNow
        };
        db.Usuarios.Add(adminUser);
        await db.SaveChangesAsync();

        // Act: Login HTTP real
        using var client = factory.CreateClient();
        var loginResp = await client.PostAsJsonAsync("/api/v1/auth/login", new { email = adminEmail, password = adminPassword });

        // Assert: Login exitoso (200) pero requiere 2FA (Admin con Requiere2FA=true)
        // Cuando Requiere2FA=true y TOTP no verificado, el accessToken y refreshToken vienen vacíos
        Assert.Equal(HttpStatusCode.OK, loginResp.StatusCode);
        var loginData = await loginResp.Content.ReadFromJsonAsync<JsonElement>();
        
        // accessToken y refreshToken vacíos es el comportamiento esperado cuando requires2FA=true
        Assert.Equal("", loginData.GetProperty("accessToken").GetString());
        Assert.Equal("", loginData.GetProperty("refreshToken").GetString());
        Assert.Equal(0, loginData.GetProperty("expiresIn").GetInt32());
        Assert.True(loginData.GetProperty("requires2FA").GetBoolean()); // Debe requerir 2FA
        
        var totpSetup = loginData.GetProperty("totpSetup");
        Assert.False(string.IsNullOrEmpty(totpSetup.GetProperty("secret").GetString()));
        Assert.False(string.IsNullOrEmpty(totpSetup.GetProperty("qrCodeUrl").GetString()));
        Assert.False(string.IsNullOrEmpty(totpSetup.GetProperty("manualEntryKey").GetString()));

        // Verificar que el hash usado es compatible (Argon2id)
        var userCheck = await db.Usuarios.IgnoreQueryFilters().FirstAsync(u => u.Email == adminEmail);
        Assert.StartsWith("$argon2id$v=19$", userCheck.PasswordHash);
        Assert.True(hasher.Verify(adminPassword, userCheck.PasswordHash));
    }

    [Xunit.SkippableFactAttribute]
    public async Task Admin_AltaInicial2FA_SinToken_EntraYLuegoLoginPideCodigo()
    {
        Xunit.Skip.If(!DockerDisponible, "Docker no disponible");

        await using var factory = new TestFactory(_connectionString!);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<PasswordHasher>();
        var email = "alta2fa@test.invalid";
        var password = "Alta2fa-Pass-123!";
        db.Usuarios.Add(new Usuario { Id = 101, EmpresaId = 1, SucursalId = 1, Email = email, PasswordHash = hasher.Hash(password), NombreCompleto = "Alta 2FA", Rol = RolTipo.Admin, Activo = true, Requiere2FA = true, Creado = DateTime.UtcNow });
        await db.SaveChangesAsync();
        using var client = factory.CreateClient();

        // 1) Primer login: devuelve el secreto para escanear (sin tokens)
        var login1 = await (await client.PostAsJsonAsync("/api/v1/auth/login", new { email, password })).Content.ReadFromJsonAsync<JsonElement>();
        var secret = login1.GetProperty("totpSetup").GetProperty("secret").GetString()!;
        string Codigo() => new OtpNet.Totp(OtpNet.Base32Encoding.ToBytes(secret), step: 30, totpSize: 6).ComputeTotp();

        // 2) El alta se completa SIN token, con email + contraseña + código, y ya entrega la sesión
        var verifyMal = await client.PostAsJsonAsync("/api/v1/auth/2fa/verify", new { code = Codigo(), email, password = "otra-clave" });
        Assert.Equal(HttpStatusCode.Unauthorized, verifyMal.StatusCode);
        var verify = await client.PostAsJsonAsync("/api/v1/auth/2fa/verify", new { code = Codigo(), email, password });
        Assert.Equal(HttpStatusCode.OK, verify.StatusCode);
        var tokens = await verify.Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(string.IsNullOrEmpty(tokens.GetProperty("accessToken").GetString()));

        // 3) Con el 2FA activo, login sin código pide el código (200 requires2FA, sin secreto); con código entra
        var sinCodigo = await (await client.PostAsJsonAsync("/api/v1/auth/login", new { email, password })).Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(sinCodigo.GetProperty("requires2FA").GetBoolean());
        Assert.Equal(JsonValueKind.Null, sinCodigo.GetProperty("totpSetup").ValueKind);
        var conCodigo = await client.PostAsJsonAsync("/api/v1/auth/login", new { email, password, totpCode = Codigo() });
        Assert.Equal(HttpStatusCode.OK, conCodigo.StatusCode);
        Assert.False(string.IsNullOrEmpty((await conCodigo.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("accessToken").GetString()));
    }

    /// <summary>
    /// Test: Aislamiento entre sucursales - usuario sucursal 2 no ve productos sucursal 1.
    /// Usa el comando crear-usuario (simulado) para crear vendedor en sucursal 2.
    /// </summary>
    [Xunit.SkippableFactAttribute]
    public async Task Aislamiento_Sucursal2_NoVe_Productos_Sucursal1()
    {
        Xunit.Skip.If(!DockerDisponible, "Docker no disponible");

        await using var factory = new TestFactory(_connectionString!);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<PasswordHasher>();

        // Configurar tenant context para setup de datos
        var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>() as TestTenantContext;
        tenant!.SucursalId = 1;

        // Asegurar sucursal 2 existe
        if (!await db.Sucursales.AnyAsync(x => x.Id == 2))
        {
            db.Sucursales.Add(new Sucursal { Id = 2, EmpresaId = 1, Nombre = "Sucursal 2 Test", PuntoVentaArca = 2, Activa = true });
            await db.SaveChangesAsync();
        }

        // Crear usuario vendedor en sucursal 2 (simulando crear-usuario CLI)
        var vendedorEmail = "vendedor2@test.invalid";
        var vendedorPassword = "Vendedor2-Pass-123!";
        var vendedorPasswordHash = hasher.Hash(vendedorPassword);

        var vendedor = new Usuario
        {
            Id = 200,
            EmpresaId = 1,
            SucursalId = 2,
            Email = vendedorEmail,
            PasswordHash = vendedorPasswordHash,
            NombreCompleto = "Vendedor Sucursal 2",
            Rol = RolTipo.Vendedor,
            Activo = true,
            Requiere2FA = false,
            Creado = DateTime.UtcNow
        };
        db.Usuarios.Add(vendedor);

        // Crear producto en sucursal 1
        var prodCode = $"ISOL-{Guid.NewGuid():N}"[..12];
        var prodSuc1 = new Producto
        {
            SucursalId = 1,
            Codigo = prodCode,
            Nombre = "Producto Solo Sucursal 1",
            PrecioLista = 100,
            PrecioCosto = 50,
            StockActual = 10,
            Unidad = UnidadMedida.Unidad,
            Activo = true,
            Atributos = new()
        };
        db.Productos.Add(prodSuc1);
        await db.SaveChangesAsync();
        var prodId = prodSuc1.Id;

        // Crear producto en sucursal 2
        tenant.SucursalId = 2;
        var prodSuc2 = new Producto
        {
            SucursalId = 2,
            Codigo = $"ISOL2-{Guid.NewGuid():N}"[..12],
            Nombre = "Producto Solo Sucursal 2",
            PrecioLista = 200,
            PrecioCosto = 100,
            StockActual = 5,
            Unidad = UnidadMedida.Unidad,
            Activo = true,
            Atributos = new()
        };
        db.Productos.Add(prodSuc2);
        await db.SaveChangesAsync();
        var prodId2 = prodSuc2.Id;

        using var client = factory.CreateClient();

        // Login vendedor sucursal 2
        var loginResp = await client.PostAsJsonAsync("/api/v1/auth/login", new { email = vendedorEmail, password = vendedorPassword });
        Assert.Equal(HttpStatusCode.OK, loginResp.StatusCode);
        var loginData = await loginResp.Content.ReadFromJsonAsync<JsonElement>();
        var vendedorToken = loginData.GetProperty("accessToken").GetString();
        Assert.False(string.IsNullOrEmpty(vendedorToken));

        // Vendedor sucursal 2 lista productos - DEBE ver solo sucursal 2
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", vendedorToken);
        var listResp = await client.GetAsync("/api/v1/productos");
        Assert.Equal(HttpStatusCode.OK, listResp.StatusCode);
        var listData = await listResp.Content.ReadFromJsonAsync<JsonElement>();
        var items = listData.GetProperty("data").EnumerateArray().ToList();
        
        // Debe ver el producto de sucursal 2
        Assert.Contains(items, item => item.GetProperty("id").GetInt32() == prodId2);
        // NO debe ver el producto de sucursal 1
        Assert.DoesNotContain(items, item => item.GetProperty("id").GetInt32() == prodId);

        // Vendedor sucursal 2 intenta obtener producto de sucursal 1 por ID - 404
        var getResp = await client.GetAsync($"/api/v1/productos/{prodId}");
        Assert.Equal(HttpStatusCode.NotFound, getResp.StatusCode);

        // Vendedor sucursal 2 intenta modificar producto de sucursal 1 - 404
        var tokenEdit = factory.IssueTestToken(2, "Productos_Actualizar");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokenEdit);
        var updateResp = await client.PutAsJsonAsync($"/api/v1/productos/{prodId}", new { codigo = prodCode, nombre = "Hack", precioLista = 999, precioCosto = 1, stockActual = 0, unidad = "Unidad", activo = true, atributos = new { } });
        Assert.Equal(HttpStatusCode.NotFound, updateResp.StatusCode);

        // Login admin sucursal 1 - DEBE ver ambos (admin tiene acceso global via policies, pero RLS filtra por sucursal del token)
        // NOTA: El admin en sucursal 1 con token sucursal_id=1 solo ve sucursal 1 por RLS.
        // Para ver sucursal 2, necesitaría token con sucursal_id=2.
        var adminToken = factory.IssueTestToken(1, "Productos_Leer");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var adminListResp = await client.GetAsync("/api/v1/productos");
        Assert.Equal(HttpStatusCode.OK, adminListResp.StatusCode);
        var adminListData = await adminListResp.Content.ReadFromJsonAsync<JsonElement>();
        var adminItems = adminListData.GetProperty("data").EnumerateArray().ToList();
        
        // Admin sucursal 1 ve su producto
        Assert.Contains(adminItems, item => item.GetProperty("id").GetInt32() == prodId);
        // Admin sucursal 1 NO ve producto sucursal 2 (RLS por sucursal del token)
        Assert.DoesNotContain(adminItems, item => item.GetProperty("id").GetInt32() == prodId2);
    }
}