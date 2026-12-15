using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Authorization.Infrastructure;
using Microsoft.Extensions.Configuration;
using System.Security.Cryptography;
using Ecommerce.Api.Services.Arca;
using Xunit;

namespace Ecommerce.Tests.Integracion;

public sealed class EndpointAuthorizationTests
{
    [Fact]
    public async Task TodosLosEndpointsPrivadosTienenPolicyDeAutorizacion()
    {
        await using var factory = new TestWebAppFactory();
        using var client = factory.CreateClient();
        var source = factory.Services.GetRequiredService<EndpointDataSource>();
        var sinPolicy = new List<string>();

        foreach (var endpoint in source.Endpoints.OfType<RouteEndpoint>())
        {
            var pattern = endpoint.RoutePattern.RawText ?? "";
            var publico = pattern.Equals("/health", StringComparison.OrdinalIgnoreCase)
                // SEO y módulos apagados: públicos a propósito (no exponen datos privados)
                || pattern.Equals("/robots.txt", StringComparison.OrdinalIgnoreCase)
                || pattern.Equals("/sitemap.xml", StringComparison.OrdinalIgnoreCase)
                || pattern.Equals("/api/v1/modulos", StringComparison.OrdinalIgnoreCase)
                || pattern.StartsWith("/compartir/producto/", StringComparison.OrdinalIgnoreCase)
                || pattern.EndsWith("/login", StringComparison.OrdinalIgnoreCase)
                || pattern.EndsWith("/2fa/verify", StringComparison.OrdinalIgnoreCase) // alta inicial: valida email + contraseña + código
                || pattern.Contains("/webhook", StringComparison.OrdinalIgnoreCase)
                || pattern.EndsWith("/refresh", StringComparison.OrdinalIgnoreCase)
                || pattern.EndsWith("/logout", StringComparison.OrdinalIgnoreCase)
                // Pedidos públicos (e-commerce checkout)
                || pattern.StartsWith("/api/v1/pedidos/", StringComparison.OrdinalIgnoreCase)
                // VAPID public key (necesario antes de suscribirse a push)
                || pattern.EndsWith("/vapid-public-key", StringComparison.OrdinalIgnoreCase)
                // SPA fallback routes (sirven frontend estático, son públicos)
                || pattern.StartsWith("/caja/", StringComparison.OrdinalIgnoreCase)
                || pattern.StartsWith("/dueno/", StringComparison.OrdinalIgnoreCase)
                || pattern.StartsWith("/tienda/", StringComparison.OrdinalIgnoreCase);
            if (publico) continue;

            // Verificar que tiene ALGUNA autorización (policy, roles, schemes, o solo RequireAuthorization())
            var authorize = endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>();
            var hasAuth = authorize.Any() // Cualquier IAuthorizeData (incluye RequireAuthorization() sin policy)
                || endpoint.Metadata.GetOrderedMetadata<IAuthorizationRequirementData>().Count > 0;
            if (!hasAuth)
                sinPolicy.Add($"{string.Join(',', endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? [])} {pattern}");
        }

        Assert.Empty(sinPolicy);
    }

    private sealed class TestWebAppFactory : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, config) =>
            {
                var rsa = RSA.Create(3072);
                var pem = rsa.ExportPkcs8PrivateKeyPem();
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Jwt:PrivateKeyPem"] = pem,
                    ["MercadoPago:AccessToken"] = "TEST_TOKEN",
                    ["MercadoPago:WebhookSecret"] = "TEST_SECRET",
                    ["MercadoPago:BaseUrl"] = "https://api.mercadopago.com",
                    ["MercadoPago:WebhookBaseUrl"] = "https://localhost/api/v1/pagos/webhook",
                    ["Stock:MinutosReserva"] = "15",
                    ["AFIP:Cuit"] = "20123456789",
                    ["AFIP:PuntoVenta"] = "1",
                    ["AFIP:Ambiente"] = "homologacion",
                    ["AFIP:CertificadoPath"] = "",
                    ["AFIP:ClavePrivadaPath"] = "",
                });
            });
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<IArcaClient, FakeArcaClient>();
            });
        }

        private sealed class FakeArcaClient : IArcaClient
        {
            public Task<int> ObtenerUltimoAutorizadoAsync(ArcaTenantConfig config, int tipo, CancellationToken cancellationToken) => Task.FromResult(0);
            public Task<ComprobanteAutorizacion> SolicitarCaeAsync(ArcaTenantConfig config, ComprobanteSolicitud comprobante, CancellationToken cancellationToken) => Task.FromResult(new ComprobanteAutorizacion(false, 0, DateTime.UtcNow, "fake", "fake"));
            public Task<ArcaComprobanteEstado> ConsultarComprobanteAsync(ArcaTenantConfig config, int tipo, int numero, CancellationToken cancellationToken) => Task.FromResult(new ArcaComprobanteEstado(false, 0, null, null, null));
            public Task<IReadOnlyList<(int Codigo, string Descripcion)>> ObtenerAlicuotasAsync(ArcaTenantConfig config, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<(int, string)>>(Array.Empty<(int, string)>());
        }
    }
}
