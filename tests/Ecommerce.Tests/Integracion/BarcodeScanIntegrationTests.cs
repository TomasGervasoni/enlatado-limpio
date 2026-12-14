using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Ecommerce.Api.Common;
using Ecommerce.Api.Services.Barcodes;
using Ecommerce.Data;
using Ecommerce.Domain.Entities;
using Ecommerce.Domain.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Testcontainers.PostgreSql;
using Xunit;

namespace Ecommerce.Tests.Integracion;

/// <summary>
/// Tests de integración p7b (códigos de barras y balanza) contra PostgreSQL real (Testcontainers).
/// Cada test levanta su propio contenedor, igual que PostgresIntegrationTests.
/// Reutiliza TestFactory/TestTenantContext/PrepareDatabaseAsync de PostgresIntegrationTests (internal).
/// </summary>
public sealed class BarcodeScanIntegrationTests : IAsyncLifetime
{
    private PostgreSqlContainer? _postgres;
    private string? _connectionString;
    private bool _dockerDisponible;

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
            await PostgresIntegrationTests.PrepareDatabaseAsync(_connectionString);
            _dockerDisponible = true;
        }
        catch (Exception ex) when (ex.GetType().Name.Contains("Docker") || ex is InvalidOperationException or NpgsqlException or TimeoutException)
        {
            _connectionString = null;
            _dockerDisponible = false;
        }
    }

    public async Task DisposeAsync() { if (_postgres is not null) await _postgres.DisposeAsync(); }

    private static (Producto producto, Variante variante) CrearProductoConVariante(AppDbContext db, int sucursalId, string codigoBarras)
    {
        var producto = new Producto
        {
            SucursalId = sucursalId,
            Codigo = $"P7B-{Guid.NewGuid():N}"[..12],
            Nombre = "Remera p7b",
            PrecioLista = 1000m,
            PrecioCosto = 500m,
            StockActual = 0,
            Unidad = UnidadMedida.Unidad,
            TieneVariantes = true,
            Activo = true,
            Atributos = new Dictionary<string, string>()
        };
        db.Productos.Add(producto);
        db.SaveChanges();
        var variante = new Variante
        {
            ProductoId = producto.Id,
            Sku = $"SKU-{Guid.NewGuid():N}"[..12],
            Nombre = "Talle M / Rojo",
            Talle = "M",
            Color = "Rojo",
            Atributos = new Dictionary<string, string> { ["talle"] = "M" },
            PrecioExtra = 50m,
            StockActual = 7m,
            StockMinimo = 1m,
            Activa = true,
            CodigoBarras = codigoBarras
        };
        db.Variantes.Add(variante);
        db.SaveChanges();
        return (producto, variante);
    }

    /// <summary>Lee la propiedad "tipo" del ScanResult tanto si serializa como número (0=Variante,2=Balanza) como string.</summary>

    private static async Task AssertNo500(HttpResponseMessage resp, int line)
    {
        if (resp.StatusCode == HttpStatusCode.InternalServerError)
            throw new Xunit.Sdk.XunitException($"500 en {resp.RequestMessage?.RequestUri}: {await resp.Content.ReadAsStringAsync()}");
    }

    private static string TipoComoString(JsonElement scan)
    {
        var tipo = scan.GetProperty("tipo");
        return tipo.ValueKind == JsonValueKind.Number ? ((ScanType)tipo.GetInt32()).ToString() : tipo.GetString()!;
    }

    [Xunit.SkippableFact]
    public async Task Scan_VarianteConCodigoAsignado_DevuelveVarianteConTalleColorPrecioStock()
    {
        Xunit.Skip.If(!_dockerDisponible, "Docker no disponible");
        await using var factory = new PostgresIntegrationTests.TestFactory(_connectionString!);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>() as PostgresIntegrationTests.TestTenantContext;
        tenant!.SucursalId = 1;
        var (_, variante) = CrearProductoConVariante(db, 1, "9780201310054");

        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", factory.IssueTestToken(1, "Productos_Leer"));
        var resp = await client.GetAsync($"/api/v1/scan/{variante.CodigoBarras}");
        await AssertNo500(resp, 0);
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        var scan = (await resp.Content.ReadFromJsonAsync<JsonElement>())!;
        Assert.Equal("Variante", TipoComoString(scan));
        Assert.Equal(variante.Id, scan.GetProperty("varianteId").GetInt32());
        Assert.Equal("M", scan.GetProperty("talle").GetString());
        Assert.Equal("Rojo", scan.GetProperty("color").GetString());
        Assert.Equal(1050m, scan.GetProperty("precioFinal").GetDecimal()); // 1000 + 50 extra
        Assert.Equal(7m, scan.GetProperty("stockActual").GetDecimal());
    }

    [Xunit.SkippableFact]
    public async Task Scan_ProductoBalanzaModoPeso_DevuelveProductoConCantidadKg()
    {
        Xunit.Skip.If(!_dockerDisponible, "Docker no disponible");
        await using var factory = new PostgresIntegrationTests.TestFactory(_connectionString!);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>() as PostgresIntegrationTests.TestTenantContext;
        tenant!.SucursalId = 1;
        // Producto vendido por peso: Unidad=Kg y PLU de balanza en atributos.
        // Código de balanza armado a mano: "20" + PLU "12345" + peso "01250" (1250 g) + DV 9 = "2012345012509"
        var producto = new Producto
        {
            SucursalId = 1,
            Codigo = $"BAL-{Guid.NewGuid():N}"[..12],
            Nombre = "Carne picada",
            PrecioLista = 5000m, // precio por kg
            PrecioCosto = 3000m,
            StockActual = 100m,
            Unidad = UnidadMedida.Kilogramo,
            Activo = true,
            Atributos = new Dictionary<string, string> { ["pluBalanza"] = "12345" }
        };
        db.Productos.Add(producto);
        await db.SaveChangesAsync();

        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", factory.IssueTestToken(1, "Productos_Leer"));
        var resp = await client.GetAsync("/api/v1/scan/2012345012509");
        await AssertNo500(resp, 0);
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        var scan = (await resp.Content.ReadFromJsonAsync<JsonElement>())!;
        Assert.Equal("Balanza", TipoComoString(scan));
        Assert.Equal(producto.Id, scan.GetProperty("productoId").GetInt32());
        Assert.Equal(1.250m, scan.GetProperty("cantidadKg").GetDecimal()); // 1250 g = 1.250 kg
    }

    [Xunit.SkippableFact]
    public async Task Scan_CodigoValidoPeroDesconocido_Devuelve404ConMensaje()
    {
        Xunit.Skip.If(!_dockerDisponible, "Docker no disponible");
        await using var factory = new PostgresIntegrationTests.TestFactory(_connectionString!);
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", factory.IssueTestToken(1, "Productos_Leer"));
        // EAN-13 válido (DV correcto) pero no existe en la sucursal
        var resp = await client.GetAsync("/api/v1/scan/9780201310054");
        await AssertNo500(resp, 0);
        Assert.Equal(HttpStatusCode.NotFound, resp.StatusCode);
        var body = await resp.Content.ReadAsStringAsync();
        Assert.Contains("no encontr", body, StringComparison.OrdinalIgnoreCase);
    }

    [Xunit.SkippableFact]
    public async Task Scan_CodigoDeOtraSucursal_NoSeEncuentra()
    {
        Xunit.Skip.If(!_dockerDisponible, "Docker no disponible");
        await using var factory = new PostgresIntegrationTests.TestFactory(_connectionString!);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>() as PostgresIntegrationTests.TestTenantContext;
            tenant!.SucursalId = 1;
            CrearProductoConVariante(db, 1, "9780201310054"); // código existe SOLO en sucursal 1
        }

        using var client = factory.CreateClient();
        // Token de sucursal 2: RLS + filtro tenant hacen que el código no se encuentre
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", factory.IssueTestToken(2, "Productos_Leer"));
        var resp = await client.GetAsync("/api/v1/scan/9780201310054");
        await AssertNo500(resp, 0);
        Assert.Equal(HttpStatusCode.NotFound, resp.StatusCode);
    }

    [Xunit.SkippableFact]
    public async Task AsignarCodigo_GeneraInterno29Valido_RechazaBalanzaDuplicadoEInvalido()
    {
        Xunit.Skip.If(!_dockerDisponible, "Docker no disponible");
        await using var factory = new PostgresIntegrationTests.TestFactory(_connectionString!);
        int productoId, varianteId, variante2Id;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>() as PostgresIntegrationTests.TestTenantContext;
            tenant!.SucursalId = 1;
            var (p, v) = CrearProductoConVariante(db, 1, null!);
            p.TieneVariantes = true;
            var v2 = new Variante
            {
                ProductoId = p.Id, Sku = $"SKU2-{Guid.NewGuid():N}"[..12], Nombre = "Talle L",
                Talle = "L", Color = "Negro", Atributos = new Dictionary<string, string> { ["talle"] = "L" },
                Activa = true
            };
            db.Variantes.Add(v2);
            db.SaveChanges();
            productoId = p.Id; varianteId = v.Id; variante2Id = v2.Id;
        }

        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", factory.IssueTestToken(1, "Productos_Actualizar"));

        // 1) Sin código propuesto -> genera interno con prefijo 29, EAN-13 válido
        var resp = await client.PostAsJsonAsync($"/api/v1/productos/{productoId}/variantes/{varianteId}/asignar-codigo", new { });
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        var codigo = (await resp.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("codigo").GetString()!;
        Assert.Equal(13, codigo.Length);
        Assert.StartsWith("29", codigo); // prefijo interno, no choca con balanza (20-24)
        Assert.True(BarcodeValidator.ValidarEan13(codigo), $"código generado inválido: {codigo}");

        // 2) Ya tiene código -> 409
        var resp2 = await client.PostAsJsonAsync($"/api/v1/productos/{productoId}/variantes/{varianteId}/asignar-codigo", new { });
        Assert.Equal(HttpStatusCode.Conflict, resp2.StatusCode);

        // 3) Código propuesto con prefijo de balanza -> 409 (colisión)
        var resp3 = await client.PostAsJsonAsync($"/api/v1/productos/{productoId}/variantes/{variante2Id}/asignar-codigo", new { codigoBarras = "2012345012509" });
        Assert.Equal(HttpStatusCode.Conflict, resp3.StatusCode);

        // 4) Código propuesto inválido (DV mal) -> 409
        var resp4 = await client.PostAsJsonAsync($"/api/v1/productos/{productoId}/variantes/{variante2Id}/asignar-codigo", new { codigoBarras = "9780201310055" });
        Assert.Equal(HttpStatusCode.Conflict, resp4.StatusCode);

        // 5) Código propuesto válido y libre -> 200
        var resp5 = await client.PostAsJsonAsync($"/api/v1/productos/{productoId}/variantes/{variante2Id}/asignar-codigo", new { codigoBarras = "9780201310054" });
        Assert.Equal(HttpStatusCode.OK, resp5.StatusCode);
    }

    [Xunit.SkippableFact]
    public async Task GenerarCodigoInterno_Concurrencia20_SinDuplicadosNiColisionBalanza()
    {
        Xunit.Skip.If(!_dockerDisponible, "Docker no disponible");
        await using var factory = new PostgresIntegrationTests.TestFactory(_connectionString!);

        // 20 llamadas concurrentes (Task.WhenAll) sobre scopes/DbContext distintos contra el mismo Postgres
        const int n = 20;
        var tasks = Enumerable.Range(0, n).Select(async _ =>
        {
            using var scope = factory.Services.CreateScope();
            var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>() as PostgresIntegrationTests.TestTenantContext;
            tenant!.SucursalId = 1;
            var svc = scope.ServiceProvider.GetRequiredService<BarcodeService>();
            return await svc.GenerarCodigoInternoAsync(1);
        });
        var codigos = await Task.WhenAll(tasks);

        // Todos distintos (la secuencia atómica no repite)
        Assert.Equal(n, codigos.Distinct().Count());
        // Todos EAN-13 válidos con prefijo interno 29 (no chocan con balanza 20-24)
        Assert.All(codigos, c =>
        {
            Assert.Equal(13, c.Length);
            Assert.StartsWith("29", c);
            Assert.True(BarcodeValidator.ValidarEan13(c), $"código generado inválido: {c}");
        });

        // La secuencia quedó en 20 en la base
        using var scopeCheck = factory.Services.CreateScope();
        var db = scopeCheck.ServiceProvider.GetRequiredService<AppDbContext>();
        var tenant = scopeCheck.ServiceProvider.GetRequiredService<ITenantContext>() as PostgresIntegrationTests.TestTenantContext;
        tenant!.SucursalId = 1;
        var seq = await db.BarcodeSequences.SingleAsync(s => s.Prefijo == "29");
        Assert.Equal(n, seq.UltimoNumero);
    }

    [Xunit.SkippableFact]
    public async Task Etiquetas_DevuelveDatosConCopiasParaImprimir()
    {
        Xunit.Skip.If(!_dockerDisponible, "Docker no disponible");
        await using var factory = new PostgresIntegrationTests.TestFactory(_connectionString!);
        int varianteId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>() as PostgresIntegrationTests.TestTenantContext;
            tenant!.SucursalId = 1;
            var (_, v) = CrearProductoConVariante(db, 1, "9780201310054");
            varianteId = v.Id;
        }

        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", factory.IssueTestToken(1, "Productos_Leer"));
        var resp = await client.GetAsync($"/api/v1/etiquetas?varianteIds={varianteId}&copias=2");
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        var items = (await resp.Content.ReadFromJsonAsync<JsonElement>())!.EnumerateArray().ToList();
        Assert.Equal(2, items.Count); // copias=2
        Assert.All(items, item =>
        {
            Assert.Equal("Remera p7b", item.GetProperty("nombre").GetString());
            Assert.Equal("M", item.GetProperty("talle").GetString());
            Assert.Equal("Rojo", item.GetProperty("color").GetString());
            Assert.Equal(1050m, item.GetProperty("precioFinal").GetDecimal());
            Assert.Equal("9780201310054", item.GetProperty("codigoBarras").GetString());
        });
    }
}
