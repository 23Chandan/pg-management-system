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

    Task<NotificationDeliveryResult> SendExclusivePaymentRequestAsync(
        Domain.Entities.PgProperty property,
        Domain.Entities.PropertyPaymentSettings? settings,
        string guestPhone,
        string guestName,
        string roomBedLabel,
        decimal amount,
        string? cashfreePaymentLink,
        string? publicBaseUrl = null,
        CancellationToken cancellationToken = default,
        bool forceDirectUpi = false);

    Task<(byte[] Bytes, string ContentType)?> DownloadMediaAsync(
        string mediaId,
        CancellationToken cancellationToken = default);

    Task<NotificationDeliveryResult> SendOverduePaymentReminderAsync(
        Domain.Entities.PgProperty property,
        Domain.Entities.PropertyPaymentSettings? settings,
        string guestPhone,
        string guestFullName,
        string roomBedLabel,
        DateOnly dueDate,
        decimal baseDuesExcludingLateFee,
        decimal lateFee,
        decimal totalPayable,
        string? cashfreePaymentLink,
        string? publicBaseUrl = null,
        CancellationToken cancellationToken = default);

    Task<NotificationDeliveryResult> SendPaymentReceiptPdfTemplateAsync(
        string guestPhone,
        string guestName,
        string propertyName,
        string roomBedLabel,
        string invoiceNo,
        decimal amountPaid,
        DateTime paidDateUtc,
        string receiptPdfUrl,
        DateOnly? nextDueDate = null,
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

    public Task<NotificationDeliveryResult> SendTemplateMessageAsync(
        string recipientPhone,
        string templateName,
        string? languageCode = null,
        IReadOnlyList<string>? bodyParameters = null,
        string? buttonUrlParameter = null,
        CancellationToken cancellationToken = default) =>
        SendTemplateMessageInternalAsync(
            recipientPhone,
            templateName,
            languageCode,
            bodyParameters,
            buttonUrlParameter,
            headerImageUrl: null,
            cancellationToken);

    private Task<NotificationDeliveryResult> SendTemplateMessageInternalAsync(
        string recipientPhone,
        string templateName,
        string? languageCode = null,
        IReadOnlyList<string>? bodyParameters = null,
        string? buttonUrlParameter = null,
        string? headerImageUrl = null,
        CancellationToken cancellationToken = default) =>
        SendTemplateMessageInternalAsync(
            recipientPhone,
            templateName,
            languageCode,
            bodyParameters,
            buttonUrlParameter,
            headerImageUrl,
            headerMediaId: null,
            cancellationToken);

    private async Task<NotificationDeliveryResult> SendTemplateMessageInternalAsync(
        string recipientPhone,
        string templateName,
        string? languageCode = null,
        IReadOnlyList<string>? bodyParameters = null,
        string? buttonUrlParameter = null,
        string? headerImageUrl = null,
        string? headerMediaId = null,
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
            buttonUrlParameter,
            headerImageUrl,
            headerMediaId);

        var apiVersion = string.IsNullOrWhiteSpace(opts.ApiVersion) ? "v21.0" : opts.ApiVersion.Trim();
        var phoneNumberId = opts.PhoneNumberId.Trim();
        var accessToken = opts.AccessToken.Trim();
        var endpoint = $"https://graph.facebook.com/{apiVersion}/{phoneNumberId}/messages";

        try
        {
            var payloadJson = JsonSerializer.Serialize(payload);
            _logger.LogInformation(
                "[Meta WhatsApp Template Request] To={Phone} Template={Template} Lang={Lang} Payload={Payload}",
                normalizedPhone,
                resolvedTemplate,
                resolvedLang,
                payloadJson);

            var client = _httpClientFactory.CreateClient("MetaWhatsApp");
            using var request = new HttpRequestMessage(HttpMethod.Post, endpoint);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            request.Content = new StringContent(
                payloadJson,
                Encoding.UTF8,
                "application/json");

            using var response = await client.SendAsync(request, cancellationToken);
            var statusCode = (int)response.StatusCode;
            var responseBody = await response.Content.ReadAsStringAsync(cancellationToken);

            _logger.LogInformation(
                "[Meta WhatsApp Template Response] To={Phone} Template={Template} HttpStatus={StatusCode} Body={Body}",
                normalizedPhone,
                resolvedTemplate,
                statusCode,
                responseBody);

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
        string? buttonUrlParameter = null,
        string? headerImageUrl = null,
        string? headerMediaId = null)
    {
        var isParameterlessTemplate = IsParameterlessTemplate(templateName);

        var components = new List<object>();

        if (!isParameterlessTemplate)
        {
            if (!string.IsNullOrWhiteSpace(headerMediaId))
            {
                components.Add(new
                {
                    type = "header",
                    parameters = new[]
                    {
                        new
                        {
                            type = "image",
                            image = new { id = headerMediaId.Trim() }
                        }
                    }
                });
            }
            else if (!string.IsNullOrWhiteSpace(headerImageUrl))
            {
                components.Add(new
                {
                    type = "header",
                    parameters = new[]
                    {
                        new
                        {
                            type = "image",
                            image = new { link = headerImageUrl.Trim() }
                        }
                    }
                });
            }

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
            _logger.LogInformation(
                "[Meta WhatsApp Media Upload] To={Phone} File={FileName} Bytes={ByteCount} HttpStatus={StatusCode} Body={Body}",
                normalizedPhone,
                fileName,
                pdfBytes.Length,
                (int)mediaResp.StatusCode,
                mediaBody);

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

            var msgPayloadJson = JsonSerializer.Serialize(payload);
            _logger.LogInformation(
                "[Meta WhatsApp Document Request] To={Phone} Payload={Payload}",
                normalizedPhone,
                msgPayloadJson);

            using var msgReq = new HttpRequestMessage(HttpMethod.Post, msgUrl)
            {
                Content = new StringContent(msgPayloadJson, Encoding.UTF8, "application/json")
            };
            msgReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", opts.AccessToken.Trim());

            using var msgResp = await client.SendAsync(msgReq, cancellationToken);
            var msgBody = await msgResp.Content.ReadAsStringAsync(cancellationToken);
            _logger.LogInformation(
                "[Meta WhatsApp Document Response] To={Phone} HttpStatus={StatusCode} Body={Body}",
                normalizedPhone,
                (int)msgResp.StatusCode,
                msgBody);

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

    public async Task<NotificationDeliveryResult> SendExclusivePaymentRequestAsync(
        Domain.Entities.PgProperty property,
        Domain.Entities.PropertyPaymentSettings? settings,
        string guestPhone,
        string guestName,
        string roomBedLabel,
        decimal amount,
        string? cashfreePaymentLink,
        string? publicBaseUrl = null,
        CancellationToken cancellationToken = default,
        bool forceDirectUpi = false)
    {
        var opts = CurrentOptions;
        var normalizedPhone = NormalizePhoneNumber(guestPhone, opts.DefaultCountryCode);
        if (string.IsNullOrWhiteSpace(normalizedPhone))
        {
            return new NotificationDeliveryResult(false, false, null, "Recipient phone number is empty or invalid.");
        }

        var safeGuest = string.IsNullOrWhiteSpace(guestName) ? "Guest" : guestName.Trim();
        var safeProp = string.IsNullOrWhiteSpace(property.Name) ? "PG Property" : property.Name.Trim();
        var safeRoomBed = string.IsNullOrWhiteSpace(roomBedLabel) ? "Assigned Bed" : roomBedLabel.Trim();
        var formattedAmount = $"{amount:N2}";

        var policyLabel = settings?.DepositRefundPolicy switch
        {
            "NonRefundable" => "Non-Refundable",
            "PartiallyRefundable" => "Partially Refundable",
            _ => "Refundable"
        };
        var policyText = !string.IsNullOrWhiteSpace(settings?.DepositPolicyNote)
            ? $"{policyLabel}: {settings.DepositPolicyNote.Trim()}"
            : $"{policyLabel}";

        var useCashfree = !forceDirectUpi && (settings?.EnableCashfree ?? true);
        string waMessage;
        string templateName;
        IReadOnlyList<string> bodyParams;
        string? headerImageUrl = null;
        string? headerMediaId = null;

        if (useCashfree)
        {
            // Exclusive Cashfree routing: ONLY Cashfree link, NO QR / UPI ID / screenshot instructions.
            templateName = string.IsNullOrWhiteSpace(opts.Templates?.GatewayPaymentLink)
                ? "pg_gateway_payment_link"
                : opts.Templates.GatewayPaymentLink.Trim();
            var link = string.IsNullOrWhiteSpace(cashfreePaymentLink) ? "-" : cashfreePaymentLink.Trim();
            bodyParams = new[] { safeGuest, safeProp, safeRoomBed, formattedAmount, policyText, link };
            waMessage =
                $"Hello {safeGuest}, please complete your payment of {formattedAmount} for {safeProp} ({safeRoomBed}).\n" +
                $"Deposit Policy: {policyText}\n" +
                $"Pay securely via Cashfree here: {link}";
        }
        else
        {
            // Exclusive Direct UPI routing: ONLY UPI QR + UPI ID + UPI Mobile + Exact Banking Name + screenshot verification request.
            templateName = string.IsNullOrWhiteSpace(opts.Templates?.UpiQrVerification)
                ? "pg_upi_qr_verification_request"
                : opts.Templates.UpiQrVerification.Trim();
            var upiId = string.IsNullOrWhiteSpace(settings?.UpiId) ? "-" : settings.UpiId.Trim();
            var upiMob = string.IsNullOrWhiteSpace(settings?.UpiMobileNumber) ? "-" : settings.UpiMobileNumber.Trim();
            var bankName = string.IsNullOrWhiteSpace(settings?.BankAccountHolderName) ? safeProp : settings.BankAccountHolderName.Trim();

            if (settings?.UpiQrImageData is { Length: > 0 } && opts.Enabled && !opts.IsWaLinkProvider && !string.IsNullOrWhiteSpace(opts.AccessToken))
            {
                var ext = (settings.UpiQrContentType ?? "image/png").Contains("jpeg", StringComparison.OrdinalIgnoreCase) ? "jpg" : "png";
                headerMediaId = await UploadMediaAsync(settings.UpiQrImageData, settings.UpiQrContentType ?? "image/png", $"upi-qr-{property.Id}.{ext}", cancellationToken);
            }

            if (headerMediaId is null && !string.IsNullOrWhiteSpace(settings?.UpiQrImageUrl))
            {
                var qrPath = settings.UpiQrImageUrl.Trim();
                headerImageUrl = qrPath.StartsWith("http", StringComparison.OrdinalIgnoreCase)
                    ? qrPath
                    : (!string.IsNullOrWhiteSpace(publicBaseUrl) ? $"{publicBaseUrl.TrimEnd('/')}{qrPath}" : null);
            }

            bodyParams = new[] { safeGuest, safeProp, safeRoomBed, formattedAmount, policyText, upiId, upiMob, bankName };
            waMessage =
                $"Hello {safeGuest}, please pay {formattedAmount} for {safeProp} ({safeRoomBed}) via Direct UPI.\n" +
                $"Deposit Policy: {policyText}\n" +
                $"UPI ID: {upiId}\n" +
                $"UPI Mobile: {upiMob}\n" +
                $"Exact Banking Name: {bankName}\n" +
                (headerImageUrl is not null ? $"QR Code: {headerImageUrl}\n" : string.Empty) +
                "Please verify the exact banking name before paying and reply with the payment screenshot in this same WhatsApp chat.";
        }

        var shareUrl = WhatsAppLinkHelper.BuildWhatsAppLink(normalizedPhone, waMessage, opts.DefaultCountryCode);

        if (opts.IsWaLinkProvider || !opts.Enabled || string.IsNullOrWhiteSpace(opts.AccessToken))
        {
            _logger.LogInformation(
                "[WhatsApp Exclusive Routing - WaLink] Mode={Mode} Template={Template} To={Phone}",
                useCashfree ? "Cashfree" : "DirectUpi",
                templateName,
                normalizedPhone);

            return new NotificationDeliveryResult(
                Success: true,
                Simulated: false,
                ExternalId: $"walink_{Guid.NewGuid():N}"[..20],
                ErrorMessage: null,
                HttpStatusCode: 200,
                NormalizedPhone: normalizedPhone,
                WhatsAppShareUrl: shareUrl,
                Provider: "WaLink");
        }

        if (!useCashfree && (headerMediaId is not null || headerImageUrl is not null))
        {
            var upiId = string.IsNullOrWhiteSpace(settings?.UpiId) ? "-" : settings.UpiId.Trim();
            var upiMob = string.IsNullOrWhiteSpace(settings?.UpiMobileNumber) ? "-" : settings.UpiMobileNumber.Trim();
            var bankName = string.IsNullOrWhiteSpace(settings?.BankAccountHolderName) ? safeProp : settings.BankAccountHolderName.Trim();

            var singleImageCaption =
                $"Hello {safeGuest},\n\n" +
                $"Please complete your payment for {safeProp} ({safeRoomBed}).\n" +
                $"• Amount Due: ₹{formattedAmount}\n" +
                $"• Deposit Policy: {policyText}\n\n" +
                "Pay via Direct UPI (Zero Fee):\n" +
                $"• UPI ID: {upiId}\n" +
                $"• UPI Number: {upiMob}\n" +
                $"• Exact Banking Name: {bankName}\n\n" +
                "Please reply with your payment screenshot in this same WhatsApp chat. Once verified by the PG owner/manager, your stay will be activated and your official PDF receipt will be sent here automatically.";

            var imgResult = await TrySendFollowUpImageMessageAsync(
                normalizedPhone,
                headerMediaId,
                headerImageUrl,
                singleImageCaption,
                cancellationToken);

            if (imgResult is not null && imgResult.Success)
            {
                return imgResult with { WhatsAppShareUrl = shareUrl };
            }
        }

        var result = await SendTemplateMessageInternalAsync(
            normalizedPhone,
            templateName,
            ResolveLanguageForTemplate(templateName, opts.TemplateLanguage),
            bodyParams,
            buttonUrlParameter: null,
            headerImageUrl: null,
            headerMediaId: null,
            cancellationToken);

        return result with { WhatsAppShareUrl = shareUrl };
    }

    private async Task<NotificationDeliveryResult?> TrySendFollowUpImageMessageAsync(
        string normalizedPhone,
        string? mediaId,
        string? imageUrl,
        string caption,
        CancellationToken cancellationToken)
    {
        var opts = CurrentOptions;
        if (!opts.Enabled || string.IsNullOrWhiteSpace(opts.PhoneNumberId) || string.IsNullOrWhiteSpace(opts.AccessToken))
            return null;

        try
        {
            var apiVersion = string.IsNullOrWhiteSpace(opts.ApiVersion) ? "v21.0" : opts.ApiVersion.Trim();
            var url = $"https://graph.facebook.com/{apiVersion}/{opts.PhoneNumberId.Trim()}/messages";
            var cleanCaption = caption.Trim();
            if (cleanCaption.Length > 1024) cleanCaption = cleanCaption[..1024];
            object imageObj = !string.IsNullOrWhiteSpace(mediaId)
                ? new { id = mediaId, caption = cleanCaption }
                : new { link = imageUrl!, caption = cleanCaption };

            var payload = new
            {
                messaging_product = "whatsapp",
                to = normalizedPhone,
                type = "image",
                image = imageObj
            };

            var client = _httpClientFactory.CreateClient("MetaWhatsApp");
            using var req = new HttpRequestMessage(HttpMethod.Post, url)
            {
                Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
            };
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", opts.AccessToken.Trim());

            using var resp = await client.SendAsync(req, cancellationToken);
            var respBody = await resp.Content.ReadAsStringAsync(cancellationToken);
            if (!resp.IsSuccessStatusCode)
            {
                _logger.LogWarning(
                    "[WhatsApp QR Image] QR image message returned {Status} for {Phone} (falling back to template): {Body}",
                    (int)resp.StatusCode,
                    normalizedPhone,
                    respBody);
                return null;
            }

            string? msgId = null;
            try
            {
                using var doc = JsonDocument.Parse(respBody);
                if (doc.RootElement.TryGetProperty("messages", out var msgs) && msgs.ValueKind == JsonValueKind.Array && msgs.GetArrayLength() > 0)
                {
                    msgId = msgs[0].GetProperty("id").GetString();
                }
            }
            catch { /* ignore */ }

            return new NotificationDeliveryResult(
                Success: true,
                Simulated: false,
                ExternalId: msgId,
                ErrorMessage: null,
                HttpStatusCode: (int)resp.StatusCode,
                NormalizedPhone: normalizedPhone,
                Provider: "MetaCloudApi");
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "[WhatsApp QR Image] Non-blocking failure sending QR image to {Phone}.", normalizedPhone);
            return null;
        }
    }

    public async Task<(byte[] Bytes, string ContentType)?> DownloadMediaAsync(
        string mediaId,
        CancellationToken cancellationToken = default)
    {
        var opts = CurrentOptions;
        if (string.IsNullOrWhiteSpace(mediaId) || string.IsNullOrWhiteSpace(opts.AccessToken))
        {
            _logger.LogWarning(
                "[WhatsApp Media] Cannot download media {MediaId}: AccessTokenConfigured={HasToken}",
                mediaId,
                !string.IsNullOrWhiteSpace(opts.AccessToken));
            return null;
        }

        var apiVersion = string.IsNullOrWhiteSpace(opts.ApiVersion) ? "v21.0" : opts.ApiVersion.Trim();
        var accessToken = opts.AccessToken.Trim();
        var client = _httpClientFactory.CreateClient("MetaWhatsApp");

        using var metaReq = new HttpRequestMessage(HttpMethod.Get, $"https://graph.facebook.com/{apiVersion}/{mediaId.Trim()}");
        metaReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var metaResp = await client.SendAsync(metaReq, cancellationToken);
        if (!metaResp.IsSuccessStatusCode)
        {
            var errBody = await metaResp.Content.ReadAsStringAsync(cancellationToken);
            _logger.LogWarning(
                "[WhatsApp Media] Failed to resolve Meta media URL for {MediaId}: Status={Status} Body={Body}",
                mediaId,
                (int)metaResp.StatusCode,
                errBody);
            return null;
        }

        var metaJson = await metaResp.Content.ReadAsStringAsync(cancellationToken);
        string? downloadUrl = null;
        string contentType = "image/jpeg";
        using (var doc = JsonDocument.Parse(metaJson))
        {
            if (doc.RootElement.TryGetProperty("url", out var urlProp))
            {
                downloadUrl = urlProp.GetString();
            }
            if (doc.RootElement.TryGetProperty("mime_type", out var mimeProp) && !string.IsNullOrWhiteSpace(mimeProp.GetString()))
            {
                contentType = mimeProp.GetString()!;
            }
        }

        if (string.IsNullOrWhiteSpace(downloadUrl))
        {
            return null;
        }

        using var fileReq = new HttpRequestMessage(HttpMethod.Get, downloadUrl);
        fileReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var fileResp = await client.SendAsync(fileReq, cancellationToken);
        if (!fileResp.IsSuccessStatusCode)
        {
            _logger.LogWarning("Failed to download Meta media bytes from {Url}: {Status}", downloadUrl, (int)fileResp.StatusCode);
            return null;
        }

        var bytes = await fileResp.Content.ReadAsByteArrayAsync(cancellationToken);
        var respMime = fileResp.Content.Headers.ContentType?.MediaType;
        if (!string.IsNullOrWhiteSpace(respMime))
        {
            contentType = respMime;
        }

        return (bytes, contentType);
    }

    public async Task<NotificationDeliveryResult> SendOverduePaymentReminderAsync(
        Domain.Entities.PgProperty property,
        Domain.Entities.PropertyPaymentSettings? settings,
        string guestPhone,
        string guestFullName,
        string roomBedLabel,
        DateOnly dueDate,
        decimal baseDuesExcludingLateFee,
        decimal lateFee,
        decimal totalPayable,
        string? cashfreePaymentLink,
        string? publicBaseUrl = null,
        CancellationToken cancellationToken = default)
    {
        var opts = CurrentOptions;
        var normalizedPhone = NormalizePhoneNumber(guestPhone, opts.DefaultCountryCode);
        if (string.IsNullOrWhiteSpace(normalizedPhone))
        {
            return new NotificationDeliveryResult(false, false, null, "Recipient phone number is empty or invalid.");
        }

        var safeGuest = string.IsNullOrWhiteSpace(guestFullName) ? "Guest" : guestFullName.Trim();
        var safeProp = string.IsNullOrWhiteSpace(property.Name) ? "PG Property" : property.Name.Trim();
        var safeRoomBed = string.IsNullOrWhiteSpace(roomBedLabel) ? "Assigned Bed" : roomBedLabel.Trim();
        var dueDateStr = dueDate.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        var baseDuesStr = $"₹{baseDuesExcludingLateFee:0.00}";
        var lateFeeStr = lateFee > 0m ? $"₹{lateFee:0.00} (Applied)" : "₹0.00 (Not Applied)";
        var totalPayableStr = $"₹{totalPayable:0.00}";

        var useCashfree = settings?.EnableCashfree ?? true;
        string param8;
        string param9;
        string? headerImageUrl = null;
        string? headerMediaId = null;

        if (useCashfree)
        {
            var link = string.IsNullOrWhiteSpace(cashfreePaymentLink) ? "-" : cashfreePaymentLink.Trim();
            param8 = $"Pay securely online: {link}";
            param9 = "Please complete payment via the secure link above.";
        }
        else
        {
            var upiId = string.IsNullOrWhiteSpace(settings?.UpiId) ? "-" : settings.UpiId.Trim();
            var upiMob = string.IsNullOrWhiteSpace(settings?.UpiMobileNumber) ? "-" : settings.UpiMobileNumber.Trim();
            var bankName = string.IsNullOrWhiteSpace(settings?.BankAccountHolderName) ? safeProp : settings.BankAccountHolderName.Trim();

            if (settings?.UpiQrImageData is { Length: > 0 } && opts.Enabled && !opts.IsWaLinkProvider && !string.IsNullOrWhiteSpace(opts.AccessToken))
            {
                var ext = (settings.UpiQrContentType ?? "image/png").Contains("jpeg", StringComparison.OrdinalIgnoreCase) ? "jpg" : "png";
                headerMediaId = await UploadMediaAsync(settings.UpiQrImageData, settings.UpiQrContentType ?? "image/png", $"upi-qr-{property.Id}.{ext}", cancellationToken);
            }

            if (headerMediaId is null && !string.IsNullOrWhiteSpace(settings?.UpiQrImageUrl))
            {
                var qrPath = settings.UpiQrImageUrl.Trim();
                headerImageUrl = qrPath.StartsWith("http", StringComparison.OrdinalIgnoreCase)
                    ? qrPath
                    : (!string.IsNullOrWhiteSpace(publicBaseUrl) ? $"{publicBaseUrl.TrimEnd('/')}{qrPath}" : null);
            }

            param8 = $"UPI ID: {upiId} | Number: {upiMob} | Exact Banking Name: {bankName}";
            param9 = "Verify the exact banking name before paying and reply with the payment screenshot in this same WhatsApp chat for verification.";
        }

        var waFallbackMsg =
            $"Hello {safeGuest}, your rent payment for {safeProp} ({safeRoomBed}) due on {dueDateStr} is overdue.\n" +
            $"Base Dues: {baseDuesStr}\n" +
            $"Late Fee: {lateFeeStr}\n" +
            $"Total Payable: {totalPayableStr}\n" +
            (headerImageUrl is not null ? $"QR Code: {headerImageUrl}\n" : string.Empty) +
            $"{param8}\n{param9}";

        var shareUrl = WhatsAppLinkHelper.BuildWhatsAppLink(normalizedPhone, waFallbackMsg, opts.DefaultCountryCode);
        var templateName = string.IsNullOrWhiteSpace(opts.Templates?.OverduePaymentReminder)
            ? "pg_overdue_payment_reminder"
            : opts.Templates.OverduePaymentReminder.Trim();

        if (opts.IsWaLinkProvider || !opts.Enabled || string.IsNullOrWhiteSpace(opts.AccessToken))
        {
            _logger.LogInformation(
                "[WhatsApp Overdue Reminder - WaLink] Mode={Mode} Template={Template} To={Phone} ShareUrl={ShareUrl}",
                useCashfree ? "Cashfree" : "DirectUpi",
                templateName,
                normalizedPhone,
                shareUrl);

            return new NotificationDeliveryResult(
                Success: true,
                Simulated: false,
                ExternalId: $"walink_{Guid.NewGuid():N}"[..20],
                ErrorMessage: null,
                HttpStatusCode: 200,
                NormalizedPhone: normalizedPhone,
                WhatsAppShareUrl: shareUrl,
                Provider: "WaLink");
        }

        var bodyParams = new[]
        {
            safeGuest,
            safeProp,
            safeRoomBed,
            dueDateStr,
            baseDuesStr,
            lateFeeStr,
            totalPayableStr,
            param8,
            param9
        };

        var result = await SendTemplateMessageInternalAsync(
            normalizedPhone,
            templateName,
            ResolveLanguageForTemplate(templateName, opts.TemplateLanguage),
            bodyParams,
            buttonUrlParameter: null,
            headerImageUrl: headerImageUrl,
            headerMediaId: headerMediaId,
            cancellationToken);

        if (!result.Success)
        {
            _logger.LogWarning(
                "Meta Overdue Reminder failed for {Phone}. Fallback wa.me link: {ShareUrl}",
                normalizedPhone,
                shareUrl);
        }

        return result with { WhatsAppShareUrl = shareUrl };
    }

    private async Task<string?> UploadMediaAsync(
        byte[] mediaBytes,
        string contentType,
        string fileName,
        CancellationToken cancellationToken)
    {
        var opts = CurrentOptions;
        if (mediaBytes.Length == 0 || string.IsNullOrWhiteSpace(opts.PhoneNumberId) || string.IsNullOrWhiteSpace(opts.AccessToken))
        {
            return null;
        }

        try
        {
            var apiVersion = string.IsNullOrWhiteSpace(opts.ApiVersion) ? "v21.0" : opts.ApiVersion.Trim();
            var url = $"https://graph.facebook.com/{apiVersion}/{opts.PhoneNumberId.Trim()}/media";
            var client = _httpClientFactory.CreateClient("MetaWhatsApp");

            using var form = new MultipartFormDataContent();
            form.Add(new StringContent("whatsapp"), "messaging_product");
            var fileContent = new ByteArrayContent(mediaBytes);
            fileContent.Headers.ContentType = new MediaTypeHeaderValue(contentType);
            form.Add(fileContent, "file", fileName);

            using var req = new HttpRequestMessage(HttpMethod.Post, url) { Content = form };
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", opts.AccessToken.Trim());
            using var resp = await client.SendAsync(req, cancellationToken);
            if (!resp.IsSuccessStatusCode)
            {
                _logger.LogWarning("Meta Media API upload failed ({Status})", (int)resp.StatusCode);
                return null;
            }

            var json = await resp.Content.ReadAsStringAsync(cancellationToken);
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.TryGetProperty("id", out var idProp) ? idProp.GetString() : null;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Meta Media API upload threw an exception.");
            return null;
        }
    }

    public async Task<NotificationDeliveryResult> SendPaymentReceiptPdfTemplateAsync(
        string guestPhone,
        string guestName,
        string propertyName,
        string roomBedLabel,
        string invoiceNo,
        decimal amountPaid,
        DateTime paidDateUtc,
        string receiptPdfUrl,
        DateOnly? nextDueDate = null,
        CancellationToken cancellationToken = default)
    {
        var opts = CurrentOptions;
        var templateName = string.IsNullOrWhiteSpace(opts.Templates?.PaymentReceiptPdf)
            ? "pg_payment_receipt_pdf"
            : opts.Templates.PaymentReceiptPdf.Trim();
        var paidDateStr = paidDateUtc.AddMinutes(330).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        var amountStr = $"{amountPaid:N2}";

        var bodyParams = new[]
        {
            string.IsNullOrWhiteSpace(guestName) ? "Guest" : guestName.Trim(),
            string.IsNullOrWhiteSpace(propertyName) ? "Paying Guest" : propertyName.Trim(),
            string.IsNullOrWhiteSpace(roomBedLabel) ? "Assigned Bed" : roomBedLabel.Trim(),
            invoiceNo,
            amountStr,
            paidDateStr,
            receiptPdfUrl
        };

        return await SendTemplateMessageInternalAsync(
            guestPhone,
            templateName,
            ResolveLanguageForTemplate(templateName, opts.TemplateLanguage),
            bodyParams,
            buttonUrlParameter: null,
            headerImageUrl: null,
            headerMediaId: null,
            cancellationToken);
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
