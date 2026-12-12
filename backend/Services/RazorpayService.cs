using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using PgManagement.Api.Domain.Entities;

namespace PgManagement.Api.Services;

public record RazorpayOrderCreated(
    string OrderId,
    string KeyId,
    string Receipt,
    bool IsSimulated);

public interface IRazorpayService
{
    Task<RazorpayOrderCreated> CreateOrderAsync(
        PgProperty property,
        RentInvoice invoice,
        long amountInPaise,
        CancellationToken cancellationToken = default);

    bool VerifyWebhookSignature(
        string rawPayload,
        string signatureHeader,
        string? propertyWebhookSecret);
}

public class RazorpayService : IRazorpayService
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly RazorpayOptions _options;
    private readonly IPropertySecretProtector _secretProtector;

    public RazorpayService(
        IHttpClientFactory httpClientFactory,
        IOptions<RazorpayOptions> options,
        IPropertySecretProtector secretProtector)
    {
        _httpClientFactory = httpClientFactory;
        _options = options.Value;
        _secretProtector = secretProtector;
    }

    public async Task<RazorpayOrderCreated> CreateOrderAsync(
        PgProperty property,
        RentInvoice invoice,
        long amountInPaise,
        CancellationToken cancellationToken = default)
    {
        var keyId = !string.IsNullOrWhiteSpace(property.RazorpayKeyId)
            ? property.RazorpayKeyId.Trim()
            : _options.DefaultKeyId.Trim();

        var decryptedPropertySecret = _secretProtector.Unprotect(property.RazorpayKeySecret);
        var keySecret = !string.IsNullOrWhiteSpace(decryptedPropertySecret)
            ? decryptedPropertySecret
            : _options.DefaultKeySecret.Trim();

        var receipt = $"inv_{invoice.Id}_{invoice.BillingMonth.Replace("-", "")}";

        if (string.IsNullOrWhiteSpace(keyId) || string.IsNullOrWhiteSpace(keySecret))
        {
            if (!_options.AllowSimulatedOrders)
            {
                throw new InvalidOperationException("Razorpay credentials are not configured for this property.");
            }

            var simulatedId = $"order_sim_{invoice.Id}_{Guid.NewGuid():N}"[..26];
            return new RazorpayOrderCreated(
                simulatedId,
                string.IsNullOrWhiteSpace(keyId) ? "rzp_test_simulated" : keyId,
                receipt,
                IsSimulated: true);
        }

        var client = _httpClientFactory.CreateClient("Razorpay");
        var basicToken = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{keyId}:{keySecret}"));

        using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.razorpay.com/v1/orders");
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", basicToken);

        var payload = new
        {
            amount = amountInPaise,
            currency = "INR",
            receipt,
            notes = new
            {
                invoiceId = invoice.Id.ToString(),
                propertyId = invoice.PropertyId.ToString(),
                pgOwnerId = invoice.PgOwnerId.ToString(),
                billingMonth = invoice.BillingMonth
            }
        };

        request.Content = new StringContent(
            JsonSerializer.Serialize(payload),
            Encoding.UTF8,
            "application/json");

        using var response = await client.SendAsync(request, cancellationToken);
        var responseBody = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"Razorpay order creation failed ({(int)response.StatusCode}): {responseBody}");
        }

        using var doc = JsonDocument.Parse(responseBody);
        var orderId = doc.RootElement.GetProperty("id").GetString()
            ?? throw new InvalidOperationException("Razorpay order response did not include an order id.");

        return new RazorpayOrderCreated(orderId, keyId, receipt, IsSimulated: false);
    }

    public bool VerifyWebhookSignature(string rawPayload, string signatureHeader, string? propertyWebhookSecret)
    {
        if (string.IsNullOrWhiteSpace(rawPayload) || string.IsNullOrWhiteSpace(signatureHeader))
        {
            return false;
        }

        var providedBytes = Encoding.UTF8.GetBytes(signatureHeader.Trim().ToLowerInvariant());
        var payloadBytes = Encoding.UTF8.GetBytes(rawPayload);

        var candidateSecrets = new List<string>();
        if (!string.IsNullOrWhiteSpace(_options.WebhookSecret))
        {
            candidateSecrets.Add(_options.WebhookSecret.Trim());
        }
        if (!string.IsNullOrWhiteSpace(propertyWebhookSecret) &&
            !candidateSecrets.Contains(propertyWebhookSecret.Trim(), StringComparer.Ordinal))
        {
            candidateSecrets.Add(propertyWebhookSecret.Trim());
        }

        foreach (var secret in candidateSecrets)
        {
            using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
            var hash = hmac.ComputeHash(payloadBytes);
            var expectedHex = Convert.ToHexString(hash).ToLowerInvariant();
            var expectedBytes = Encoding.UTF8.GetBytes(expectedHex);

            if (expectedBytes.Length == providedBytes.Length &&
                CryptographicOperations.FixedTimeEquals(expectedBytes, providedBytes))
            {
                return true;
            }
        }

        return false;
    }
}
