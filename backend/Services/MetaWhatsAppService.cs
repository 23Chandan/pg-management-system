using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace PgManagement.Api.Services;

public record NotificationDeliveryResult(
    bool Success,
    bool Simulated,
    string? ExternalId,
    string? ErrorMessage,
    int? HttpStatusCode = null,
    int? MetaErrorCode = null,
    bool UsedTemplateFallback = false,
    string? NormalizedPhone = null);

public interface IWhatsAppService
{
    Task<NotificationDeliveryResult> SendTextMessageAsync(
        string recipientPhone,
        string messageBody,
        CancellationToken cancellationToken = default);

    Task<NotificationDeliveryResult> SendTextMessageAsync(
        string recipientPhone,
        string messageBody,
        bool allowTemplateFallback,
        string? templateNameOverride = null,
        string? templateLanguageOverride = null,
        CancellationToken cancellationToken = default);

    Task<NotificationDeliveryResult> SendTemplateMessageAsync(
        string recipientPhone,
        string templateName,
        string? languageCode = null,
        IReadOnlyList<string>? bodyParameters = null,
        CancellationToken cancellationToken = default);
}

public class MetaWhatsAppService : IWhatsAppService
{
    private const int MetaReEngagementWindowErrorCode = 131047;

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IOptionsMonitor<WhatsAppOptions> _optionsMonitor;
    private readonly ILogger<MetaWhatsAppService> _logger;

    private WhatsAppOptions CurrentOptions => _optionsMonitor.CurrentValue;

    public MetaWhatsAppService(
        IHttpClientFactory httpClientFactory,
        IOptionsMonitor<WhatsAppOptions> optionsMonitor,
        ILogger<MetaWhatsAppService> logger)
    {
        _httpClientFactory = httpClientFactory;
        _optionsMonitor = optionsMonitor;
        _logger = logger;
    }

    public Task<NotificationDeliveryResult> SendTextMessageAsync(
        string recipientPhone,
        string messageBody,
        CancellationToken cancellationToken = default) =>
        SendTextMessageAsync(
            recipientPhone,
            messageBody,
            allowTemplateFallback: CurrentOptions.FallbackToTemplateOn131047,
            templateNameOverride: null,
            templateLanguageOverride: null,
            cancellationToken: cancellationToken);

    public async Task<NotificationDeliveryResult> SendTextMessageAsync(
        string recipientPhone,
        string messageBody,
        bool allowTemplateFallback,
        string? templateNameOverride = null,
        string? templateLanguageOverride = null,
        CancellationToken cancellationToken = default)
    {
        var opts = CurrentOptions;
        var normalizedPhone = NormalizePhoneNumber(recipientPhone, opts.DefaultCountryCode);
        if (string.IsNullOrWhiteSpace(normalizedPhone))
        {
            _logger.LogWarning("WhatsApp send skipped: empty or invalid recipient phone '{RawPhone}'.", recipientPhone);
            return new NotificationDeliveryResult(false, false, null, "Recipient phone number is empty or invalid.");
        }

        if (!IsLiveConfigured(opts, out var disabledResult, normalizedPhone, messageBody))
        {
            return disabledResult!;
        }

        var payload = new
        {
            messaging_product = "whatsapp",
            recipient_type = "individual",
            to = normalizedPhone,
            type = "text",
            text = new
            {
                preview_url = true,
                body = messageBody
            }
        };

        var result = await PostToMetaGraphAsync(opts, normalizedPhone, payload, "text", cancellationToken);

        if (!result.Success &&
            result.MetaErrorCode == MetaReEngagementWindowErrorCode &&
            allowTemplateFallback &&
            opts.FallbackToTemplateOn131047)
        {
            var fallbackTemplate = string.IsNullOrWhiteSpace(templateNameOverride)
                ? (opts.DefaultTemplateName ?? "hello_world")
                : templateNameOverride.Trim();
            var fallbackLang = string.IsNullOrWhiteSpace(templateLanguageOverride)
                ? (opts.DefaultTemplateLanguage ?? "en_US")
                : templateLanguageOverride.Trim();

            _logger.LogWarning(
                "Meta WhatsApp returned error 131047 (outside 24h window) for {Phone}; attempting template fallback '{TemplateName}' ({Language}).",
                normalizedPhone,
                fallbackTemplate,
                fallbackLang);

            var templateResult = await SendTemplateMessageAsync(
                normalizedPhone,
                fallbackTemplate,
                fallbackLang,
                bodyParameters: null,
                cancellationToken: cancellationToken);

            return templateResult with
            {
                UsedTemplateFallback = templateResult.Success,
                ErrorMessage = templateResult.Success
                    ? null
                    : $"Text failed with 131047; template fallback '{fallbackTemplate}' also failed: {templateResult.ErrorMessage}"
            };
        }

        return result;
    }

    public async Task<NotificationDeliveryResult> SendTemplateMessageAsync(
        string recipientPhone,
        string templateName,
        string? languageCode = null,
        IReadOnlyList<string>? bodyParameters = null,
        CancellationToken cancellationToken = default)
    {
        var opts = CurrentOptions;
        var normalizedPhone = NormalizePhoneNumber(recipientPhone, opts.DefaultCountryCode);
        if (string.IsNullOrWhiteSpace(normalizedPhone))
        {
            _logger.LogWarning("WhatsApp template send skipped: empty or invalid recipient phone '{RawPhone}'.", recipientPhone);
            return new NotificationDeliveryResult(false, false, null, "Recipient phone number is empty or invalid.");
        }

        var resolvedTemplate = string.IsNullOrWhiteSpace(templateName)
            ? (opts.DefaultTemplateName ?? "hello_world")
            : templateName.Trim();
        var resolvedLang = string.IsNullOrWhiteSpace(languageCode)
            ? (opts.DefaultTemplateLanguage ?? "en_US")
            : languageCode.Trim();

        if (!IsLiveConfigured(opts, out var disabledResult, normalizedPhone, $"[template:{resolvedTemplate}]"))
        {
            return disabledResult!;
        }

        var templateObj = new Dictionary<string, object>
        {
            ["name"] = resolvedTemplate,
            ["language"] = new { code = resolvedLang }
        };

        if (bodyParameters is { Count: > 0 })
        {
            templateObj["components"] = new[]
            {
                new
                {
                    type = "body",
                    parameters = bodyParameters.Select(p => new { type = "text", text = p }).ToArray()
                }
            };
        }

        var payload = new Dictionary<string, object>
        {
            ["messaging_product"] = "whatsapp",
            ["recipient_type"] = "individual",
            ["to"] = normalizedPhone,
            ["type"] = "template",
            ["template"] = templateObj
        };

        return await PostToMetaGraphAsync(opts, normalizedPhone, payload, $"template:{resolvedTemplate}", cancellationToken);
    }

    private bool IsLiveConfigured(
        WhatsAppOptions opts,
        out NotificationDeliveryResult? disabledResult,
        string normalizedPhone,
        string logSummary)
    {
        if (!opts.Enabled ||
            string.IsNullOrWhiteSpace(opts.PhoneNumberId) ||
            string.IsNullOrWhiteSpace(opts.AccessToken))
        {
            var reason = !opts.Enabled
                ? "WhatsApp:Enabled is false"
                : "WhatsApp:PhoneNumberId or WhatsApp:AccessToken is missing";

            if (opts.SimulateWhenDisabled)
            {
                _logger.LogWarning(
                    "[WhatsApp Simulated - {Reason}] To={Phone} Payload={Summary}",
                    reason,
                    normalizedPhone,
                    logSummary);

                disabledResult = new NotificationDeliveryResult(
                    Success: true,
                    Simulated: true,
                    ExternalId: $"wa_sim_{Guid.NewGuid():N}"[..20],
                    ErrorMessage: null,
                    HttpStatusCode: 200,
                    NormalizedPhone: normalizedPhone);
                return false;
            }

            _logger.LogError(
                "WhatsApp send failed ({Reason}) To={Phone}",
                reason,
                normalizedPhone);

            disabledResult = new NotificationDeliveryResult(
                Success: false,
                Simulated: false,
                ExternalId: null,
                ErrorMessage: $"Meta WhatsApp Cloud API is disabled or missing credentials ({reason}).",
                NormalizedPhone: normalizedPhone);
            return false;
        }

        disabledResult = null;
        return true;
    }

    private async Task<NotificationDeliveryResult> PostToMetaGraphAsync(
        WhatsAppOptions opts,
        string normalizedPhone,
        object payload,
        string dispatchKind,
        CancellationToken cancellationToken)
    {
        var apiVersion = string.IsNullOrWhiteSpace(opts.ApiVersion) ? "v25.0" : opts.ApiVersion.Trim();
        var phoneNumberId = opts.PhoneNumberId.Trim();
        var accessToken = opts.AccessToken.Trim();
        var endpoint = $"https://graph.facebook.com/{apiVersion}/{phoneNumberId}/messages";

        try
        {
            var client = _httpClientFactory.CreateClient("MetaWhatsApp");
            using var request = new HttpRequestMessage(HttpMethod.Post, endpoint);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            request.Content = new StringContent(
                JsonSerializer.Serialize(payload),
                Encoding.UTF8,
                "application/json");

            using var response = await client.SendAsync(request, cancellationToken);
            var statusCode = (int)response.StatusCode;
            var responseBody = await response.Content.ReadAsStringAsync(cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                var (metaCode, metaMessage) = TryParseMetaError(responseBody);
                _logger.LogWarning(
                    "Meta WhatsApp API error ({Kind}) To={Phone} HttpStatus={StatusCode} MetaCode={MetaCode} Response={Response}",
                    dispatchKind,
                    normalizedPhone,
                    statusCode,
                    metaCode,
                    responseBody);

                var errText = metaCode.HasValue
                    ? $"Meta WhatsApp API error {statusCode} (code {metaCode}): {metaMessage ?? responseBody}"
                    : $"Meta WhatsApp API error {statusCode}: {responseBody}";

                return new NotificationDeliveryResult(
                    Success: false,
                    Simulated: false,
                    ExternalId: null,
                    ErrorMessage: errText,
                    HttpStatusCode: statusCode,
                    MetaErrorCode: metaCode,
                    NormalizedPhone: normalizedPhone);
            }

            var messageId = TryParseMessageId(responseBody);
            _logger.LogInformation(
                "Meta WhatsApp sent ({Kind}) To={Phone} HttpStatus={StatusCode} Wamid={Wamid}",
                dispatchKind,
                normalizedPhone,
                statusCode,
                messageId ?? "(none)");

            return new NotificationDeliveryResult(
                Success: true,
                Simulated: false,
                ExternalId: messageId,
                ErrorMessage: null,
                HttpStatusCode: statusCode,
                NormalizedPhone: normalizedPhone);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Meta WhatsApp request failed ({Kind}) To={Phone}.", dispatchKind, normalizedPhone);
            return new NotificationDeliveryResult(
                Success: false,
                Simulated: false,
                ExternalId: null,
                ErrorMessage: ex.Message,
                NormalizedPhone: normalizedPhone);
        }
    }

    public static string NormalizePhoneNumber(string? phone, string defaultCountryCode = "91")
    {
        var digits = new string((phone ?? string.Empty).Where(char.IsDigit).ToArray());
        if (digits.Length == 0)
        {
            return string.Empty;
        }

        if (digits.Length == 11 && digits.StartsWith("0", StringComparison.Ordinal))
        {
            digits = digits[1..];
        }

        var cc = new string((defaultCountryCode ?? "91").Where(char.IsDigit).ToArray());
        if (digits.Length == 10 && !string.IsNullOrWhiteSpace(cc))
        {
            return $"{cc}{digits}";
        }

        return digits;
    }

    private static string? TryParseMessageId(string responseBody)
    {
        try
        {
            using var doc = JsonDocument.Parse(responseBody);
            if (doc.RootElement.TryGetProperty("messages", out var messages) &&
                messages.ValueKind == JsonValueKind.Array &&
                messages.GetArrayLength() > 0 &&
                messages[0].TryGetProperty("id", out var idProp))
            {
                return idProp.GetString();
            }
        }
        catch (JsonException)
        {
            // Ignore malformed response body on 2xx
        }

        return null;
    }

    private static (int? Code, string? Message) TryParseMetaError(string responseBody)
    {
        try
        {
            using var doc = JsonDocument.Parse(responseBody);
            if (doc.RootElement.TryGetProperty("error", out var errorEl) &&
                errorEl.ValueKind == JsonValueKind.Object)
            {
                int? code = errorEl.TryGetProperty("code", out var codeProp) && codeProp.TryGetInt32(out var c)
                    ? c
                    : null;
                string? msg = errorEl.TryGetProperty("message", out var msgProp)
                    ? msgProp.GetString()
                    : null;
                return (code, msg);
            }
        }
        catch (JsonException)
        {
            // Ignore malformed error body
        }

        return (null, null);
    }
}
