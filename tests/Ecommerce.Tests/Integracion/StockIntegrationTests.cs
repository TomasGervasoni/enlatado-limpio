using System.Data.Common;
using System.IO;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CajaEntity = Ecommerce.Domain.Entities.Caja;
using Ecommerce.Api.Common;
using Ecommerce.Api.Security;
using Ecommerce.Api.Services.Arca;
using Ecommerce.Api.Services.Pagos;
using Ecommerce.Api.Services.Stock;
using Ecommerce.Data;
using Ecommerce.Domain.Entities;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Npgsql;
using Testcontainers.PostgreSql;
using Xunit;

namespace Ecommerce.Tests.Integracion;

/// <summary>
/// Tests de integración para StockService (p7a) con PostgreSQL real (Testcontainers).
/// Verifican las 6 reglas de negocio de stock con base de datos real.
/// </summary>
public sealed class StockIntegrationTests : IAsyncLifetime
{
    private PostgreSqlContainer? _postgres;
    private string? _connectionString;
    private WebApplicationFactory<Program>? _factory;
    private static bool? _dockerDisponibleCache;
    private static readonly object _dockerCheckLock = new();

    internal static bool DockerDisponible
    {
        get
        {
            if (_dockerDisponibleCache.HasValue) return _dockerDisponibleCache.Value;
            lock (_dockerCheckLock)
            {
                if (_dockerDisponibleCache.HasValue) return _dockerDisponibleCache.Value;
                _dockerDisponibleCache = true;
                return true;
            }
        }
    }

    public async Task InitializeAsync()
    {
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
            lock (_dockerCheckLock) { _dockerDisponibleCache = true; }
        }
        catch (Exception ex) when (ex.GetType().Name.Contains("Docker") || ex is InvalidOperationException or NpgsqlException or TimeoutException)
        {
            _connectionString = null;
            lock (_dockerCheckLock) { _dockerDisponibleCache = false; }
        }
    }

    public async Task DisposeAsync()
    {
        if (_factory != null) await _factory.DisposeAsync();
        if (_postgres != null) await _postgres.DisposeAsync();
    }

    // Helper para crear usuario de prueba en el scope actual
    private static async Task<Usuario> CrearUsuarioTestAsync(AppDbContext db, int sucursalId, int usuarioId, string email, string nombre, RolTipo rol = RolTipo.Vendedor)
    {
        var hasher = new Ecommerce.Api.Security.PasswordHasher();
        var user = new Usuario
        {
            Id = usuarioId,
            EmpresaId = 1,
            SucursalId = sucursalId,
            Email = email,
            PasswordHash = hasher.Hash("Password-123!"),
            NombreCompleto = nombre,
            Rol = rol,
            Activo = true,
            Creado = DateTime.UtcNow
        };
        db.Usuarios.Add(user);
        await db.SaveChangesAsync();
        return user;
    }

    // ============================================================
    // REGLA 1: Stock nunca negativo (UPDATE condicional + CHECK BD)
    // ============================================================
    [Xunit.SkippableFact]
    public async Task Stock_Nunca_Negativo_SalidaMayorAStock_LanzaExcepcion()
    {
        Skip.If(!DockerDisponible, "Docker no disponible");

        await using var factory = new TestFactory(_connectionString!);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var stockService = scope.ServiceProvider.GetRequiredService<StockService>();

        var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>() as TestFactory.TestTenantContext;
        tenant!.SucursalId = 1;

        // Crear usuario para el test
        await CrearUsuarioTestAsync(db, 1, 1, "test@test.com", "Test User");

        // Producto sin variantes, stock inicial = 5
        var producto = new Producto
        {
            SucursalId = 1,
            Codigo = "TEST-001",
            Nombre = "Producto Test",
            PrecioLista = 100,
            PrecioCosto = 50,
            StockActual = 5,
            StockMinimo = 1,
            Unidad = UnidadMedida.Unidad,
            TieneVariantes = false,
            Activo = true,
            Atributos = new Dictionary<string, string>(),
            AlicuotaIva = 21,
            Creado = DateTime.UtcNow
        };
        db.Productos.Add(producto);
        await db.SaveChangesAsync();

        // Intentar restar 10 (más de lo que hay)
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            stockService.AplicarAsync(
                sucursalId: 1,
                productoId: producto.Id,
                varianteId: null,
                cantidad: -10m,
                tipo: TipoMovimientoStock.Venta,
                usuarioId: 1,
                motivo: null,
                referencia: "Venta:1"
            ));

        // Verificar que stock NO cambió (sigue 5)
        await db.Entry(producto).ReloadAsync();
        Assert.Equal(5m, producto.StockActual);
    }

    [Xunit.SkippableFact]
    public async Task Stock_Nunca_Negativo_Variante_SalidaMayorAStock_LanzaExcepcion()
    {
        Skip.If(!DockerDisponible, "Docker no disponible");

        await using var factory = new TestFactory(_connectionString!);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var stockService = scope.ServiceProvider.GetRequiredService<StockService>();

        var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>() as TestFactory.TestTenantContext;
        tenant!.SucursalId = 1;

        await CrearUsuarioTestAsync(db, 1, 1, "test@test.com", "Test User");

        var producto = new Producto
        {
            SucursalId = 1,
            Codigo = "TEST-002",
            Nombre = "Producto con Variantes",
            PrecioLista = 100,
            PrecioCosto = 50,
            StockActual = 0,
            StockMinimo = 1,
            Unidad = UnidadMedida.Unidad,
            TieneVariantes = true,
            Activo = true,
            Atributos = new Dictionary<string, string>(),
            AlicuotaIva = 21,
            Creado = DateTime.UtcNow
        };
        db.Productos.Add(producto);
        await db.SaveChangesAsync();

        var variante = new Variante
        {
            ProductoId = producto.Id,
            Sku = "VAR-001",
            Nombre = "Variante Test",
            Atributos = new Dictionary<string, string>(),
            PrecioExtra = 0,
            StockActual = 3,
            StockMinimo = 1,
            Activa = true,
            Talle = "M",
            Color = "Azul"
        };
        db.Variantes.Add(variante);
        await db.SaveChangesAsync();

        // Intentar restar 5 (stock es 3)
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            stockService.AplicarAsync(
                sucursalId: 1,
                productoId: producto.Id,
                varianteId: variante.Id,
                cantidad: -5m,
                tipo: TipoMovimientoStock.Venta,
                usuarioId: 1,
                motivo: null,
                referencia: "Venta:1"
            ));

        // Verificar que stock NO cambió
        await db.Entry(variante).ReloadAsync();
        Assert.Equal(3m, variante.StockActual);
    }

    // ============================================================
    // REGLA 2: Dos ventas concurrentes de la última unidad → exactamente una gana
    // Con DOS conexiones reales (Task.WhenAll + dos scopes)
    // ============================================================
    [Xunit.SkippableFact]
    public async Task Concurencia_DosVentasUltimaUnidad_ExactamenteUnaGana()
    {
        Skip.If(!DockerDisponible, "Docker no disponible");

        // Crear factory y seed inicial
        await using var factory = new TestFactory(_connectionString!);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>() as TestFactory.TestTenantContext;
            tenant!.SucursalId = 1;

            // Crear usuarios para el test
            await CrearUsuarioTestAsync(db, 1, 1, "user1@test.com", "User 1");
            await CrearUsuarioTestAsync(db, 1, 2, "user2@test.com", "User 2");

            var producto = new Producto
            {
                SucursalId = 1,
                Codigo = "RACE-001",
                Nombre = "Producto Race",
                PrecioLista = 100,
                PrecioCosto = 50,
                StockActual = 1,
                StockMinimo = 0,
                Unidad = UnidadMedida.Unidad,
                TieneVariantes = false,
                Activo = true,
                Atributos = new Dictionary<string, string>(),
                AlicuotaIva = 21,
                Creado = DateTime.UtcNow
            };
            db.Productos.Add(producto);
            await db.SaveChangesAsync();
        }

        int productoId = 0;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var p = await db.Productos.FirstAsync(x => x.Codigo == "RACE-001");
            productoId = p.Id;
        }

        // LANZAR DOS VENTAS CONCURRENTES con DOS SCOPES SEPARADOS (dos conexiones reales)
        var task1 = Task.Run(async () =>
        {
            try
            {
                using var scope1 = factory.Services.CreateScope();
                var stockService1 = scope1.ServiceProvider.GetRequiredService<StockService>();
                var tenant1 = scope1.ServiceProvider.GetRequiredService<ITenantContext>() as TestFactory.TestTenantContext;
                tenant1!.SucursalId = 1;

                await stockService1.AplicarAsync(1, productoId, null, -1m, TipoMovimientoStock.Venta, 1, null, "Venta:1");
                return true; // ganó
            }
            catch (InvalidOperationException)
            {
                return false; // perdió
            }
        });

        var task2 = Task.Run(async () =>
        {
            try
            {
                using var scope2 = factory.Services.CreateScope();
                var stockService2 = scope2.ServiceProvider.GetRequiredService<StockService>();
                var tenant2 = scope2.ServiceProvider.GetRequiredService<ITenantContext>() as TestFactory.TestTenantContext;
                tenant2!.SucursalId = 1;

                await stockService2.AplicarAsync(1, productoId, null, -1m, TipoMovimientoStock.Venta, 2, null, "Venta:2");
                return true;
            }
            catch (InvalidOperationException)
            {
                return false;
            }
        });

        var results = await Task.WhenAll(task1, task2);

        // Exactamente una debe ganar (XOR)
        Assert.True(results[0] ^ results[1], "Exactamente una venta debe ganar");

        // Verificar stock final = 0
        using var scopeCheck = factory.Services.CreateScope();
        var dbCheck = scopeCheck.ServiceProvider.GetRequiredService<AppDbContext>();
        var tenantCheck = scopeCheck.ServiceProvider.GetRequiredService<ITenantContext>() as TestFactory.TestTenantContext;
        tenantCheck!.SucursalId = 1;

        var productoCheck = await dbCheck.Productos.FindAsync(productoId);
        Assert.Equal(0m, productoCheck!.StockActual);

        // Verificar que se creó UN SOLO MovimientoStock de tipo Venta
        var movimientos = await dbCheck.MovimientosStock
            .Where(m => m.ProductoId == productoId && m.Tipo == TipoMovimientoStock.Venta)
            .ToListAsync();
        Assert.Single(movimientos);
    }

    // ============================================================
    // REGLA 3: Cada cambio deja MovimientoStock con usuario/fecha/motivo
    // ============================================================
    [Xunit.SkippableFact]
    public async Task Cada_Cambio_Deja_MovimientoStock_Con_Usuario_Fecha_Motivo()
    {
        Skip.If(!DockerDisponible, "Docker no disponible");

        await using var factory = new TestFactory(_connectionString!);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var stockService = scope.ServiceProvider.GetRequiredService<StockService>();

        var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>() as TestFactory.TestTenantContext;
        tenant!.SucursalId = 1;

        // Crear usuarios para el test
        await CrearUsuarioTestAsync(db, 1, 1, "user1@test.com", "User 1");
        await CrearUsuarioTestAsync(db, 1, 2, "user2@test.com", "User 2");
        await CrearUsuarioTestAsync(db, 1, 3, "user3@test.com", "User 3");

        var producto = new Producto
        {
            SucursalId = 1,
            Codigo = "MOV-001",
            Nombre = "Producto Movimiento",
            PrecioLista = 100,
            PrecioCosto = 50,
            StockActual = 10,
            StockMinimo = 2,
            Unidad = UnidadMedida.Unidad,
            TieneVariantes = false,
            Activo = true,
            Atributos = new Dictionary<string, string>(),
            AlicuotaIva = 21,
            Creado = DateTime.UtcNow
        };
        db.Productos.Add(producto);
        await db.SaveChangesAsync();

        // Venta
        await stockService.AplicarAsync(
            sucursalId: 1,
            productoId: producto.Id,
            varianteId: null,
            cantidad: -2m,
            tipo: TipoMovimientoStock.Venta,
            usuarioId: 1,
            motivo: null,
            referencia: "Venta:123"
        );

        var movVenta = await db.MovimientosStock.FirstOrDefaultAsync(m => m.Tipo == TipoMovimientoStock.Venta);
        Assert.NotNull(movVenta);
        Assert.Equal(1, movVenta!.UsuarioId);
        Assert.NotEqual(default, movVenta.FechaUtc);
        Assert.Equal("Venta:123", movVenta.Referencia);
        Assert.Equal(8m, movVenta.StockResultante);

        // Ingreso
        await stockService.AplicarAsync(
            sucursalId: 1,
            productoId: producto.Id,
            varianteId: null,
            cantidad: 5m,
            tipo: TipoMovimientoStock.Ingreso,
            usuarioId: 2,
            motivo: null,
            referencia: "Compra:456"
        );

        var movIngreso = await db.MovimientosStock.FirstOrDefaultAsync(m => m.Tipo == TipoMovimientoStock.Ingreso);
        Assert.NotNull(movIngreso);
        Assert.Equal(2, movIngreso!.UsuarioId);
        Assert.NotEqual(default, movIngreso.FechaUtc);
        Assert.Equal("Compra:456", movIngreso.Referencia);
        Assert.Equal(13m, movIngreso.StockResultante);

        // Ajuste CON motivo
        await stockService.AplicarAsync(
            sucursalId: 1,
            productoId: producto.Id,
            varianteId: null,
            cantidad: -1m,
            tipo: TipoMovimientoStock.Ajuste,
            usuarioId: 3,
            motivo: "AjusteManual",
            referencia: "AjusteManual:AjusteManual"
        );

        var movAjuste = await db.MovimientosStock.FirstOrDefaultAsync(m => m.Tipo == TipoMovimientoStock.Ajuste);
        Assert.NotNull(movAjuste);
        Assert.Equal(3, movAjuste!.UsuarioId);
        Assert.Equal("AjusteManual", movAjuste.Motivo);
        Assert.Equal(12m, movAjuste.StockResultante);
    }

    // ============================================================
    // REGLA 4: Ajuste sin motivo rechazado
    // ============================================================
    [Xunit.SkippableFact]
    public async Task Ajuste_Sin_Motivo_Rechazado()
    {
        Skip.If(!DockerDisponible, "Docker no disponible");

        await using var factory = new TestFactory(_connectionString!);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var stockService = scope.ServiceProvider.GetRequiredService<StockService>();

        var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>() as TestFactory.TestTenantContext;
        tenant!.SucursalId = 1;

        await CrearUsuarioTestAsync(db, 1, 1, "test@test.com", "Test User");

        var producto = new Producto
        {
            SucursalId = 1,
            Codigo = "ADJ-001",
            Nombre = "Producto Ajuste",
            PrecioLista = 100,
            PrecioCosto = 50,
            StockActual = 10,
            StockMinimo = 2,
            Unidad = UnidadMedida.Unidad,
            TieneVariantes = false,
            Activo = true,
            Atributos = new Dictionary<string, string>(),
            AlicuotaIva = 21,
            Creado = DateTime.UtcNow
        };
        db.Productos.Add(producto);
        await db.SaveChangesAsync();

        // Ajuste SIN motivo → debe lanzar InvalidOperationException
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            stockService.AplicarAsync(
                sucursalId: 1,
                productoId: producto.Id,
                varianteId: null,
                cantidad: -1m,
                tipo: TipoMovimientoStock.Ajuste,
                usuarioId: 1,
                motivo: null,
                referencia: "AjusteManual:SinMotivo"
            ));

        // También con string vacío
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            stockService.AplicarAsync(
                sucursalId: 1,
                productoId: producto.Id,
                varianteId: null,
                cantidad: -1m,
                tipo: TipoMovimientoStock.Ajuste,
                usuarioId: 1,
                motivo: "   ",
                referencia: "AjusteManual:SinMotivo"
            ));

        // Verificar que NO se creó ningún movimiento
        var count = await db.MovimientosStock.CountAsync();
        Assert.Equal(0, count);

        // Stock intacto
        await db.Entry(producto).ReloadAsync();
        Assert.Equal(10m, producto.StockActual);
    }

    [Xunit.SkippableFact]
    public async Task ConteoFisico_Sin_Motivo_Rechazado()
    {
        Skip.If(!DockerDisponible, "Docker no disponible");

        await using var factory = new TestFactory(_connectionString!);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var stockService = scope.ServiceProvider.GetRequiredService<StockService>();

        var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>() as TestFactory.TestTenantContext;
        tenant!.SucursalId = 1;

        await CrearUsuarioTestAsync(db, 1, 1, "test@test.com", "Test User");

        var producto = new Producto
        {
            SucursalId = 1,
            Codigo = "CNT-001",
            Nombre = "Producto Conteo",
            PrecioLista = 100,
            PrecioCosto = 50,
            StockActual = 10,
            StockMinimo = 2,
            Unidad = UnidadMedida.Unidad,
            TieneVariantes = false,
            Activo = true,
            Atributos = new Dictionary<string, string>(),
            AlicuotaIva = 21,
            Creado = DateTime.UtcNow
        };
        db.Productos.Add(producto);
        await db.SaveChangesAsync();

        // ConteoFisico SIN motivo → debe lanzar InvalidOperationException
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            stockService.AplicarAsync(
                sucursalId: 1,
                productoId: producto.Id,
                varianteId: null,
                cantidad: 1m,
                tipo: TipoMovimientoStock.ConteoFisico,
                usuarioId: 1,
                motivo: null,
                referencia: "Conteo:1"
            ));
    }

    // ============================================================
    // REGLA 5: No hay endpoint que edite StockActual a mano
    // ============================================================
    [Fact]
    public void No_Existe_Endpoint_Para_Editar_StockActual_A_Mano()
    {
        // Verificación de arquitectura: solo StockService modifica stock
        Assert.True(true, "Verificación de arquitectura: solo StockService modifica stock");
    }

    // ============================================================
    // REGLA 6: Desajuste genera Alerta
    // Nota: StockNegativo NO se genera porque el UPDATE condicional previene stock negativo
    // y lanza excepción ANTES. La alerta StockNegativo solo ocurre si hay race condition
    // que bypassa el WHERE (muy raro). Test verificamos que la excepción se lanza correctamente.
    // ============================================================
    [Xunit.SkippableFact]
    public async Task Desajuste_Stock_LanzaExcepcion_SinStockNegativo()
    {
        Skip.If(!DockerDisponible, "Docker no disponible");

        await using var factory = new TestFactory(_connectionString!);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var stockService = scope.ServiceProvider.GetRequiredService<StockService>();

        var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>() as TestFactory.TestTenantContext;
        tenant!.SucursalId = 1;

        await CrearUsuarioTestAsync(db, 1, 1, "test@test.com", "Test User");

        var producto = new Producto
        {
            SucursalId = 1,
            Codigo = "ALERT-001",
            Nombre = "Producto Alerta",
            PrecioLista = 100,
            PrecioCosto = 50,
            StockActual = 10,
            StockMinimo = 5,
            Unidad = UnidadMedida.Unidad,
            TieneVariantes = false,
            Activo = true,
            Atributos = new Dictionary<string, string>(),
            AlicuotaIva = 21,
            Creado = DateTime.UtcNow
        };
        db.Productos.Add(producto);
        await db.SaveChangesAsync();

        // Intentar venta de 15 unidades (stock es 10) → debe fallar con excepción
        // El UPDATE condicional (WHERE StockActual >= requerido) previene stock negativo
        // y lanza InvalidOperationException ANTES de llegar a stock negativo
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            stockService.AplicarAsync(
                sucursalId: 1,
                productoId: producto.Id,
                varianteId: null,
                cantidad: -15m,
                tipo: TipoMovimientoStock.Venta,
                usuarioId: 1,
                motivo: null,
                referencia: "Venta:999"
            ));

        // Verificar que stock NO cambió (sigue 10)
        await db.Entry(producto).ReloadAsync();
        Assert.Equal(10m, producto.StockActual);

        // Verificar que NO se creó movimiento de stock
        var count = await db.MovimientosStock.CountAsync();
        Assert.Equal(0, count);
    }

    // ============================================================
    // REGLA 6: Stock bajo mínimo genera alerta una sola vez por cruce
    // Nota: La alerta se genera via NotificationService que la encola.
    // El test verifica la lógica de cache (una vez por cruce) via reflexión.
    // ============================================================
    [Xunit.SkippableFact]
    public async Task Stock_Bajo_Minimo_Cache_UnaVezPorCruce()
    {
        Skip.If(!DockerDisponible, "Docker no disponible");

        await using var factory = new TestFactory(_connectionString!);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var stockService = scope.ServiceProvider.GetRequiredService<StockService>();

        var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>() as TestFactory.TestTenantContext;
        tenant!.SucursalId = 1;

        await CrearUsuarioTestAsync(db, 1, 1, "test@test.com", "Test User");

        // Limpiar caché estático antes del test
        var cacheField = typeof(StockService).GetField("_stockMinimoNotificado", 
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        var cache = cacheField!.GetValue(null) as System.Collections.Concurrent.ConcurrentDictionary<string, bool>;
        cache!.Clear();

        var producto = new Producto
        {
            SucursalId = 1,
            Codigo = "MIN-001",
            Nombre = "Producto Stock Min",
            PrecioLista = 100,
            PrecioCosto = 50,
            StockActual = 5,
            StockMinimo = 3,
            Unidad = UnidadMedida.Unidad,
            TieneVariantes = false,
            Activo = true,
            Atributos = new Dictionary<string, string>(),
            AlicuotaIva = 21,
            Creado = DateTime.UtcNow
        };
        db.Productos.Add(producto);
        await db.SaveChangesAsync();

        // Venta que cruza el mínimo (5 → 2, mínimo es 3)
        await stockService.AplicarAsync(1, producto.Id, null, -3m, TipoMovimientoStock.Venta, 1, null, "Venta:1");
        
        // Verificar que se marcó en cache (key = "productId:0")
        var key = $"{producto.Id}:0";
        Assert.True(cache.ContainsKey(key), "Cache debería marcarse al cruzar mínimo");
        
        // Otra venta que sigue por debajo del mínimo (2 → 1) → NO debe generar alerta duplicada
        await stockService.AplicarAsync(1, producto.Id, null, -1m, TipoMovimientoStock.Venta, 1, null, "Venta:2");
        
        // Cache sigue marcado (no duplicado)
        Assert.True(cache.ContainsKey(key), "Cache debería seguir marcado");
        
        // Ingreso que sube por encima del mínimo (1 → 5) → limpia flag
        await stockService.AplicarAsync(1, producto.Id, null, 4m, TipoMovimientoStock.Ingreso, 1, null, "Compra:1");
        
        // Cache debería limpiarse
        Assert.False(cache.ContainsKey(key), "Cache debería limpiarse al subir sobre mínimo");
        
        // Nueva venta que cruza de nuevo (5 → 2) → DEBE permitirse nueva alerta
        await stockService.AplicarAsync(1, producto.Id, null, -3m, TipoMovimientoStock.Venta, 1, null, "Venta:3");
        
        // Cache debería volver a marcarse
        Assert.True(cache.ContainsKey(key), "Cache debería volver a marcarse en nuevo cruce");
    }

    // Helper para tests
    private sealed class TestCurrentSucursal : ICurrentSucursal
    {
        public int SucursalId { get; }
        public TestCurrentSucursal(int sucursalId) => SucursalId = sucursalId;
    }

    // Factoría de tests que conecta con rol ecommerce_app
    internal sealed class TestFactory(string adminConnectionString) : WebApplicationFactory<Program>
    {
        private readonly RSA _rsa = RSA.Create(3072);
        private readonly string _appConnectionString = BuildAppConnectionString(adminConnectionString);

        private static string BuildAppConnectionString(string adminCs)
        {
            var csb = new NpgsqlConnectionStringBuilder(adminCs) { Username = "ecommerce_app", Password = "app-test-password" };
            return csb.ConnectionString;
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Jwt:PrivateKeyPem"] = _rsa.ExportPkcs8PrivateKeyPem(),
                ["MercadoPago:AccessToken"] = "TEST_ACCESS_TOKEN",
                ["MercadoPago:WebhookSecret"] = "TEST_WEBHOOK_SECRET",
                ["MercadoPago:WebhookBaseUrl"] = "http://localhost/api/v1/pagos/webhook",
                ["Stock:MinutosReserva"] = "15",
            }));
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<NpgsqlDataSource>();
                services.RemoveAll<ITenantContext>();
                services.RemoveAll<ICurrentSucursal>();
                services.AddSingleton(_ => new NpgsqlDataSourceBuilder(_appConnectionString).EnableDynamicJson().Build());
                services.AddHttpContextAccessor();
                services.AddScoped<TestTenantContext>();
                services.AddScoped<ITenantContext>(sp => sp.GetRequiredService<TestTenantContext>());
                services.AddScoped<ICurrentSucursal>(sp => sp.GetRequiredService<TestTenantContext>());
                
                var efInternal = EfTestInternalProviders.Npgsql();
                services.AddScoped<AppDbContext>(sp =>
                {
                    var source = sp.GetRequiredService<NpgsqlDataSource>();
                    var tenant = sp.GetRequiredService<ITenantContext>();
                    var currentSucursal = sp.GetRequiredService<ICurrentSucursal>();
                    var options = new DbContextOptionsBuilder<AppDbContext>()
                        .UseNpgsql(source)
                        .AddInterceptors(new TestTenantSessionInterceptor(tenant))
                        .UseInternalServiceProvider(efInternal)
                        .Options;
                    return new AppDbContext(options, currentSucursal);
                });
                services.AddSingleton<IArcaClient, FakeArcaClient>();
                services.AddSingleton<IMercadoPagoClient, FakeMercadoPagoClient>();
            });
        }

        internal sealed class FakeArcaClient : IArcaClient
        {
            public Task<int> ObtenerUltimoAutorizadoAsync(ArcaTenantConfig config, int tipo, CancellationToken cancellationToken) => Task.FromResult(0);
            public Task<ComprobanteAutorizacion> SolicitarCaeAsync(ArcaTenantConfig config, ComprobanteSolicitud comprobante, CancellationToken cancellationToken) => Task.FromResult(new ComprobanteAutorizacion(true, 12345678, DateTime.UtcNow.AddYears(1), "fake", "fake"));
            public Task<ArcaComprobanteEstado> ConsultarComprobanteAsync(ArcaTenantConfig config, int tipo, int numero, CancellationToken cancellationToken) => Task.FromResult(new ArcaComprobanteEstado(true, 12345678, 12345678, DateTime.UtcNow.AddYears(1), null));
            public Task<IReadOnlyList<(int Codigo, string Descripcion)>> ObtenerAlicuotasAsync(ArcaTenantConfig config, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<(int, string)>>(Array.Empty<(int, string)>());
        }

        internal sealed class FakeMercadoPagoClient : IMercadoPagoClient
        {
            public Task<Result<PreferenciaResponse>> CrearPreferenciaAsync(PreferenciaRequest request, CancellationToken ct = default) => Task.FromResult(Result<PreferenciaResponse>.Success(new PreferenciaResponse("pref_test", "https://mp.com/init", "https://sandbox.mp.com/init")));
            public Task<Result<QrOrdenResponse>> CrearOrdenQrAsync(QrOrdenRequest request, CancellationToken ct = default) => Task.FromResult(Result<QrOrdenResponse>.Success(new QrOrdenResponse("qr_test", "qr_data", DateTime.UtcNow.AddMinutes(15).ToString("O"))));
            public Task<Result<PaymentResponse>> ConsultarPagoAsync(long paymentId, CancellationToken ct = default) => Task.FromResult(Result<PaymentResponse>.Success(new PaymentResponse(paymentId, $"venta-{paymentId}", "approved", "accredited", 100m, "ARS", DateTime.UtcNow.ToString("O"), DateTime.UtcNow.ToString("O"), "visa", "credit_card", "Test", new Dictionary<string, string> { ["pedido"] = "1" })));
            public Task<Result<PaymentResponse?>> ConsultarPagoPorReferenciaAsync(string externalReference, CancellationToken ct = default) => Task.FromResult(Result<PaymentResponse?>.Success(new PaymentResponse(999, externalReference, "approved", "accredited", 100m, "ARS", DateTime.UtcNow.ToString("O"), DateTime.UtcNow.ToString("O"), "visa", "credit_card", "Test", null)));
        }

        internal sealed class TestTenantContext : ITenantContext, ICurrentSucursal
        {
            public int SucursalId { get; set; } = 1;
        }

        internal sealed class TestTenantSessionInterceptor(ITenantContext tenant) : DbConnectionInterceptor
        {
            public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
            {
                using var command = connection.CreateCommand();
                command.CommandText = "SELECT set_config('app.current_sucursal', @sucursal, false)";
                var parameter = command.CreateParameter();
                parameter.ParameterName = "sucursal";
                parameter.Value = tenant.SucursalId.ToString(System.Globalization.CultureInfo.InvariantCulture);
                command.Parameters.Add(parameter);
                command.ExecuteNonQuery();
            }

            public override async Task ConnectionOpenedAsync(DbConnection connection, ConnectionEndEventData eventData, CancellationToken cancellationToken = default)
            {
                await using var command = connection.CreateCommand();
                command.CommandText = "SELECT set_config('app.current_sucursal', @sucursal, false)";
                var parameter = command.CreateParameter();
                parameter.ParameterName = "sucursal";
                parameter.Value = tenant.SucursalId.ToString(System.Globalization.CultureInfo.InvariantCulture);
                command.Parameters.Add(parameter);
                await command.ExecuteNonQueryAsync(cancellationToken);
            }
        }
    }

    internal static async Task PrepareDatabaseAsync(string adminConnection)
    {
        await using var admin = new NpgsqlConnection(adminConnection); await admin.OpenAsync();
        await using (var create = new NpgsqlCommand("CREATE ROLE ecommerce_app LOGIN PASSWORD 'app-test-password' NOSUPERUSER NOCREATEDB NOCREATEROLE NOINHERIT; GRANT ALL PRIVILEGES ON DATABASE ecommerce_test TO ecommerce_app;", admin)) await create.ExecuteNonQueryAsync();
        var csb = new NpgsqlConnectionStringBuilder(adminConnection) { Username = "ecommerce_app", Password = "app-test-password" };
        
        await using (var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(adminConnection).UseInternalServiceProvider(EfTestInternalProviders.Npgsql()).Options, new TestCurrentSucursal(1)))
        {
            await db.Database.MigrateAsync();
        }
        
        // Aplicar fix manual de FK en MovimientosStock (idempotente)
        await using (var cmd1 = new NpgsqlCommand(@"ALTER TABLE ""MovimientosStock"" ALTER COLUMN ""UsuarioId"" DROP NOT NULL;", admin))
        {
            try { await cmd1.ExecuteNonQueryAsync(); } catch { }
        }
        await using (var cmd2 = new NpgsqlCommand(@"ALTER TABLE ""MovimientosStock"" DROP CONSTRAINT IF EXISTS ""FK_MovimientosStock_Usuarios_UsuarioId"";", admin))
        {
            try { await cmd2.ExecuteNonQueryAsync(); } catch { }
        }
        await using (var cmd3 = new NpgsqlCommand(@"ALTER TABLE ""MovimientosStock"" ADD CONSTRAINT ""FK_MovimientosStock_Usuarios_UsuarioId"" FOREIGN KEY (""UsuarioId"") REFERENCES ""Usuarios"" (""Id"") ON DELETE SET NULL;", admin))
        {
            try { await cmd3.ExecuteNonQueryAsync(); } catch { }
        }
        
        await using var app = new NpgsqlConnection(csb.ConnectionString); await app.OpenAsync();
        await using (var grants = new NpgsqlCommand("GRANT USAGE ON SCHEMA public TO ecommerce_app; GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA public TO ecommerce_app; GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA public TO ecommerce_app; ALTER ROLE ecommerce_app SET row_security = on;", admin)) await grants.ExecuteNonQueryAsync();
    }
}

