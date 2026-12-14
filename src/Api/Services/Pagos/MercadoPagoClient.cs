using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Ecommerce.Api.Common;
using Ecommerce.Domain.Entities;
using Microsoft.Extensions.Options;

namespace Ecommerce.Api.Services.Pagos;

/// <summary>
/// Cliente tipado para la API de MercadoPago (Checkout Pro, Órdenes QR, Consulta de pagos).
/// NO usa paquetes NuGet oficiales: implementación directa con HttpClient.
/// </summary>
public sealed class MercadoPagoClient : IMercadoPagoClient
{
    private readonly HttpClient _http;
    private readonly MercadoPagoOptions _options;
    private readonly ILogger<MercadoPagoClient> _logger;

    public MercadoPagoClient(HttpClient http, IOptions<MercadoPagoOptions> options, ILogger<MercadoPagoClient> logger)
    {
        _http = http;
        _options = options.Value;
        _logger = logger;
        _http.BaseAddress = new Uri(_options.BaseUrl.TrimEnd('/') + "/");
        _http.DefaultRequestHeaders.Authorization = new("Bearer", _options.AccessToken);
        _http.DefaultRequestHeaders.Accept.ParseAdd("application/json");
    }

    /// <summary>
    /// Crea una preferencia de pago (Checkout Pro).
    /// Doc: https://www.mercadopago.com.ar/developers/es/reference/preferences/_checkout_preferences/post
    /// </summary>
    public async Task<Result<PreferenciaResponse>> CrearPreferenciaAsync(PreferenciaRequest request, CancellationToken ct = default)
    {
        if (!_options.IsValid)
            return Result<PreferenciaResponse>.Failure("Configuración MercadoPago incompleta (AccessToken/WebhookSecret).");

        try
        {
            var response = await _http.PostAsJsonAsync("checkout/preferences", request, ct);
            var content = await response.Content.ReadAsStringAsync(ct);

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogError("MP CrearPreferencia falló: {Status} - {Content}", response.StatusCode, content);
                return Result<PreferenciaResponse>.Failure($"Error MP: {response.StatusCode}");
            }

            var preferencia = JsonSerializer.Deserialize<PreferenciaResponse>(content, JsonOpts);
            return preferencia is not null
                ? Result<PreferenciaResponse>.Success(preferencia)
                : Result<PreferenciaResponse>.Failure("Respuesta inválida de MP");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Excepción al crear preferencia MP");
            return Result<PreferenciaResponse>.Failure($"Error de red: {ex.Message}");
        }
    }

    /// <summary>
    /// Crea una orden QR (instore orders v2) para cobro presencial.
    /// Doc: https://www.mercadopago.com.ar/developers/es/reference/instore_orders/_instore_qr_seller_collectors_user_id_pos_external_pos_id/put
    /// Nota: Requiere POS configurado en la cuenta MP. Usamos external_pos_id = "pos-{sucursalId}".
    /// </summary>
    public async Task<Result<QrOrdenResponse>> CrearOrdenQrAsync(QrOrdenRequest request, CancellationToken ct = default)
    {
        if (!_options.IsValid)
            return Result<QrOrdenResponse>.Failure("Configuración MercadoPago incompleta.");

        try
        {
            // PUT /instore/qr/seller/collectors/{user_id}/pos/{external_pos_id}/orders
            // user_id se obtiene del access token (no se pasa en URL en v2)
            var url = $"instore/qr/seller/collectors/me/pos/{request.ExternalPosId}/orders";
            var response = await _http.PutAsJsonAsync(url, request, ct);
            var content = await response.Content.ReadAsStringAsync(ct);

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogError("MP CrearOrdenQR falló: {Status} - {Content}", response.StatusCode, content);
                return Result<QrOrdenResponse>.Failure($"Error MP: {response.StatusCode}");
            }

            var orden = JsonSerializer.Deserialize<QrOrdenResponse>(content, JsonOpts);
            return orden is not null
                ? Result<QrOrdenResponse>.Success(orden)
                : Result<QrOrdenResponse>.Failure("Respuesta inválida de MP");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Excepción al crear orden QR MP");
            return Result<QrOrdenResponse>.Failure($"Error de red: {ex.Message}");
        }
    }

    /// <summary>
    /// Consulta un pago por su ID de MercadoPago.
    /// Doc: https://www.mercadopago.com.ar/developers/es/reference/payments/_payments_id/get
    /// </summary>
    public async Task<Result<PaymentResponse>> ConsultarPagoAsync(long paymentId, CancellationToken ct = default)
    {
        if (!_options.IsValid)
            return Result<PaymentResponse>.Failure("Configuración MercadoPago incompleta.");

        try
        {
            var response = await _http.GetAsync($"v1/payments/{paymentId}", ct);
            var content = await response.Content.ReadAsStringAsync(ct);

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogError("MP ConsultarPago falló: {Status} - {Content}", response.StatusCode, content);
                return Result<PaymentResponse>.Failure($"Error MP: {response.StatusCode}");
            }

            var payment = JsonSerializer.Deserialize<PaymentResponse>(content, JsonOpts);
            return payment is not null
                ? Result<PaymentResponse>.Success(payment)
                : Result<PaymentResponse>.Failure("Respuesta inválida de MP");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Excepción al consultar pago MP {PaymentId}", paymentId);
            return Result<PaymentResponse>.Failure($"Error de red: {ex.Message}");
        }
    }

    /// <summary>
    /// Consulta un pago por external_reference (nuestra ventaId).
    /// Usa el endpoint de búsqueda con filtro.
    /// </summary>
    public async Task<Result<PaymentResponse?>> ConsultarPagoPorReferenciaAsync(string externalReference, CancellationToken ct = default)
    {
        if (!_options.IsValid)
            return Result<PaymentResponse?>.Failure("Configuración MercadoPago incompleta.");

        try
        {
            var url = $"v1/payments/search?external_reference={Uri.EscapeDataString(externalReference)}&limit=1";
            var response = await _http.GetAsync(url, ct);
            var content = await response.Content.ReadAsStringAsync(ct);

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogError("MP ConsultarPagoPorReferencia falló: {Status} - {Content}", response.StatusCode, content);
                return Result<PaymentResponse?>.Failure($"Error MP: {response.StatusCode}");
            }

            var searchResult = JsonSerializer.Deserialize<PaymentSearchResponse>(content, JsonOpts);
            var payment = searchResult?.Results?.FirstOrDefault();
            return Result<PaymentResponse?>.Success(payment);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Excepción al buscar pago MP por referencia {Ref}", externalReference);
            return Result<PaymentResponse?>.Failure($"Error de red: {ex.Message}");
        }
    }

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };
}

/// <summary>Request para crear preferencia (Checkout Pro).</summary>
public sealed record PreferenciaRequest(
    [property: JsonPropertyName("items")] IReadOnlyList<PreferenciaItem> Items,
    [property: JsonPropertyName("external_reference")] string ExternalReference,
    [property: JsonPropertyName("payer")] PreferenciaPayer? Payer = null,
    [property: JsonPropertyName("back_urls")] PreferenciaBackUrls? BackUrls = null,
    [property: JsonPropertyName("notification_url")] string? NotificationUrl = null,
    [property: JsonPropertyName("expires")] bool Expires = true,
    [property: JsonPropertyName("expiration_date_from")] string? ExpirationDateFrom = null,
    [property: JsonPropertyName("expiration_date_to")] string? ExpirationDateTo = null
);

public sealed record PreferenciaItem(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("quantity")] int Quantity,
    [property: JsonPropertyName("unit_price")] decimal UnitPrice,
    [property: JsonPropertyName("currency_id")] string CurrencyId = "ARS",
    [property: JsonPropertyName("description")] string? Description = null
);

public sealed record PreferenciaPayer(
    [property: JsonPropertyName("email")] string? Email = null,
    [property: JsonPropertyName("name")] string? Name = null,
    [property: JsonPropertyName("surname")] string? Surname = null,
    [property: JsonPropertyName("phone")] PreferenciaPhone? Phone = null,
    [property: JsonPropertyName("address")] PreferenciaAddress? Address = null
);

public sealed record PreferenciaPhone(
    [property: JsonPropertyName("area_code")] string? AreaCode = null,
    [property: JsonPropertyName("number")] string? Number = null
);

public sealed record PreferenciaAddress(
    [property: JsonPropertyName("street_name")] string? StreetName = null,
    [property: JsonPropertyName("street_number")] string? StreetNumber = null,
    [property: JsonPropertyName("zip_code")] string? ZipCode = null
);

public sealed record PreferenciaBackUrls(
    [property: JsonPropertyName("success")] string Success,
    [property: JsonPropertyName("failure")] string Failure,
    [property: JsonPropertyName("pending")] string Pending
);

/// <summary>Response de preferencia creada.</summary>
public sealed record PreferenciaResponse(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("init_point")] string InitPoint,
    [property: JsonPropertyName("sandbox_init_point")] string SandboxInitPoint
);

/// <summary>Request para crear orden QR (instore orders v2).</summary>
public sealed record QrOrdenRequest(
    [property: JsonPropertyName("external_reference")] string ExternalReference,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("total_amount")] decimal TotalAmount,
    [property: JsonPropertyName("items")] IReadOnlyList<QrOrdenItem> Items,
    [property: JsonPropertyName("description")] string? Description = null,
    [property: JsonPropertyName("notification_url")] string? NotificationUrl = null,
    [property: JsonPropertyName("expiration_date")] string? ExpirationDate = null, // ISO 8601
    [property: JsonPropertyName("external_pos_id")] string ExternalPosId = ""
);

public sealed record QrOrdenItem(
    [property: JsonPropertyName("sku_number")] string SkuNumber,
    [property: JsonPropertyName("category")] string Category,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("unit_price")] decimal UnitPrice,
    [property: JsonPropertyName("quantity")] int Quantity,
    [property: JsonPropertyName("total_amount")] decimal TotalAmount,
    [property: JsonPropertyName("description")] string? Description = null,
    [property: JsonPropertyName("unit_measure")] string UnitMeasure = "unit"
);

/// <summary>Response de orden QR creada.</summary>
public sealed record QrOrdenResponse(
    [property: JsonPropertyName("in_store_order_id")] string InStoreOrderId,
    [property: JsonPropertyName("qr_data")] string QrData,
    [property: JsonPropertyName("expiration_date")] string ExpirationDate
);

/// <summary>Response de consulta de pago.</summary>
public sealed record PaymentResponse(
    [property: JsonPropertyName("id")] long Id,
    [property: JsonPropertyName("external_reference")] string? ExternalReference,
    [property: JsonPropertyName("status")] string Status, // approved, pending, rejected, cancelled, refunded, charged_back
    [property: JsonPropertyName("status_detail")] string? StatusDetail,
    [property: JsonPropertyName("transaction_amount")] decimal TransactionAmount,
    [property: JsonPropertyName("currency_id")] string CurrencyId,
    [property: JsonPropertyName("date_created")] string DateCreated,
    [property: JsonPropertyName("date_approved")] string? DateApproved,
    [property: JsonPropertyName("payment_method_id")] string? PaymentMethodId,
    [property: JsonPropertyName("payment_type_id")] string? PaymentTypeId,
    [property: JsonPropertyName("description")] string? Description,
    [property: JsonPropertyName("metadata")] Dictionary<string, string>? Metadata
)
{
    public EstadoPago MapearEstado()
        => Status.ToLowerInvariant() switch
        {
            "approved" => EstadoPago.Aprobado,
            "pending" => EstadoPago.Pendiente,
            "rejected" => EstadoPago.Rechazado,
            "cancelled" => EstadoPago.Rechazado,
            "refunded" => EstadoPago.Devuelto,
            "charged_back" => EstadoPago.Devuelto,
            _ => EstadoPago.Pendiente
        };
}

public sealed record PaymentSearchResponse(
    [property: JsonPropertyName("results")] List<PaymentResponse>? Results
);