using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;

namespace PgManagement.Api.Services;

public interface IWhatsAppNotificationService
{
    Task<NotificationDeliveryResult> SendTemplateMessageAsync(
        string recipientPhone,
        string templateName,
        string? languageCode = null,
        IReadOnlyList<string>? bodyParameters = null,
        string? buttonUrlParameter = null,
        CancellationToken cancellationToken = default);

    Task<NotificationDeliveryResult> SendGuestWelcomeAsync(
        string guestPhone,
        string guestFullName,
        string propertyName,
        string? roomOrBedNumber,
        string? portalTokenOrSlug = null,
        CancellationToken cancellationToken = default);

    Task<NotificationDeliveryResult> SendGuestWelcomeNotificationAsync(
        string guestPhone,
        string guestFullName,
        string propertyName,
        string? roomOrBedNumber,
        string? portalTokenOrSlug = null,
        CancellationToken cancellationToken = default);

    Task<NotificationDeliveryResult> SendRentPaymentReminderAsync(
        string guestPhone,
        string guestFullName,
        string propertyName,
        decimal dueAmount,
        string billingMonth,
        DateOnly dueDate,
        string? invoiceOrPaymentSlug = null,
        CancellationToken cancellationToken = default);

    Task<NotificationDeliveryResult> SendDocumentMessageAsync(
        string recipientPhone,
        byte[] pdfBytes,
        string fileName,
        string? caption = null,
        CancellationToken cancellationToken = default);
}

public partial class WhatsAppNotificationService : IWhatsAppNotificationService
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IOptionsMonitor<WhatsAppOptions> _optionsMonitor;
    private readonly ILogger<WhatsAppNotificationService> _logger;

    private WhatsAppOptions CurrentOptions => _optionsMonitor.CurrentValue;

    public WhatsAppNotificationService(
        IHttpClientFactory httpClientFactory,
        IOptionsMonitor<WhatsAppOptions> optionsMonitor,
        ILogger<WhatsAppNotificationService> logger)
    {
        _httpClientFactory = httpClientFactory;
        _optionsMonitor = optionsMonitor;
        _logger = logger;
    }

    private const string DefaultWelcomeTemplateName = "pg_guest_welcome_onboarding";
    private const string DefaultRentReminderTemplateName = "pg_rent_payment_reminder";
    private const string IntegrationTestTemplateName = "3p_direct_integration_test_template";
    private const string HelloWorldTemplateName = "hello_world";

    private static bool IsParameterlessTemplate(string? templateName) =>
        string.Equals(templateName, IntegrationTestTemplateName, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(templateName, HelloWorldTemplateName, StringComparison.OrdinalIgnoreCase);

    private static string ResolveLanguageForTemplate(string templateName, string? configuredLanguage)
    {
        var trimmed = configuredLanguage?.Trim();
        if (IsParameterlessTemplate(templateName))
        {
            return string.IsNullOrWhiteSpace(trimmed) || string.Equals(trimmed, "en", StringComparison.OrdinalIgnoreCase)
                ? "en_US"
                : trimmed;
        }

        return string.IsNullOrWhiteSpace(trimmed) || string.Equals(trimmed, "en_US", StringComparison.OrdinalIgnoreCase)
            ? "en"
            : trimmed;
    }

    public Task<NotificationDeliveryResult> SendGuestWelcomeNotificationAsync(
        string guestPhone,
        string guestFullName,
        string propertyName,
        string? roomOrBedNumber,
        string? portalTokenOrSlug = null,
        CancellationToken cancellationToken = default) =>
        SendGuestWelcomeAsync(
            guestPhone,
            guestFullName,
            propertyName,
            roomOrBedNumber,
            portalTokenOrSlug,
            cancellationToken);

    public Task<NotificationDeliveryResult> SendGuestWelcomeAsync(
        string guestPhone,
        string guestFullName,
        string propertyName,
        string? roomOrBedNumber,
        string? portalTokenOrSlug = null,
        CancellationToken cancellationToken = default)
    {
        var opts = CurrentOptions;
        var templateName = string.IsNullOrWhiteSpace(opts.WelcomeTemplateName)
            ? DefaultWelcomeTemplateName
            : opts.WelcomeTemplateName.Trim();

        var isParameterlessTemplate = IsParameterlessTemplate(templateName);
        var languageCode = ResolveLanguageForTemplate(templateName, opts.TemplateLanguage);

        if (isParameterlessTemplate)
        {
            return SendTemplateMessageAsync(
                guestPhone,
                templateName,
                languageCode,
                bodyParameters: null,
                buttonUrlParameter: null,
                cancellationToken);
        }

        var sanitizedGuestName = SanitizeTemplateParameter(guestFullName);
        if (string.IsNullOrWhiteSpace(sanitizedGuestName))
        {
            sanitizedGuestName = "Guest";
        }

        var sanitizedPropertyName = SanitizeTemplateParameter(propertyName);
        if (string.IsNullOrWhiteSpace(sanitizedPropertyName))
        {
            sanitizedPropertyName = "PG Property";
        }

        var sanitizedRoomOrBed = SanitizeTemplateParameter(roomOrBedNumber);
        if (string.IsNullOrWhiteSpace(sanitizedRoomOrBed))
        {
            sanitizedRoomOrBed = "Assigned Room";
        }

        var bodyParams = new[]
        {
            sanitizedGuestName,
            sanitizedPropertyName,
            sanitizedRoomOrBed
        };

        return SendTemplateMessageAsync(
            guestPhone,
            templateName,
            languageCode,
            bodyParams,
            portalTokenOrSlug,
            cancellationToken);
    }

    public Task<NotificationDeliveryResult> SendRentPaymentReminderAsync(
        string guestPhone,
        string guestFullName,
        string propertyName,
        decimal dueAmount,
        string billingMonth,
        DateOnly dueDate,
        string? invoiceOrPaymentSlug = null,
        CancellationToken cancellationToken = default)
    {
        var opts = CurrentOptions;
        var templateName = !string.IsNullOrWhiteSpace(opts.Templates?.RentPaymentReminder)
            ? opts.Templates.RentPaymentReminder.Trim()
            : !string.IsNullOrWhiteSpace(opts.RentReminderTemplateName)
                ? opts.RentReminderTemplateName.Trim()
                : DefaultRentReminderTemplateName;

        var isParameterlessTemplate = IsParameterlessTemplate(templateName);
        var languageCode = ResolveLanguageForTemplate(templateName, opts.TemplateLanguage);

        if (isParameterlessTemplate)
        {
            return SendTemplateMessageAsync(
                guestPhone,
                templateName,
                languageCode,
                bodyParameters: null,
                buttonUrlParameter: null,
                cancellationToken);
        }

        var sanitizedGuestName = SanitizeTemplateParameter(guestFullName);
        if (string.IsNullOrWhiteSpace(sanitizedGuestName)) sanitizedGuestName = "Guest";

        var sanitizedPropertyName = SanitizeTemplateParameter(propertyName);
        if (string.IsNullOrWhiteSpace(sanitizedPropertyName)) sanitizedPropertyName = "PG Property";

        var formattedAmount = FormatCleanAmount(dueAmount);
        var formattedPeriod = FormatBillingPeriod(billingMonth, dueDate);
        var formattedDueDate = dueDate.ToString("dd MMM yyyy", CultureInfo.InvariantCulture);

        var bodyParams = new[]
        {
            sanitizedGuestName,
            sanitizedPropertyName,
            formattedAmount,
            formattedPeriod,
            formattedDueDate
        };

        return SendTemplateMessageAsync(
            guestPhone,
            templateName,
            languageCode,
            bodyParams,
            invoiceOrPaymentSlug,
            cancellationToken);
    }

    public static string FormatCleanAmount(decimal amount)
    {
        var rounded = Math.Round(Math.Max(0m, amount), 2, MidpointRounding.AwayFromZero);
        return Math.Truncate(rounded) == rounded
            ? rounded.ToString("0", CultureInfo.InvariantCulture)
            : rounded.ToString("0.##", CultureInfo.InvariantCulture);
    }

    public static string FormatBillingPeriod(string? billingMonth, DateOnly dueDate)
    {
        var trimmed = SanitizeTemplateParameter(billingMonth);
        if (!string.IsNullOrWhiteSpace(trimmed) &&
            DateOnly.TryParseExact($"{trimmed}-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
        {
            return parsed.ToString("MMMM yyyy", CultureInfo.InvariantCulture);
        }

        return !string.IsNullOrWhiteSpace(trimmed)
            ? trimmed
            : dueDate.ToString("MMMM yyyy", CultureInfo.InvariantCulture);
    }

    public async Task<NotificationDeliveryResult> SendTemplateMessageAsync(
        string recipientPhone,
        string templateName,
        string? languageCode = null,
        IReadOnlyList<string>? bodyParameters = null,
        string? buttonUrlParameter = null,
        CancellationToken cancellationToken = default)
    {
        var opts = CurrentOptions;
        var normalizedPhone = NormalizePhoneNumber(recipientPhone, opts.DefaultCountryCode);
        if (string.IsNullOrWhiteSpace(normalizedPhone))
        {
            _logger.LogWarning("WhatsApp template send skipped: empty or invalid recipient phone '{RawPhone}'.", recipientPhone);
            return new NotificationDeliveryResult(
                Success: false,
                Simulated: false,
                ExternalId: null,
                ErrorMessage: "Recipient phone number is empty or invalid.",
                Provider: "MetaCloudApi");
        }

        var resolvedTemplate = string.IsNullOrWhiteSpace(templateName)
            ? (string.IsNullOrWhiteSpace(opts.WelcomeTemplateName) ? DefaultWelcomeTemplateName : opts.WelcomeTemplateName.Trim())
            : templateName.Trim();
        var resolvedLang = string.IsNullOrWhiteSpace(languageCode)
            ? ResolveLanguageForTemplate(resolvedTemplate, opts.TemplateLanguage)
            : languageCode.Trim();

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
                    "[WhatsApp Template Simulated - {Reason}] To={Phone} Template={Template} Lang={Lang}",
                    reason,
                    normalizedPhone,
                    resolvedTemplate,
                    resolvedLang);

                return new NotificationDeliveryResult(
                    Success: true,
                    Simulated: true,
                    ExternalId: $"wa_sim_{Guid.NewGuid():N}"[..20],
                    ErrorMessage: null,
                    HttpStatusCode: 200,
                    NormalizedPhone: normalizedPhone,
                    Provider: "MetaCloudApi");
            }

            _logger.LogError(
                "WhatsApp template send failed ({Reason}) To={Phone} Template={Template}",
                reason,
                normalizedPhone,
                resolvedTemplate);

            return new NotificationDeliveryResult(
                Success: false,
                Simulated: false,
                ExternalId: null,
                ErrorMessage: $"Meta WhatsApp Cloud API is disabled or missing credentials ({reason}).",
                NormalizedPhone: normalizedPhone,
                Provider: "MetaCloudApi");
        }

        var payload = BuildTemplatePayload(
            normalizedPhone,
            resolvedTemplate,
            resolvedLang,
            bodyParameters,
            buttonUrlParameter);

        var apiVersion = string.IsNullOrWhiteSpace(opts.ApiVersion) ? "v21.0" : opts.ApiVersion.Trim();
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
                    "Meta WhatsApp template API error To={Phone} Template={Template} HttpStatus={StatusCode} MetaCode={MetaCode} Response={Response}",
                    normalizedPhone,
                    resolvedTemplate,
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
                    NormalizedPhone: normalizedPhone,
                    Provider: "MetaCloudApi",
                    ResponseBody: responseBody);
            }

            var messageId = TryParseMessageId(responseBody);
            _logger.LogInformation(
                "Meta WhatsApp template sent To={Phone} Template={Template} HttpStatus={StatusCode} Wamid={Wamid}",
                normalizedPhone,
                resolvedTemplate,
                statusCode,
                messageId ?? "(none)");

            return new NotificationDeliveryResult(
                Success: true,
                Simulated: false,
                ExternalId: messageId,
                ErrorMessage: null,
                HttpStatusCode: statusCode,
                NormalizedPhone: normalizedPhone,
                Provider: "MetaCloudApi",
                ResponseBody: responseBody);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Meta WhatsApp template request failed To={Phone} Template={Template}.",
                normalizedPhone,
                resolvedTemplate);

            return new NotificationDeliveryResult(
                Success: false,
                Simulated: false,
                ExternalId: null,
                ErrorMessage: ex.Message,
                NormalizedPhone: normalizedPhone,
                Provider: "MetaCloudApi");
        }
    }

    public static Dictionary<string, object> BuildTemplatePayload(
        string normalizedPhone,
        string templateName,
        string languageCode,
        IReadOnlyList<string>? bodyParameters = null,
        string? buttonUrlParameter = null)
    {
        var isParameterlessTemplate = IsParameterlessTemplate(templateName);

        var components = new List<object>();

        if (!isParameterlessTemplate)
        {
            if (bodyParameters is { Count: > 0 })
            {
                components.Add(new
                {
                    type = "body",
                    parameters = bodyParameters
                        .Select(p => new
                        {
                            type = "text",
                            text = SanitizeTemplateParameter(p)
                        })
                        .ToArray()
                });
            }

            var sanitizedButtonParam = SanitizeTemplateParameter(buttonUrlParameter);
            if (!string.IsNullOrWhiteSpace(sanitizedButtonParam))
            {
                components.Add(new
                {
                    type = "button",
                    sub_type = "url",
                    index = "0",
                    parameters = new[]
                    {
                        new
                        {
                            type = "text",
                            text = sanitizedButtonParam
                        }
                    }
                });
            }
        }

        var templateObj = new Dictionary<string, object>
        {
            ["name"] = templateName,
            ["language"] = new { code = languageCode }
        };

        if (components.Count > 0)
        {
            templateObj["components"] = components;
        }

        return new Dictionary<string, object>
        {
            ["messaging_product"] = "whatsapp",
            ["to"] = normalizedPhone,
            ["type"] = "template",
            ["template"] = templateObj
        };
    }

    public async Task<NotificationDeliveryResult> SendDocumentMessageAsync(
        string recipientPhone,
        byte[] pdfBytes,
        string fileName,
        string? caption = null,
        CancellationToken cancellationToken = default)
    {
        var opts = CurrentOptions;
        var normalizedPhone = NormalizePhoneNumber(recipientPhone, opts.DefaultCountryCode);
        if (string.IsNullOrWhiteSpace(normalizedPhone))
        {
            return new NotificationDeliveryResult(false, false, null, "Recipient phone number is invalid.", NormalizedPhone: recipientPhone, Provider: "MetaCloudApi");
        }

        if (string.IsNullOrWhiteSpace(opts.PhoneNumberId) || string.IsNullOrWhiteSpace(opts.AccessToken))
        {
            return new NotificationDeliveryResult(false, opts.SimulateWhenDisabled, null, "Meta WhatsApp PhoneNumberId or AccessToken is not configured.", NormalizedPhone: normalizedPhone, Provider: "MetaCloudApi");
        }

        var apiVersion = string.IsNullOrWhiteSpace(opts.ApiVersion) ? "v21.0" : opts.ApiVersion.Trim();
        var client = _httpClientFactory.CreateClient("MetaWhatsApp");

        try
        {
            // 1. Upload PDF bytes to Meta Media API
            var mediaUrl = $"https://graph.facebook.com/{apiVersion}/{opts.PhoneNumberId.Trim()}/media";
            using var mediaForm = new MultipartFormDataContent();
            mediaForm.Add(new StringContent("whatsapp"), "messaging_product");
            mediaForm.Add(new StringContent("application/pdf"), "type");
            var fileContent = new ByteArrayContent(pdfBytes);
            fileContent.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
            mediaForm.Add(fileContent, "file", fileName);

            using var mediaReq = new HttpRequestMessage(HttpMethod.Post, mediaUrl) { Content = mediaForm };
            mediaReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", opts.AccessToken.Trim());

            using var mediaResp = await client.SendAsync(mediaReq, cancellationToken);
            var mediaBody = await mediaResp.Content.ReadAsStringAsync(cancellationToken);

            if (!mediaResp.IsSuccessStatusCode)
            {
                var (mCode, mMsg) = TryParseMetaError(mediaBody);
                _logger.LogWarning("Meta WhatsApp media upload failed ({StatusCode}): {Body}", (int)mediaResp.StatusCode, mediaBody);
                return new NotificationDeliveryResult(false, false, null, mMsg ?? mediaBody, (int)mediaResp.StatusCode, mCode, NormalizedPhone: normalizedPhone, Provider: "MetaCloudApi", ResponseBody: mediaBody);
            }

            string? mediaId = null;
            using (var mediaDoc = JsonDocument.Parse(mediaBody))
            {
                if (mediaDoc.RootElement.TryGetProperty("id", out var idProp))
                {
                    mediaId = idProp.GetString();
                }
            }

            if (string.IsNullOrWhiteSpace(mediaId))
            {
                return new NotificationDeliveryResult(false, false, null, "Meta media upload did not return a media id.", (int)mediaResp.StatusCode, NormalizedPhone: normalizedPhone, Provider: "MetaCloudApi", ResponseBody: mediaBody);
            }

            // 2. Send WhatsApp document message referencing the uploaded media_id
            var msgUrl = $"https://graph.facebook.com/{apiVersion}/{opts.PhoneNumberId.Trim()}/messages";
            var payload = new
            {
                messaging_product = "whatsapp",
                to = normalizedPhone,
                type = "document",
                document = new
                {
                    id = mediaId,
                    filename = fileName,
                    caption = SanitizeTemplateParameter(caption)
                }
            };

            using var msgReq = new HttpRequestMessage(HttpMethod.Post, msgUrl)
            {
                Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
            };
            msgReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", opts.AccessToken.Trim());

            using var msgResp = await client.SendAsync(msgReq, cancellationToken);
            var msgBody = await msgResp.Content.ReadAsStringAsync(cancellationToken);

            if (!msgResp.IsSuccessStatusCode)
            {
                var (errCode, errMsg) = TryParseMetaError(msgBody);
                _logger.LogWarning("Meta WhatsApp document send failed ({StatusCode}): {Body}", (int)msgResp.StatusCode, msgBody);
                return new NotificationDeliveryResult(false, false, null, errMsg ?? msgBody, (int)msgResp.StatusCode, errCode, NormalizedPhone: normalizedPhone, Provider: "MetaCloudApi", ResponseBody: msgBody);
            }

            var messageId = TryParseMessageId(msgBody);
            _logger.LogInformation("Meta WhatsApp receipt PDF sent to {Phone} (mediaId={MediaId}, msgId={MessageId})", normalizedPhone, mediaId, messageId);
            return new NotificationDeliveryResult(true, false, messageId, null, (int)msgResp.StatusCode, NormalizedPhone: normalizedPhone, Provider: "MetaCloudApi", ResponseBody: msgBody);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Exception sending Meta WhatsApp document to {Phone}", normalizedPhone);
            return new NotificationDeliveryResult(false, false, null, ex.Message, NormalizedPhone: normalizedPhone, Provider: "MetaCloudApi");
        }
    }

    public static string NormalizePhoneNumber(string? phone, string defaultCountryCode = "91") =>
        WhatsAppLinkHelper.NormalizePhoneNumber(phone, defaultCountryCode);

    public static string SanitizeTemplateParameter(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        // Meta Cloud API rejects template text parameters containing \r, \n, \t, or >4 consecutive spaces.
        var cleaned = value
            .Replace("\r", string.Empty, StringComparison.Ordinal)
            .Replace("\n", string.Empty, StringComparison.Ordinal)
            .Replace("\t", string.Empty, StringComparison.Ordinal)
            .Trim();

        return ConsecutiveSpacesRegex().Replace(cleaned, "   ");
    }

    [GeneratedRegex(" {4,}")]
    private static partial Regex ConsecutiveSpacesRegex();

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
