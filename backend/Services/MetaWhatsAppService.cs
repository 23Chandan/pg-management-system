using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace PgManagement.Api.Services;

public record NotificationDeliveryResult(
    bool Success,
    bool Simulated,
    string? ExternalId,
    string? ErrorMessage);

public interface IWhatsAppService
{
    Task<NotificationDeliveryResult> SendTextMessageAsync(
        string recipientPhone,
        string messageBody,
        CancellationToken cancellationToken = default);
}

public class MetaWhatsAppService : IWhatsAppService
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly WhatsAppOptions _options;
    private readonly ILogger<MetaWhatsAppService> _logger;

    public MetaWhatsAppService(
        IHttpClientFactory httpClientFactory,
        IOptions<WhatsAppOptions> options,
        ILogger<MetaWhatsAppService> logger)
    {
        _httpClientFactory = httpClientFactory;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<NotificationDeliveryResult> SendTextMessageAsync(
        string recipientPhone,
        string messageBody,
        CancellationToken cancellationToken = default)
    {
        var normalizedPhone = NormalizePhoneNumber(recipientPhone, _options.DefaultCountryCode);
        if (string.IsNullOrWhiteSpace(normalizedPhone))
        {
            return new NotificationDeliveryResult(false, false, null, "Recipient phone number is empty or invalid.");
        }

        if (!_options.Enabled ||
            string.IsNullOrWhiteSpace(_options.PhoneNumberId) ||
            string.IsNullOrWhiteSpace(_options.AccessToken))
        {
            if (_options.SimulateWhenDisabled)
            {
                _logger.LogInformation(
                    "[WhatsApp Simulated] To={Phone} Body={Body}",
                    normalizedPhone,
                    messageBody);
                return new NotificationDeliveryResult(
                    true,
                    true,
                    $"wa_sim_{Guid.NewGuid():N}"[..20],
                    null);
            }

            return new NotificationDeliveryResult(
                false,
                false,
                null,
                "Meta WhatsApp Cloud API is disabled or missing credentials.");
        }

        try
        {
            var client = _httpClientFactory.CreateClient("MetaWhatsApp");
            var endpoint = $"https://graph.facebook.com/{_options.ApiVersion}/{_options.PhoneNumberId}/messages";

            using var request = new HttpRequestMessage(HttpMethod.Post, endpoint);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _options.AccessToken);

            var payload = new
            {
                messaging_product = "whatsapp",
                recipient_type = "individual",
                to = normalizedPhone,
                type = "text",
                text = new
                {
                    preview_url = false,
                    body = messageBody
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
                _logger.LogWarning(
                    "Meta WhatsApp API returned {StatusCode}: {Response}",
                    (int)response.StatusCode,
                    responseBody);
                return new NotificationDeliveryResult(false, false, null, $"WhatsApp API error ({(int)response.StatusCode})");
            }

            string? messageId = null;
            try
            {
                using var doc = JsonDocument.Parse(responseBody);
                if (doc.RootElement.TryGetProperty("messages", out var messages) &&
                    messages.ValueKind == JsonValueKind.Array &&
                    messages.GetArrayLength() > 0 &&
                    messages[0].TryGetProperty("id", out var idProp))
                {
                    messageId = idProp.GetString();
                }
            }
            catch (JsonException)
            {
                // Ignore parse error if delivery succeeded
            }

            return new NotificationDeliveryResult(true, false, messageId, null);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to send WhatsApp message to {Phone}.", normalizedPhone);
            return new NotificationDeliveryResult(false, false, null, ex.Message);
        }
    }

    private static string NormalizePhoneNumber(string phone, string defaultCountryCode)
    {
        var digits = new string((phone ?? string.Empty).Where(char.IsDigit).ToArray());
        if (digits.Length == 0)
        {
            return string.Empty;
        }

        if (digits.Length == 10 && !string.IsNullOrWhiteSpace(defaultCountryCode))
        {
            return $"{defaultCountryCode.Trim()}{digits}";
        }

        return digits;
    }
}
