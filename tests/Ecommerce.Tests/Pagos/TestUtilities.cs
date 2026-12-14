using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using Ecommerce.Api.Common;
using Ecommerce.Data;
using Ecommerce.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Ecommerce.Tests.Pagos;

/// <summary>Versión local de PaymentResponse para tests (evita depender de internal del Api).</summary>
internal sealed record PaymentResponse(
    [property: JsonPropertyName("id")] long Id,
    [property: JsonPropertyName("external_reference")] string? ExternalReference,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("status_detail")] string? StatusDetail,
    [property: JsonPropertyName("transaction_amount")] decimal TransactionAmount,
    [property: JsonPropertyName("currency_id")] string CurrencyId,
    [property: JsonPropertyName("date_created")] string DateCreated,
    [property: JsonPropertyName("date_approved")] string? DateApproved,
    [property: JsonPropertyName("payment_method_id")] string? PaymentMethodId,
    [property: JsonPropertyName("payment_type_id")] string? PaymentTypeId,
    [property: JsonPropertyName("description")] string? Description,
    [property: JsonPropertyName("metadata")] Dictionary<string, string>? Metadata
);

/// <summary>Versión local de PaymentSearchResponse para tests.</summary>
internal sealed record PaymentSearchResponse
{
    public List<PaymentResponse>? Results { get; init; }
}

/// <summary>TimeProvider manual para tests (evita dependencia de Microsoft.Extensions.Time.Testing).</summary>
internal sealed class ManualTimeProvider : TimeProvider
{
    private DateTimeOffset _utcNow = DateTimeOffset.UtcNow;

    public void SetUtcNow(DateTimeOffset utcNow) => _utcNow = utcNow;

    public override DateTimeOffset GetUtcNow() => _utcNow;
}

/// <summary>Logger fake para tests.</summary>
internal sealed class FakeLogger : ILogger
{
    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
    public bool IsEnabled(LogLevel logLevel) => false;
    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) { }
}

internal sealed class FakeLogger<T> : ILogger<T>
{
    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
    public bool IsEnabled(LogLevel logLevel) => false;
    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) { }
}

/// <summary>TenantContext fake para tests.</summary>
internal sealed class FakeTenantContext : ITenantContext
{
    public int SucursalId => 1;
}

/// <summary>HttpMessageHandler fake para MercadoPagoClient.</summary>
internal sealed class FakeHttpMessageHandler : HttpMessageHandler
{
    private static PaymentResponse? _paymentResponse;

    public static void SetPaymentResponse(long paymentId, PaymentResponse response) => _paymentResponse = response;

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var url = request.RequestUri?.AbsolutePath ?? "";
        var response = new HttpResponseMessage(System.Net.HttpStatusCode.OK);

        if (url.Contains("/v1/payments/") && url.Contains("/search"))
        {
            var json = System.Text.Json.JsonSerializer.Serialize(new PaymentSearchResponse
            {
                Results = _paymentResponse != null ? [_paymentResponse] : []
            });
            response.Content = new StringContent(json, Encoding.UTF8, "application/json");
        }
        else if (url.Contains("/v1/payments/"))
        {
            if (_paymentResponse != null)
            {
                var json = System.Text.Json.JsonSerializer.Serialize(_paymentResponse);
                response.Content = new StringContent(json, Encoding.UTF8, "application/json");
            }
            else
            {
                response.StatusCode = System.Net.HttpStatusCode.NotFound;
            }
        }
        else if (url.Contains("/checkout/preferences"))
        {
            response.Content = new StringContent("""{"id": "pref_test", "init_point": "https://mp.com/init", "sandbox_init_point": "https://sandbox.mp.com/init"}""", Encoding.UTF8, "application/json");
        }
        else if (url.Contains("/instore/qr/seller/collectors/me/pos/"))
        {
            response.Content = new StringContent("""{"in_store_order_id": "order_123", "qr_data": "qr_data_123", "expiration_date": "2025-12-31T23:59:59Z"}""", Encoding.UTF8, "application/json");
        }
        else
        {
            response.StatusCode = System.Net.HttpStatusCode.NotFound;
        }

        return Task.FromResult(response);
    }
}