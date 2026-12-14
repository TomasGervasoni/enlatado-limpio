using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Xml.Linq;

namespace Ecommerce.Api.Services.Arca;

/// <summary>Cliente SOAP WSFEv1. No incorpora claves ni certificados al código ni al log.
/// ARCA (ex AFIP): el dominio del web service sigue siendo afip.gov.ar</summary>
public sealed class WsfeV1Client(IHttpClientFactory clients, IWsaaTicketProvider tickets) : IArcaClient
{
    private static readonly XNamespace Soap = "http://schemas.xmlsoap.org/soap/envelope/";
    private static readonly XNamespace Ws = "http://ar.gov.afip.dif.FEV1/"; // ARCA (ex AFIP): namespace SOAP oficial
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    public async Task<int> ObtenerUltimoAutorizadoAsync(ArcaTenantConfig config, int tipo, CancellationToken ct)
    {
        ValidarTipo(tipo); var response = await Call(config, "FECompUltimoAutorizado", new XElement(Ws + "FECompUltimoAutorizado",
            Auth(await tickets.ObtenerAsync(config, ct), config), new XElement("PtoVta", config.PuntoVenta), new XElement("CbteTipo", tipo)), ct);
        return Int(response, "CbteNro");
    }

    public async Task<ComprobanteAutorizacion> SolicitarCaeAsync(ArcaTenantConfig config, ComprobanteSolicitud c, CancellationToken ct)
    {
        // Validación según fórmula oficial ARCA: ImpTotal = ImpNeto + ImpIVA + ImpTrib + ImpOpEx + ImpTotConc
        var calculatedTotal = c.Neto + c.Iva + c.Trib + c.OpEx + c.TotConc;
        // El punto de venta viene de la sucursal (Sucursal.PuntoVentaArca), no necesariamente del config del proceso.
        // Validamos que sea un valor válido (1..99999) pero no que coincida con config.PuntoVenta.
        if (c.PuntoVenta is < 1 or > 99999 || c.Numero < 1 || c.CuitEmisor.ToString().Length != 11 || c.Total <= 0 || c.Neto < 0 || c.Iva < 0 || c.OpEx < 0 || c.TotConc < 0 || c.Trib < 0 || Math.Abs(c.Total - calculatedTotal) > .02m)
            throw new ArgumentException($"Comprobante inválido: Total ({c.Total:0.00}) ≠ Neto+IVA+Trib+OpEx+TotConc ({calculatedTotal:0.00}) o punto de venta inválido.");
        var detalle = new XElement("FECAEDetRequest",
            new XElement("Concepto", c.Concepto),
            new XElement("DocTipo", c.DocumentoTipo),
            new XElement("DocNro", c.CuitReceptor),
            new XElement("CondicionIVAReceptorId", c.CondicionIvaReceptor), // Obligatorio en versiones recientes
            new XElement("CbteDesde", c.Numero),
            new XElement("CbteHasta", c.Numero),
            new XElement("CbteFch", c.Fecha.ToString("yyyyMMdd", Invariant)),
            new XElement("ImpTotal", Money(c.Total)),
            new XElement("ImpTotConc", Money(c.TotConc)),
            new XElement("ImpNeto", Money(c.Neto)),
            new XElement("ImpOpEx", Money(c.OpEx)),
            new XElement("ImpIVA", Money(c.Iva)),
            new XElement("ImpTrib", Money(c.Trib)),
            new XElement("MonId", "PES"),
            new XElement("MonCotiz", "1.000000"));
        if (c.Alicuotas.Count > 0) detalle.Add(new XElement("Iva", new XElement("AlicIva", c.Alicuotas.Select(a => new XElement("AlicIva", new XElement("Id", ArcaIva.Codigo(a.Porcentaje)), new XElement("BaseImp", Money(a.Neto)), new XElement("Importe", Money(a.Importe)))))));
        var body = new XElement(Ws + "FECAESolicitar", Auth(await tickets.ObtenerAsync(config, ct), config), new XElement("FeCAEReq", new XElement("FeCabReq", new XElement("CantReg", "1"), new XElement("PtoVta", config.PuntoVenta), new XElement("CbteTipo", c.Tipo)), new XElement("FeDetReq", detalle)));
        var response = await Call(config, "FECAESolicitar", body, ct);
        var result = response.Descendants().FirstOrDefault(x => x.Name.LocalName == "Resultado")?.Value;
        var caeText = response.Descendants().FirstOrDefault(x => x.Name.LocalName == "CAE")?.Value;
        var dueText = response.Descendants().FirstOrDefault(x => x.Name.LocalName == "CAEFchVto")?.Value;
        var observations = string.Join("; ", response.Descendants().Where(x => x.Name.LocalName is "Msg" or "Obs").Select(x => x.Value).Where(x => !string.IsNullOrWhiteSpace(x)));
        return new ComprobanteAutorizacion(result == "A" && long.TryParse(caeText, out _), long.TryParse(caeText, out var cae) ? cae : 0,
            DateTime.TryParseExact(dueText, "yyyyMMdd", Invariant, DateTimeStyles.None, out var due) ? due : DateTime.MinValue, observations, response.ToString(SaveOptions.DisableFormatting));
    }

    public async Task<ArcaComprobanteEstado> ConsultarComprobanteAsync(ArcaTenantConfig config, int tipo, int numero, CancellationToken ct)
    {
        ValidarTipo(tipo); if (numero < 1) throw new ArgumentOutOfRangeException(nameof(numero));
        var response = await Call(config, "FECompConsultar", new XElement(Ws + "FECompConsultar", Auth(await tickets.ObtenerAsync(config, ct), config), new XElement("FeCompConsReq", new XElement("CbteTipo", tipo), new XElement("CbteNro", numero), new XElement("PtoVta", config.PuntoVenta))), ct);
        var caeText = response.Descendants().FirstOrDefault(x => x.Name.LocalName == "CodAutorizacion")?.Value;
        var dueText = response.Descendants().FirstOrDefault(x => x.Name.LocalName == "FchVto" || x.Name.LocalName == "CAEFchVto")?.Value;
        var num = Int(response, "CbteDesde");
        return new ArcaComprobanteEstado(num == numero && long.TryParse(caeText, out _), num, long.TryParse(caeText, out var cae) ? cae : null,
            DateTime.TryParseExact(dueText, "yyyyMMdd", Invariant, DateTimeStyles.None, out var due) ? due : null, response.ToString(SaveOptions.DisableFormatting));
    }

    public async Task<IReadOnlyList<(int Codigo, string Descripcion)>> ObtenerAlicuotasAsync(ArcaTenantConfig config, CancellationToken ct)
    {
        var response = await Call(config, "FEParamGetTiposIva", new XElement(Ws + "FEParamGetTiposIva", Auth(await tickets.ObtenerAsync(config, ct), config)), ct);
        return response.Descendants().Where(x => x.Name.LocalName == "AlicIva").Select(x => (int.TryParse(x.Elements().FirstOrDefault(e => e.Name.LocalName == "Id")?.Value, out var id) ? id : 0, x.Elements().FirstOrDefault(e => e.Name.LocalName == "Desc")?.Value ?? "")).Where(x => x.Item1 > 0).ToArray();
    }

    private async Task<XElement> Call(ArcaTenantConfig config, string method, XElement methodBody, CancellationToken ct)
    {
        // ARCA (ex AFIP): el dominio del web service sigue siendo afip.gov.ar
        var endpoint = config.Ambiente == ArcaAmbiente.Produccion ? "https://servicios1.afip.gov.ar/wsfev1/service.asmx" : "https://wswhomo.afip.gov.ar/wsfev1/service.asmx";
        var envelope = new XDocument(new XElement(Soap + "Envelope", new XAttribute(XNamespace.Xmlns + "soap", Soap), new XElement(Soap + "Body", methodBody)));
        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint) { Content = new StringContent(envelope.ToString(SaveOptions.DisableFormatting), Encoding.UTF8, "text/xml") };
        request.Headers.Add("SOAPAction", $"http://ar.gov.afip.dif.FEV1/{method}"); // ARCA (ex AFIP): namespace SOAP oficial
        using var response = await clients.CreateClient("arca-wsfe").SendAsync(request, ct);
        var body = await response.Content.ReadAsStringAsync(ct);
        response.EnsureSuccessStatusCode();
        var xml = XDocument.Parse(body);
        var fault = xml.Descendants().FirstOrDefault(x => x.Name.LocalName == "Fault"); if (fault is not null) throw new HttpRequestException("ARCA WSFE devolvió un error SOAP.");
        return xml.Descendants().FirstOrDefault(x => x.Name.LocalName == method + "Result") ?? throw new InvalidOperationException($"WSFE no devolvió resultado para {method}.");
    }

    private static XElement Auth(WsaaTicket ticket, ArcaTenantConfig config) => new("Auth", new XElement("Token", ticket.Token), new XElement("Sign", ticket.Sign), new XElement("Cuit", new string(config.Cuit.Where(char.IsDigit).ToArray())));
    private static string Money(decimal amount) => amount.ToString("0.00", Invariant);
    private static int Int(XElement root, string name) => int.TryParse(root.Descendants().FirstOrDefault(x => x.Name.LocalName == name)?.Value, out var value) ? value : 0;
    // Tipos válidos según WSFEv1: Facturas A=1, B=6, C=11; Notas de Crédito A=3, B=8, C=13
    private static void ValidarTipo(int tipo) { if (tipo is not (1 or 3 or 6 or 8 or 11 or 13)) throw new ArgumentOutOfRangeException(nameof(tipo), $"Tipo de comprobante {tipo} no soportado. Válidos: 1,3,6,8,11,13."); }
}

public static class ArcaIva
{
    public static int Codigo(decimal porcentaje) => porcentaje switch { 0m => 3, 2.5m => 9, 5m => 8, 10.5m => 4, 21m => 5, 27m => 6, _ => throw new ArgumentOutOfRangeException(nameof(porcentaje), "Alícuota no soportada por WSFEv1.") };
    public static IReadOnlyList<AlicuotaIva> Calcular(decimal total, IEnumerable<(decimal Porcentaje, decimal Peso)> tasas)
    {
        if (total < 0) throw new ArgumentOutOfRangeException(nameof(total));
        var normalized = tasas.ToArray(); if (normalized.Length == 0) normalized = [(0m, 1m)];
        if (normalized.Any(x => x.Peso <= 0 || x.Porcentaje < 0 || x.Porcentaje > 100)) throw new ArgumentException("Tasas de IVA inválidas.");
        var sum = normalized.Sum(x => x.Peso); decimal allocated = 0; var result = new List<AlicuotaIva>();
        for (var i = 0; i < normalized.Length; i++)
        {
            var (rate, weight) = normalized[i]; var gross = i == normalized.Length - 1 ? total - allocated : Math.Round(total * weight / sum, 2, MidpointRounding.AwayFromZero); allocated += gross;
            var net = Math.Round(gross / (1 + rate / 100), 2, MidpointRounding.AwayFromZero); result.Add(new AlicuotaIva(rate, net, gross - net));
        }
        return result;
    }
}
