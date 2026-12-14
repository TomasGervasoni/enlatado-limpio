using System.Security.Cryptography.X509Certificates;
using Microsoft.EntityFrameworkCore;

namespace Ecommerce.Api.Services.Arca;

public sealed record ArcaTenantConfig(string Cuit, int PuntoVenta, ArcaAmbiente Ambiente, string CertificadoPath, string ClavePrivadaPath, string? ClavePrivadaPassword = null);
public enum ArcaAmbiente { Homologacion, Produccion }
public enum CondicionIva { ResponsableInscripto, Monotributista, Exento, ConsumidorFinal, NoResponsable }
public sealed record AlicuotaIva(decimal Porcentaje, decimal Neto, decimal Importe);
/// <summary>
/// Request para WSFEv1 FECAESolicitar.
/// Campos alineados con especificación ARCA: CondicionIVAReceptorId (1-6), ImpTrib, ImpOpEx, ImpTotConc.
/// </summary>
public sealed record ComprobanteSolicitud(
    long CuitEmisor,
    int PuntoVenta,
    int Tipo,
    int Numero,
    long CuitReceptor,
    int DocumentoTipo,
    int Concepto,                 // 1=Productos, 2=Servicios, 3=Productos y Servicios
    int CondicionIvaReceptor,     // 1=RI, 2=Monotributo, 3=Exento, 4=CF, 5=No Categorizado, 6=Prov. Exterior
    decimal Neto,
    decimal OpEx,                 // ImpOpEx: operaciones exentas
    decimal TotConc,              // ImpTotConc: conceptos no gravados
    decimal Iva,
    decimal Trib,                 // ImpTrib: tributos (municipales, etc.)
    decimal Total,
    IReadOnlyList<AlicuotaIva> Alicuotas,
    DateTime Fecha
);
public sealed record ComprobanteAutorizacion(bool Autorizado, long Cae, DateTime Vencimiento, string? Observaciones, string? RawResponse);
public sealed record ArcaComprobanteEstado(bool Existe, int UltimoNumero, long? Cae, DateTime? Vencimiento, string? RawResponse);

public interface IArcaClient
{
    Task<int> ObtenerUltimoAutorizadoAsync(ArcaTenantConfig config, int tipo, CancellationToken cancellationToken);
    Task<ComprobanteAutorizacion> SolicitarCaeAsync(ArcaTenantConfig config, ComprobanteSolicitud comprobante, CancellationToken cancellationToken);
    Task<ArcaComprobanteEstado> ConsultarComprobanteAsync(ArcaTenantConfig config, int tipo, int numero, CancellationToken cancellationToken);
    Task<IReadOnlyList<(int Codigo, string Descripcion)>> ObtenerAlicuotasAsync(ArcaTenantConfig config, CancellationToken cancellationToken);
}

public interface IArcaTenantConfigProvider { Task<ArcaTenantConfig> ObtenerAsync(int sucursalId, CancellationToken cancellationToken); }

/// <summary>Configuración centralizada. ARCA__CERTIFICADOPATH y ARCA__CLAVEPRIVADAPATH apuntan a archivos montados fuera del repo.</summary>
public sealed class EnvironmentArcaTenantConfigProvider(IConfiguration configuration, Ecommerce.Data.AppDbContext db) : IArcaTenantConfigProvider
{
    public async Task<ArcaTenantConfig> ObtenerAsync(int sucursalId, CancellationToken cancellationToken)
    {
        if (sucursalId < 1) throw new InvalidOperationException("Sucursal ARCA inválida.");
        var sucursal = await db.Sucursales.AsNoTracking().FirstOrDefaultAsync(x => x.Id == sucursalId, cancellationToken);
        var cuit = sucursal?.CuitArca ?? configuration["ARCA:Cuit"];
        // Las columnas guardan rutas a secretos montados por infraestructura, nunca el material privado.
        var cert = sucursal?.CertificadoArcaSecretRef ?? configuration["ARCA:CertificadoPath"];
        var key = sucursal?.ClavePrivadaArcaSecretRef ?? configuration["ARCA:ClavePrivadaPath"];
        var pv = sucursal?.PuntoVentaArca ?? (int.TryParse(configuration["ARCA:PuntoVenta"], out var parsed) ? parsed : 0);
        var ambiente = Enum.TryParse<ArcaAmbiente>(sucursal?.AmbienteArca ?? configuration["ARCA:Ambiente"], true, out var env) ? env : ArcaAmbiente.Homologacion;
        if (!CuitValido(cuit) || pv is < 1 or > 99999 || string.IsNullOrWhiteSpace(cert) || string.IsNullOrWhiteSpace(key))
            throw new InvalidOperationException("Configuración ARCA incompleta o inválida (CUIT, punto de venta y rutas de certificado/clave requeridos).");
        if (!File.Exists(cert) || !File.Exists(key)) throw new InvalidOperationException("No se encuentran los archivos ARCA configurados.");
        return new ArcaTenantConfig(cuit!, pv, ambiente, cert!, key!, configuration["ARCA:ClavePrivadaPassword"]);
    }

    private static bool CuitValido(string? value)
    {
        var digits = new string((value ?? "").Where(char.IsDigit).ToArray());
        if (digits.Length != 11) return false;
        int[] weights = [5, 4, 3, 2, 7, 6, 5, 4, 3, 2];
        var sum = weights.Select((w, i) => (digits[i] - '0') * w).Sum();
        var check = 11 - sum % 11; if (check == 11) check = 0; if (check == 10) check = 9;
        return digits[10] - '0' == check;
    }
}

public sealed record WsaaTicket(string Token, string Sign, DateTime ExpiresAt);

public interface IWsaaTicketProvider { Task<WsaaTicket> ObtenerAsync(ArcaTenantConfig config, CancellationToken cancellationToken); }

/// <summary>WSAA SOAP LoginCms con cache de TA por CUIT/ambiente hasta vencimiento menos un minuto.
/// ARCA (ex AFIP): el dominio del web service sigue siendo afip.gov.ar</summary>
public sealed class WsaaTicketProvider(IHttpClientFactory clients, TimeProvider timeProvider) : IWsaaTicketProvider
{
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, WsaaTicket> _cache = new();
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, SemaphoreSlim> _locks = new();
    public async Task<WsaaTicket> ObtenerAsync(ArcaTenantConfig config, CancellationToken cancellationToken)
    {
        var cacheKey = $"{config.Ambiente}:{config.Cuit}";
        if (_cache.TryGetValue(cacheKey, out var cached) && cached.ExpiresAt > timeProvider.GetUtcNow().UtcDateTime.AddMinutes(1)) return cached;
        var gate = _locks.GetOrAdd(cacheKey, _ => new SemaphoreSlim(1, 1)); await gate.WaitAsync(cancellationToken);
        try
        {
            if (_cache.TryGetValue(cacheKey, out cached) && cached.ExpiresAt > timeProvider.GetUtcNow().UtcDateTime.AddMinutes(1)) return cached;
            var now = timeProvider.GetUtcNow().UtcDateTime;
            var tra = $"<?xml version=\"1.0\" encoding=\"UTF-8\"?><loginTicketRequest version=\"1.0\"><header><uniqueId>{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}</uniqueId><generationTime>{now.AddMinutes(-5):yyyy-MM-ddTHH:mm:ssZ}</generationTime><expirationTime>{now.AddHours(12):yyyy-MM-ddTHH:mm:ssZ}</expirationTime></header><service>wsfe</service></loginTicketRequest>";
            var cms = FirmarCms(tra, config);
            // ARCA (ex AFIP): el dominio del web service sigue siendo afip.gov.ar
            var endpoint = config.Ambiente == ArcaAmbiente.Produccion ? "https://wsaa.afip.gov.ar/ws/services/LoginCms" : "https://wsaahomo.afip.gov.ar/ws/services/LoginCms";
            var soap = $"<?xml version=\"1.0\" encoding=\"UTF-8\"?><soap:Envelope xmlns:soap=\"http://schemas.xmlsoap.org/soap/envelope/\" xmlns:wsaa=\"http://wsaa.view.sua.dvadac.desein.afip.gov\"><soap:Body><wsaa:loginCms><wsaa:in0>{System.Security.SecurityElement.Escape(cms)}</wsaa:in0></wsaa:loginCms></soap:Body></soap:Envelope>";
            using var response = await clients.CreateClient("arca-wsaa").PostAsync(endpoint, new StringContent(soap, System.Text.Encoding.UTF8, "text/xml"), cancellationToken);
            response.EnsureSuccessStatusCode(); var body = await response.Content.ReadAsStringAsync(cancellationToken);
            var xml = System.Xml.Linq.XDocument.Parse(body);
            var ticketNode = xml.Descendants().FirstOrDefault(x => x.Name.LocalName == "loginTicketResponse") ?? throw new InvalidOperationException("WSAA no devolvió un ticket válido.");
            var token = ticketNode.Descendants().First(x => x.Name.LocalName == "token").Value;
            var sign = ticketNode.Descendants().First(x => x.Name.LocalName == "sign").Value;
            var expires = DateTime.Parse(ticketNode.Descendants().First(x => x.Name.LocalName == "expirationTime").Value, null, System.Globalization.DateTimeStyles.AdjustToUniversal);
            var ticket = new WsaaTicket(token, sign, DateTime.SpecifyKind(expires, DateTimeKind.Utc)); _cache[cacheKey] = ticket; return ticket;
        }
        finally { gate.Release(); }
    }

    private static string FirmarCms(string tra, ArcaTenantConfig config)
    {
        using var cert = X509Certificate2.CreateFromPemFile(config.CertificadoPath);
        using var key = System.Security.Cryptography.RSA.Create();
        var pem = File.ReadAllText(config.ClavePrivadaPath);
        if (string.IsNullOrEmpty(config.ClavePrivadaPassword)) key.ImportFromPem(pem);
        else key.ImportFromEncryptedPem(pem, config.ClavePrivadaPassword);
        using var withKey = cert.CopyWithPrivateKey(key);
        var content = new System.Security.Cryptography.Pkcs.ContentInfo(System.Text.Encoding.UTF8.GetBytes(tra));
        var signed = new System.Security.Cryptography.Pkcs.SignedCms(content, detached: false);
        signed.ComputeSignature(new System.Security.Cryptography.Pkcs.CmsSigner(withKey) { IncludeOption = System.Security.Cryptography.X509Certificates.X509IncludeOption.EndCertOnly });
        return Convert.ToBase64String(signed.Encode());
    }
}

public static class ArcaRegistration
{
    public static IServiceCollection AddArca(this IServiceCollection services)
    {
        services.AddHttpClient("arca-wsaa", c => c.Timeout = TimeSpan.FromSeconds(20));
        services.AddHttpClient("arca-wsfe", c => c.Timeout = TimeSpan.FromSeconds(30));
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IWsaaTicketProvider, WsaaTicketProvider>();
        services.AddSingleton<IArcaClient, WsfeV1Client>();
        services.AddScoped<IArcaTenantConfigProvider, EnvironmentArcaTenantConfigProvider>();
        return services;
    }
}
