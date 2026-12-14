using System.Security.Cryptography;
using System.Text;
using Ecommerce.Api.Services.Pagos;
using Microsoft.Extensions.Options;
using Xunit;

namespace Ecommerce.Tests.Pagos;

// Tests del validador de firma de webhooks de MercadoPago con el formato REAL:
// - Header x-signature: "ts=1704908010,v1=618c8534..." (partes separadas por COMA, clave=valor)
// - Manifest firmado: "id:{data.id};request-id:{x-request-id};ts:{ts};"
//   (data.id alfanumérico va en minúsculas)
// Doc: https://www.mercadopago.com.ar/developers/es/docs/your-integrations/notifications/webhooks
public sealed class PagosWebhookTests
{
    private readonly ManualTimeProvider _timeProvider = new();
    private const string WebhookSecret = "test_webhook_secret_12345678901234567890";
    private const string DataId = "123456789";

    private MercadoPagoWebhookValidator CrearValidator()
    {
        var options = Options.Create(new MercadoPagoOptions
        {
            AccessToken = "TEST-123",
            WebhookSecret = WebhookSecret,
            BaseUrl = "https://api.mercadopago.com"
        });
        return new MercadoPagoWebhookValidator(options, _timeProvider, new FakeLogger<MercadoPagoWebhookValidator>());
    }

    /// <summary>Arma el header x-signature como lo firma MercadoPago de verdad.</summary>
    private static string GenerarFirmaValida(string dataId, string requestId, long ts)
    {
        var manifest = $"id:{dataId.ToLowerInvariant()};request-id:{requestId};ts:{ts};";
        byte[] hash;
        using (var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(WebhookSecret)))
        {
            hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(manifest));
        }
        return $"ts={ts},v1={Convert.ToHexString(hash).ToLowerInvariant()}";
    }

    [Fact]
    public void Webhook_FirmaValida_RetornaTrue()
    {
        var validator = CrearValidator();
        _timeProvider.SetUtcNow(DateTimeOffset.FromUnixTimeSeconds(1700000000));

        var requestId = "req-abc-123";
        const long ts = 1700000000L;
        var signature = GenerarFirmaValida(DataId, requestId, ts);

        var result = validator.ValidarFirma(DataId, signature, requestId);

        Assert.True(result);
    }

    [Fact]
    public void Webhook_FirmaInvalida_RetornaFalse()
    {
        var validator = CrearValidator();
        _timeProvider.SetUtcNow(DateTimeOffset.FromUnixTimeSeconds(1700000000));

        var requestId = "req-abc-123";
        const long ts = 1700000000L;
        // Firma con el hash correcto pero otro request-id => el manifest no coincide
        var signature = GenerarFirmaValida(DataId, "otro-request-id", ts);

        var result = validator.ValidarFirma(DataId, signature, requestId);

        Assert.False(result);
    }

    [Fact]
    public void Webhook_FirmaHexInvalido_RetornaFalse()
    {
        var validator = CrearValidator();
        _timeProvider.SetUtcNow(DateTimeOffset.FromUnixTimeSeconds(1700000000));

        var requestId = "req-abc-123";
        const long ts = 1700000000L;
        var signature = $"ts={ts},v1=ffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffff";

        var result = validator.ValidarFirma(DataId, signature, requestId);

        Assert.False(result);
    }

    [Fact]
    public void Webhook_TimestampMuyViejo_RetornaFalse()
    {
        var validator = CrearValidator();
        _timeProvider.SetUtcNow(DateTimeOffset.FromUnixTimeSeconds(1700000600));

        var requestId = "req-abc-123";
        const long ts = 1700000000L;
        var signature = GenerarFirmaValida(DataId, requestId, ts);

        var result = validator.ValidarFirma(DataId, signature, requestId);

        Assert.False(result);
    }

    [Fact]
    public void Webhook_HeaderFaltante_RetornaFalse()
    {
        var validator = CrearValidator();
        _timeProvider.SetUtcNow(DateTimeOffset.FromUnixTimeSeconds(1700000000));

        const long ts = 1700000000L;
        var signature = GenerarFirmaValida(DataId, "req-abc-123", ts);

        Assert.False(validator.ValidarFirma(DataId, null, "req-123"));
        Assert.False(validator.ValidarFirma(DataId, signature, null));
        Assert.False(validator.ValidarFirma(DataId, "", ""));
        // Formato viejo/inventado (ts:...;v1:...) ya no es válido
        Assert.False(validator.ValidarFirma(DataId, $"ts:{ts};v1:abc", "req-123"));
    }

    [Fact]
    public void Webhook_SinDataId_RetornaFalse()
    {
        var validator = CrearValidator();
        _timeProvider.SetUtcNow(DateTimeOffset.FromUnixTimeSeconds(1700000000));

        var requestId = "req-abc-123";
        const long ts = 1700000000L;
        var signature = GenerarFirmaValida(DataId, requestId, ts);

        // El módulo extrae data.id del query string o del body; si no viene, pasa null/empty
        Assert.False(validator.ValidarFirma(null, signature, requestId));
        Assert.False(validator.ValidarFirma("", signature, requestId));
    }
}
