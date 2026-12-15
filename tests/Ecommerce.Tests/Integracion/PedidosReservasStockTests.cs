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
using Microsoft.EntityFrameworkCore.Diagnostics; // ConnectionEndEventData (interceptor)
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Npgsql;
using Testcontainers.PostgreSql;
using Xunit;

namespace Ecommerce.Tests.Integracion;

/// <summary>
/// Tests de integración para Pedidos, Reservas de Stock y Webhook MercadoPago (p7c).
/// Requieren Docker (Testcontainers PostgreSQL).
/// </summary>
public sealed class PedidosReservasStockTests : IAsyncLifetime
{
    private PostgreSqlContainer? _postgres;
    private string? _connectionString;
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

    // ============================================================
    // TEST 1: Reserva descuenta stock disponible
    // ============================================================
    [Xunit.SkippableFact]
    public async Task ReservaDescuentaStockDisponible()
    {
        Skip.If(!DockerDisponible, "Docker no disponible");

        await using var factory = new TestFactory(_connectionString!);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<PasswordHasher>();

        var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>() as TestTenantContext;
        tenant!.SucursalId = 1;

        // Crear usuario, producto, caja, arqueo
        var user = new Usuario { Id = 1, EmpresaId = 1, SucursalId = 1, Email = "stock@test.invalid", NombreCompleto = "Stock Test", Rol = RolTipo.Vendedor, Activo = true, PasswordHash = hasher.Hash("Password-123!") };
        db.Usuarios.Add(user);
        var uniqueCode = $"STOCK-{Guid.NewGuid():N}"[..12];
        var product = new Producto { SucursalId = 1, Codigo = uniqueCode, Nombre = "Producto Stock Test", PrecioLista = 100, PrecioCosto = 50, StockActual = 10, Unidad = UnidadMedida.Unidad, Activo = true, Atributos = new() };
        db.Productos.Add(product);
        var caja = new CajaEntity { SucursalId = 1, Nombre = "Caja stock", Activa = true };
        db.Cajas.Add(caja);
        await db.SaveChangesAsync();
        var arqueo = new ArqueoCaja { SucursalId = 1, CajaId = caja.Id, UsuarioId = user.Id, Apertura = DateTime.UtcNow, EfectivoInicial = 10000, EfectivoFinal = 0, EfectivoSistema = 0, Diferencia = 0, Estado = EstadoArqueo.Abierto };
        db.ArqueosCaja.Add(arqueo);
        await db.SaveChangesAsync();

        using var client = factory.CreateClient();
        // Checkout anónimo (AllowAnonymous)
        var response = await client.PostAsJsonAsync("/api/v1/pedidos/checkout", new
        {
            items = new[] { new { productoId = product.Id, cantidad = 3m, precioUnitario = 100m } },
            clienteId = (int?)null,
            referenciaPago = "test-payment-123"
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<JsonElement>();
        var pedidoId = result.GetProperty("pedidoId").GetInt32();
        var reservas = result.GetProperty("reservas").EnumerateArray().ToList();
        Assert.Single(reservas);
        Assert.Equal(3m, reservas[0].GetProperty("cantidad").GetDecimal());

        // Verificar que el stock se descontó (StockActual = 7)
        await db.Entry(product).ReloadAsync();
        Assert.Equal(7m, product.StockActual);

        // Verificar reserva creada en BD
        var reserva = await db.ReservasStock.FirstOrDefaultAsync(r => r.PedidoId == pedidoId);
        Assert.NotNull(reserva);
        Assert.Equal(EstadoReservaStock.Activa, reserva!.Estado);
        Assert.Equal(3m, reserva.Cantidad);
    }

    [SkippableFact]
    public async Task Checkout_IgnoraPrecioDelCliente_UsaPrecioDelServidor()
    {
        Skip.If(!DockerDisponible, "Docker no disponible");

        await using var factory = new TestFactory(_connectionString!);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        (scope.ServiceProvider.GetRequiredService<ITenantContext>() as TestTenantContext)!.SucursalId = 1;
        var product = new Producto { SucursalId = 1, Codigo = $"PRC-{Guid.NewGuid():N}"[..12], Nombre = "Precio servidor", PrecioLista = 100, PrecioCosto = 50, StockActual = 10, Unidad = UnidadMedida.Unidad };
        db.Productos.Add(product);
        await db.SaveChangesAsync();

        using var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/v1/pedidos/checkout", new
        {
            items = new[] { new { productoId = product.Id, cantidad = 3m, precioUnitario = 0m } },
            clienteId = (int?)null,
            referenciaPago = "precio-cliente"
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(300m, result.GetProperty("total").GetDecimal());
    }

    [Fact]
    public void RutasPublicas_SoloPedidosYCompartir()
    {
        Assert.True(Ecommerce.Api.Security.TenantMiddleware.EsRutaPublica("/api/v1/pedidos/catalogo"));
        Assert.True(Ecommerce.Api.Security.TenantMiddleware.EsRutaPublica("/compartir/producto/6"));
        Assert.False(Ecommerce.Api.Security.TenantMiddleware.EsRutaPublica("/api/v1/productos"));
        Assert.False(Ecommerce.Api.Security.TenantMiddleware.EsRutaPublica("/api/v1/auth/login"));
    }

    // ============================================================
    // TEST 2: Reserva vence y libera stock (BackgroundService)
    // ============================================================
    [Xunit.SkippableFact]
    public async Task ReservaVenceYLiberaStock()
    {
        Skip.If(!DockerDisponible, "Docker no disponible");

        await using var factory = new TestFactory(_connectionString!);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<PasswordHasher>();

        var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>() as TestTenantContext;
        tenant!.SucursalId = 1;

        var user = new Usuario { Id = 1, EmpresaId = 1, SucursalId = 1, Email = "expire@test.invalid", NombreCompleto = "Expire Test", Rol = RolTipo.Vendedor, Activo = true, PasswordHash = hasher.Hash("Password-123!") };
        db.Usuarios.Add(user);
        var uniqueCode = $"EXP-{Guid.NewGuid():N}"[..12];
        var product = new Producto { SucursalId = 1, Codigo = uniqueCode, Nombre = "Producto Expire", PrecioLista = 50, PrecioCosto = 20, StockActual = 5, Unidad = UnidadMedida.Unidad, Activo = true, Atributos = new() };
        db.Productos.Add(product);
        await db.SaveChangesAsync();

        using var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/v1/pedidos/checkout", new
        {
            items = new[] { new { productoId = product.Id, cantidad = 2m, precioUnitario = 50m } }
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<JsonElement>();
        var pedidoId = result.GetProperty("pedidoId").GetInt32();

        await db.Entry(product).ReloadAsync();
        Assert.Equal(3m, product.StockActual); // 5 - 2 = 3

        // Manipular reserva para que esté vencida (VenceUtc en el pasado)
        var reserva = await db.ReservasStock.FirstAsync(r => r.PedidoId == pedidoId);
        reserva.VenceUtc = DateTime.UtcNow.AddMinutes(-10);
        await db.SaveChangesAsync();

        // Ejecutar BackgroundService manualmente
        var stockService = scope.ServiceProvider.GetRequiredService<StockService>();
        var liberadas = await stockService.LiberarReservasVencidasAsync(0);

        Assert.Single(liberadas);
        Assert.Equal(EstadoReservaStock.Liberada, liberadas[0].Estado);

        // Verificar que stock se restauró
        await db.Entry(product).ReloadAsync();
        Assert.Equal(5m, product.StockActual); // Restaurado a 5
    }

    // ============================================================
    // TEST 3: Webhook con firma inválida → 401 sin tocar stock
    // ============================================================
    [Xunit.SkippableFact]
    public async Task WebhookFirmaInvalida_Retorna401_NoTocaStock()
    {
        Skip.If(!DockerDisponible, "Docker no disponible");

        await using var factory = new TestFactory(_connectionString!);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<PasswordHasher>();

        var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>() as TestTenantContext;
        tenant!.SucursalId = 1;

        var user = new Usuario { Id = 1, EmpresaId = 1, SucursalId = 1, Email = "webhook@test.invalid", NombreCompleto = "Webhook Test", Rol = RolTipo.Vendedor, Activo = true, PasswordHash = hasher.Hash("Password-123!") };
        db.Usuarios.Add(user);
        var uniqueCode = $"WH-{Guid.NewGuid():N}"[..12];
        var product = new Producto { SucursalId = 1, Codigo = uniqueCode, Nombre = "Producto Webhook", PrecioLista = 100, PrecioCosto = 50, StockActual = 5, Unidad = UnidadMedida.Unidad, Activo = true, Atributos = new() };
        db.Productos.Add(product);
        await db.SaveChangesAsync();

        using var client = factory.CreateClient();
        var checkoutResp = await client.PostAsJsonAsync("/api/v1/pedidos/checkout", new
        {
            items = new[] { new { productoId = product.Id, cantidad = 1m, precioUnitario = 100m } },
            referenciaPago = "payment-invalid-sig"
        });

        Assert.Equal(HttpStatusCode.OK, checkoutResp.StatusCode);
        var checkoutResult = await checkoutResp.Content.ReadFromJsonAsync<JsonElement>();
        var pedidoId = checkoutResult.GetProperty("pedidoId").GetInt32();

        await db.Entry(product).ReloadAsync();
        Assert.Equal(4m, product.StockActual); // 5 - 1 = 4

        // Enviar webhook con firma inválida
        var webhookPayload = $$"""
        {
            "action": "payment.updated",
            "data": { "id": 999999999 }
        }
        """;

        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/pagos/webhook")
        {
            Content = new StringContent(webhookPayload, Encoding.UTF8, "application/json")
        };
        request.Headers.Add("x-signature", "ts=1234567890,v1=invalid");
        request.Headers.Add("x-request-id", "req-123");

        var webhookResp = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, webhookResp.StatusCode);

        // Verificar que NO se tocó el stock ni la reserva
        await db.Entry(product).ReloadAsync();
        Assert.Equal(4m, product.StockActual); // Sigue siendo 4

        var reserva = await db.ReservasStock.FirstOrDefaultAsync(r => r.PedidoId == pedidoId);
        Assert.NotNull(reserva);
        Assert.Equal(EstadoReservaStock.Activa, reserva!.Estado); // Sigue activa
    }

    // ============================================================
    // TEST 4: Webhook aprobado descuenta una sola vez (idempotencia + concurrencia)
    // ============================================================
    [Xunit.SkippableFact]
    public async Task WebhookAprobado_Idempotente_UnaSolaVez()
    {
        Skip.If(!DockerDisponible, "Docker no disponible");

        await using var factory = new TestFactory(_connectionString!);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<PasswordHasher>();

        var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>() as TestTenantContext;
        tenant!.SucursalId = 1;

        var user = new Usuario { Id = 1, EmpresaId = 1, SucursalId = 1, Email = "idem@test.invalid", NombreCompleto = "Idem Test", Rol = RolTipo.Vendedor, Activo = true, PasswordHash = hasher.Hash("Password-123!") };
        db.Usuarios.Add(user);
        var uniqueCode = $"IDEM-{Guid.NewGuid():N}"[..12];
        var product = new Producto { SucursalId = 1, Codigo = uniqueCode, Nombre = "Producto Idem", PrecioLista = 100, PrecioCosto = 50, StockActual = 5, Unidad = UnidadMedida.Unidad, Activo = true, Atributos = new() };
        db.Productos.Add(product);
        var caja = new CajaEntity { SucursalId = 1, Nombre = "Caja idem", Activa = true };
        db.Cajas.Add(caja);
        await db.SaveChangesAsync();
        var arqueo = new ArqueoCaja { SucursalId = 1, CajaId = caja.Id, UsuarioId = user.Id, Apertura = DateTime.UtcNow, EfectivoInicial = 10000, EfectivoFinal = 0, EfectivoSistema = 0, Diferencia = 0, Estado = EstadoArqueo.Abierto };
        db.ArqueosCaja.Add(arqueo);
        await db.SaveChangesAsync();

        using var client = factory.CreateClient();
        var checkoutResp = await client.PostAsJsonAsync("/api/v1/pedidos/checkout", new
        {
            items = new[] { new { productoId = product.Id, cantidad = 1m, precioUnitario = 100m } },
            referenciaPago = "payment-idem-123"
        });

        Assert.Equal(HttpStatusCode.OK, checkoutResp.StatusCode);
        var checkoutResult = await checkoutResp.Content.ReadFromJsonAsync<JsonElement>();
        var pedidoId = checkoutResult.GetProperty("pedidoId").GetInt32();

        await db.Entry(product).ReloadAsync();
        Assert.Equal(4m, product.StockActual); // 5 - 1 = 4

        // Simular webhook aprobado - usar FakeMercadoPagoClient que devuelve aprobado
        // El FakeMercadoPagoClient en TestFactory devuelve estado Aprobado para cualquier payment_id
        var webhookPayload = $$"""
        {
            "action": "payment.updated",
            "data": { "id": 888888888 }
        }
        """;

        // Firmar correctamente para TEST_WEBHOOK_SECRET
        var secret = "TEST_WEBHOOK_SECRET";
        var ts = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var signedString = $"id:888888888;request-id:req-idem;ts:{ts};";
        var keyBytes = Encoding.UTF8.GetBytes(secret);
        var messageBytes = Encoding.UTF8.GetBytes(signedString);
        using var hmac = new HMACSHA256(keyBytes);
        var hash = hmac.ComputeHash(messageBytes);
        var signature = $"ts={ts},v1={Convert.ToHexString(hash).ToLower()}";

        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/pagos/webhook")
        {
            Content = new StringContent(webhookPayload, Encoding.UTF8, "application/json")
        };
        request.Headers.Add("x-signature", signature);
        request.Headers.Add("x-request-id", "req-idem");

        // Idempotencia: el MISMO payment id llega 3 veces EN PARALELO (concurrente).
        // Un HttpRequestMessage no se puede reusar → se clona por envío.
        HttpRequestMessage NuevaReqWebhook()
        {
            var r = new HttpRequestMessage(HttpMethod.Post, "/api/v1/pagos/webhook")
            {
                Content = new StringContent(webhookPayload, Encoding.UTF8, "application/json")
            };
            r.Headers.Add("x-signature", signature);
            r.Headers.Add("x-request-id", "req-idem");
            return r;
        }

        var respuestas = await Task.WhenAll(
            client.SendAsync(NuevaReqWebhook()),
            client.SendAsync(NuevaReqWebhook()),
            client.SendAsync(NuevaReqWebhook()));

        Assert.All(respuestas, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));

        // Verificar que stock sigue siendo 4 (no se descontó más)
        await db.Entry(product).ReloadAsync();
        Assert.Equal(4m, product.StockActual);

        // Verificar que se creó una sola venta
        var ventas = await db.Ventas.Where(v => v.SucursalId == 1 && v.Observaciones != null && v.Observaciones.Contains("payment-idem-123")).ToListAsync();
        Assert.Single(ventas);

        // Verificar un solo pago
        var pagos = await db.Pagos.Where(p => p.ReferenciaExterna == "888888888").ToListAsync();
        Assert.Single(pagos);
        Assert.Equal(EstadoPago.Aprobado, pagos[0].Estado);
    }

    // ============================================================
    // TEST 5: Webhook rechazado libera reserva
    // ============================================================
    [Xunit.SkippableFact]
    public async Task WebhookRechazado_LiberaReserva()
    {
        Skip.If(!DockerDisponible, "Docker no disponible");

        await using var factory = new TestFactory(_connectionString!);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<PasswordHasher>();

        var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>() as TestTenantContext;
        tenant!.SucursalId = 1;

        var user = new Usuario { Id = 1, EmpresaId = 1, SucursalId = 1, Email = "reject@test.invalid", NombreCompleto = "Reject Test", Rol = RolTipo.Vendedor, Activo = true, PasswordHash = hasher.Hash("Password-123!") };
        db.Usuarios.Add(user);
        var uniqueCode = $"REJ-{Guid.NewGuid():N}"[..12];
        var product = new Producto { SucursalId = 1, Codigo = uniqueCode, Nombre = "Producto Reject", PrecioLista = 100, PrecioCosto = 50, StockActual = 5, Unidad = UnidadMedida.Unidad, Activo = true, Atributos = new() };
        db.Productos.Add(product);
        await db.SaveChangesAsync();

        using var client = factory.CreateClient();
        var checkoutResp = await client.PostAsJsonAsync("/api/v1/pedidos/checkout", new
        {
            items = new[] { new { productoId = product.Id, cantidad = 2m, precioUnitario = 100m } },
            referenciaPago = "payment-reject-123"
        });

        Assert.Equal(HttpStatusCode.OK, checkoutResp.StatusCode);
        var checkoutResult = await checkoutResp.Content.ReadFromJsonAsync<JsonElement>();
        var pedidoId = checkoutResult.GetProperty("pedidoId").GetInt32();

        await db.Entry(product).ReloadAsync();
        Assert.Equal(3m, product.StockActual); // 5 - 2 = 3

        // Simular webhook RECHAZADO - el FakeMercadoPagoClient devuelve Aprobado por defecto
        // Para testear rechazado, necesitamos un payment_id que el fake devuelva como Rechazado
        // El FakeMercadoPagoClient actual no soporta esto, así que testeamos via StockService directo
        var stockService = scope.ServiceProvider.GetRequiredService<StockService>();
        var reserva = await db.ReservasStock.FirstAsync(r => r.PedidoId == pedidoId);
        
        var liberado = await stockService.LiberarReservaAsync(reserva.Id, "Pago rechazado", 0);
        Assert.True(liberado);

        await db.Entry(product).ReloadAsync();
        Assert.Equal(5m, product.StockActual); // Restaurado

        var reservaActualizada = await db.ReservasStock.FindAsync(reserva.Id);
        Assert.Equal(EstadoReservaStock.Liberada, reservaActualizada!.Estado);

        var pedido = await db.Pedidos.FindAsync(pedidoId);
        Assert.Equal(EstadoPedido.Cancelado, pedido!.Estado);
    }

    // ============================================================
    // TEST 6: Carrera local vs web por la última unidad
    // ============================================================
    [Xunit.SkippableFact]
    public async Task CarreraLocalVsWeb_UltimaUnidad_UnaGana()
    {
        Skip.If(!DockerDisponible, "Docker no disponible");

        await using var factory = new TestFactory(_connectionString!);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<PasswordHasher>();
        var stockService = scope.ServiceProvider.GetRequiredService<StockService>();

        var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>() as TestTenantContext;
        tenant!.SucursalId = 1;

        var user = new Usuario { Id = 1, EmpresaId = 1, SucursalId = 1, Email = "race@test.invalid", NombreCompleto = "Race Test", Rol = RolTipo.Vendedor, Activo = true, PasswordHash = hasher.Hash("Password-123!") };
        db.Usuarios.Add(user);
        var uniqueCode = $"RACE-{Guid.NewGuid():N}"[..12];
        var product = new Producto { SucursalId = 1, Codigo = uniqueCode, Nombre = "Producto Race", PrecioLista = 100, PrecioCosto = 50, StockActual = 1, Unidad = UnidadMedida.Unidad, Activo = true, Atributos = new() };
        db.Productos.Add(product);
        var caja = new CajaEntity { SucursalId = 1, Nombre = "Caja race", Activa = true };
        db.Cajas.Add(caja);
        await db.SaveChangesAsync();
        var arqueo = new ArqueoCaja { SucursalId = 1, CajaId = caja.Id, UsuarioId = user.Id, Apertura = DateTime.UtcNow, EfectivoInicial = 10000, EfectivoFinal = 0, EfectivoSistema = 0, Diferencia = 0, Estado = EstadoArqueo.Abierto };
        db.ArqueosCaja.Add(arqueo);
        await db.SaveChangesAsync();

        using var client = factory.CreateClient();

        // LANZAR CONCURRENTES:
        // 1. Checkout web (crea reserva por 1 unidad)
        // 2. Venta local POS (descuenta 1 unidad via StockService)
        var checkoutTask = client.PostAsJsonAsync("/api/v1/pedidos/checkout", new
        {
            items = new[] { new { productoId = product.Id, cantidad = 1m, precioUnitario = 100m } },
            referenciaPago = "payment-race-123"
        });

        var ventaLocalTask = stockService.AplicarAsync(
            sucursalId: 1,
            productoId: product.Id,
            varianteId: null,
            cantidad: -1m,
            tipo: TipoMovimientoStock.Venta,
            usuarioId: 1,
            motivo: null,
            referencia: "Venta:race-local",
            ct: default);

        // Ejecutar concurrentemente y capturar cuál falla
        var checkoutTask2 = checkoutTask;
        var ventaTask2 = ventaLocalTask;

        var checkoutCompleted = false;
        var ventaCompleted = false;
        Exception? checkoutEx = null;
        Exception? ventaEx = null;

        HttpResponseMessage? checkoutResp = null;

        var checkoutTaskWrapper = Task.Run(async () =>
        {
            try
            {
                // HttpClient NO lanza excepción en 409/500: hay que mirar el status code
                checkoutResp = await checkoutTask2;
                checkoutCompleted = checkoutResp.IsSuccessStatusCode;
            }
            catch (Exception ex) { checkoutEx = ex; }
        });

        var ventaTaskWrapper = Task.Run(async () =>
        {
            try { await ventaTask2; ventaCompleted = true; }
            catch (Exception ex) { ventaEx = ex; }
        });

        await Task.WhenAll(checkoutTaskWrapper, ventaTaskWrapper);

        bool checkoutOk = checkoutCompleted;
        bool ventaOk = ventaCompleted;

        Assert.True(checkoutOk ^ ventaOk, "Exactamente una debe ganar (XOR)");

        // El perdedor recibe un error claro: web → 409 Conflict con mensaje de stock;
        // local → InvalidOperationException de StockService.
        if (checkoutOk)
        {
            Assert.NotNull(ventaEx);
            Assert.IsType<InvalidOperationException>(ventaEx);
            Assert.Contains("Stock insuficiente", ventaEx!.Message);
        }
        else
        {
            Assert.NotNull(checkoutResp);
            Assert.Equal(HttpStatusCode.Conflict, checkoutResp!.StatusCode);
        }

        // Verificar stock final = 0
        await db.Entry(product).ReloadAsync();
        Assert.Equal(0m, product.StockActual);

        if (checkoutOk)
        {
            // Web ganó: hay reserva activa, no hay movimiento de venta local
            var reserva = await db.ReservasStock.FirstOrDefaultAsync(r => r.ProductoId == product.Id);
            Assert.NotNull(reserva);
            Assert.Equal(EstadoReservaStock.Activa, reserva!.Estado);
            
            var movimientosLocales = await db.MovimientosStock
                .Where(m => m.SucursalId == 1 && m.Referencia != null && m.Referencia.Contains("race-local") && m.Tipo == TipoMovimientoStock.Venta)
                .ToListAsync();
            Assert.Empty(movimientosLocales);
        }
        else
        {
            // Local ganó: hay movimiento de venta local, no hay reserva (o reserva falló)
            var movimientosLocales = await db.MovimientosStock
                .Where(m => m.SucursalId == 1 && m.Referencia != null && m.Referencia.Contains("race-local") && m.Tipo == TipoMovimientoStock.Venta)
                .ToListAsync();
            Assert.Single(movimientosLocales);
            
            var reservas = await db.ReservasStock.Where(r => r.ProductoId == product.Id).ToListAsync();
            Assert.Empty(reservas); // Checkout falló, no se creó reserva
        }
    }

    // ============================================================
    // TEST 7: Pago tardío sin stock → Alerta + Pedido ADevolver
    // ============================================================
    [Xunit.SkippableFact]
    public async Task PagoTardioSinStock_GeneraAlerta_Y_PedidoADevolver()
    {
        Skip.If(!DockerDisponible, "Docker no disponible");

        await using var factory = new TestFactory(_connectionString!);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<PasswordHasher>();
        var stockService = scope.ServiceProvider.GetRequiredService<StockService>();

        var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>() as TestTenantContext;
        tenant!.SucursalId = 1;

        var user = new Usuario { Id = 1, EmpresaId = 1, SucursalId = 1, Email = "late@test.invalid", NombreCompleto = "Late Test", Rol = RolTipo.Vendedor, Activo = true, PasswordHash = hasher.Hash("Password-123!") };
        db.Usuarios.Add(user);
        var uniqueCode = $"LATE-{Guid.NewGuid():N}"[..12];
        var product = new Producto { SucursalId = 1, Codigo = uniqueCode, Nombre = "Producto Late", PrecioLista = 100, PrecioCosto = 50, StockActual = 1, Unidad = UnidadMedida.Unidad, Activo = true, Atributos = new() };
        db.Productos.Add(product);
        await db.SaveChangesAsync();

        using var client = factory.CreateClient();
        var checkoutResp = await client.PostAsJsonAsync("/api/v1/pedidos/checkout", new
        {
            items = new[] { new { productoId = product.Id, cantidad = 1m, precioUnitario = 100m } },
            referenciaPago = "payment-late-123"
        });

        Assert.Equal(HttpStatusCode.OK, checkoutResp.StatusCode);
        var checkoutResult = await checkoutResp.Content.ReadFromJsonAsync<JsonElement>();
        var pedidoId = checkoutResult.GetProperty("pedidoId").GetInt32();

        await db.Entry(product).ReloadAsync();
        Assert.Equal(0m, product.StockActual); // 1 - 1 = 0

        // Vencer la reserva manualmente
        var reserva = await db.ReservasStock.FirstAsync(r => r.PedidoId == pedidoId);
        reserva.VenceUtc = DateTime.UtcNow.AddMinutes(-10);
        await db.SaveChangesAsync();

        // Liberar reserva (BackgroundService lo haría)
        await stockService.LiberarReservasVencidasAsync(0);

        await db.Entry(product).ReloadAsync();
        Assert.Equal(1m, product.StockActual); // Restaurado

        reserva = await db.ReservasStock.FindAsync(reserva.Id);
        Assert.Equal(EstadoReservaStock.Liberada, reserva!.Estado);

        // AHORA: Simular que llega webhook APROBADO para pago ya vencido
        // Stock actual = 1, pero la reserva ya se liberó
        var webhookPayload = $$"""
        {
            "action": "payment.updated",
            "data": { "id": 777777777 }
        }
        """;

        var secret = "TEST_WEBHOOK_SECRET";
        var ts = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var signedString = $"id:777777777;request-id:req-late;ts:{ts};";
        var keyBytes = Encoding.UTF8.GetBytes(secret);
        var messageBytes = Encoding.UTF8.GetBytes(signedString);
        using var hmac = new HMACSHA256(keyBytes);
        var hash = hmac.ComputeHash(messageBytes);
        var signature = $"ts={ts},v1={Convert.ToHexString(hash).ToLower()}";

        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/pagos/webhook")
        {
            Content = new StringContent(webhookPayload, Encoding.UTF8, "application/json")
        };
        request.Headers.Add("x-signature", signature);
        request.Headers.Add("x-request-id", "req-late");

        var webhookResp = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, webhookResp.StatusCode);

        // Verificar: NO se crea venta (no hay stock), pedido queda ADevolver, alerta generada
        // El webhook se ejecuta en otro scope → recargar la entidad para ver el estado actualizado
        var pedido = await db.Pedidos.FindAsync(pedidoId);
        await db.Entry(pedido).ReloadAsync();
        Assert.Equal(EstadoPedido.ADevolver, pedido!.Estado);

        var alertas = await db.Alertas.Where(a => a.Tipo == "PagoTardioSinStock" && a.SucursalId == 1).ToListAsync();
        Assert.Single(alertas);
        Assert.Contains("777777777", alertas[0].Mensaje);
        Assert.Contains("ADevolver", alertas[0].Mensaje);

        // Stock sigue siendo 1 (no se descontó porque no había reserva activa)
        await db.Entry(product).ReloadAsync();
        Assert.Equal(1m, product.StockActual);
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
        
        // Aplicar migraciones usando EF Core (igual que PostgresIntegrationTests)
        await using (var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(adminConnection).UseInternalServiceProvider(EfTestInternalProviders.Npgsql()).Options, new TestCurrentSucursal(1)))
        {
            await db.Database.MigrateAsync();
        }
        
        // Aplicar fix manual de FK en MovimientosStock (idempotente, siempre se ejecuta)
        await using (var cmd1 = new NpgsqlCommand(@"ALTER TABLE ""MovimientosStock"" ALTER COLUMN ""UsuarioId"" DROP NOT NULL;", admin))
        {
            try { await cmd1.ExecuteNonQueryAsync(); } catch { /* ignorar si ya es nullable */ }
        }
        await using (var cmd2 = new NpgsqlCommand(@"ALTER TABLE ""MovimientosStock"" DROP CONSTRAINT IF EXISTS ""FK_MovimientosStock_Usuarios_UsuarioId"";", admin))
        {
            try { await cmd2.ExecuteNonQueryAsync(); } catch { /* ignorar si no existe */ }
        }
        await using (var cmd3 = new NpgsqlCommand(@"ALTER TABLE ""MovimientosStock"" ADD CONSTRAINT ""FK_MovimientosStock_Usuarios_UsuarioId"" FOREIGN KEY (""UsuarioId"") REFERENCES ""Usuarios"" (""Id"") ON DELETE SET NULL;", admin))
        {
            try { await cmd3.ExecuteNonQueryAsync(); } catch { /* ignorar si ya existe */ }
        }
        
        await using var app = new NpgsqlConnection(csb.ConnectionString); await app.OpenAsync();
        await using (var grants = new NpgsqlCommand("GRANT USAGE ON SCHEMA public TO ecommerce_app; GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA public TO ecommerce_app; GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA public TO ecommerce_app; ALTER ROLE ecommerce_app SET row_security = on;", admin)) await grants.ExecuteNonQueryAsync();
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
                
                // NO cachear options: el interceptor debe usar el tenant del scope actual (request-scoped).
                // UseInternalServiceProvider con un provider interno POR FACTORY (mismo NpgsqlDataSource):
                // las options por scope no crean providers internos nuevos en el ServiceProviderCache
                // global del proceso (así no se dispara ManyServiceProvidersCreatedWarning).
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
        public Task<ComprobanteAutorizacion> SolicitarCaeAsync(ArcaTenantConfig config, ComprobanteSolicitud comprobante, CancellationToken cancellationToken) => Task.FromResult(new ComprobanteAutorizacion(true, 12345678, DateTime.UtcNow.AddYears(1), "fake", "fake"));
        public Task<ArcaComprobanteEstado> ConsultarComprobanteAsync(ArcaTenantConfig config, int tipo, int numero, CancellationToken cancellationToken) => Task.FromResult(new ArcaComprobanteEstado(true, 12345678, 12345678, DateTime.UtcNow.AddYears(1), null));
        public Task<IReadOnlyList<(int Codigo, string Descripcion)>> ObtenerAlicuotasAsync(ArcaTenantConfig config, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<(int, string)>>(Array.Empty<(int, string)>());
    }

    /// <summary>
    /// Fake MP Client que SIEMPRE devuelve Aprobado para cualquier payment_id.
    /// Para testear Rechazado, se usa StockService directo.
    /// </summary>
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
