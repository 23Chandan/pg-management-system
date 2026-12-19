using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using PgManagement.Api.Domain.Entities;

namespace PgManagement.Api.Services;

public record CashfreeOrderCreated(
    string OrderId,
    string PaymentSessionId,
    string Environment,
    bool IsSimulated);

public record CashfreeOrderVerificationResult(
    string OrderId,
    string OrderStatus,
    bool IsPaid,
    string? PaymentId,
    decimal AmountPaid,
    string? PaymentGroup,
    int? InvoiceIdTag);

public record CashfreePaymentLinkCreated(
    string LinkId,
    string? CfLinkId,
    string LinkUrl,
    string LinkStatus,
    string Environment);

public record CashfreePaymentLinkVerificationResult(
    string LinkId,
    string? CfLinkId,
    string LinkStatus,
    bool IsPaid,
    string? TransactionId,
    decimal AmountPaid);

public interface ICashfreeService
{
    bool IsConfigured { get; }
    bool IsConfiguredForProperty(PgProperty? property);
    string SdkEnvironment { get; }

    Task<CashfreeOrderCreated> CreateOrderAsync(
        PgProperty property,
        RentInvoice invoice,
        decimal amountInr,
        string? returnUrlOverride = null,
        CancellationToken cancellationToken = default);

    Task<CashfreeOrderVerificationResult> VerifyOrderAsync(
        string orderId,
        CancellationToken cancellationToken = default);

    Task<CashfreeOrderVerificationResult> VerifyOrderAsync(
        string orderId,
        PgProperty? property,
        CancellationToken cancellationToken = default);

    Task<CashfreePaymentLinkCreated> CreatePaymentLinkAsync(
        PgProperty property,
        string linkId,
        decimal amountInr,
        string purpose,
        string customerName,
        string customerPhone,
        string? customerEmail,
        string? returnUrlOverride = null,
        CancellationToken cancellationToken = default);

    Task<CashfreePaymentLinkVerificationResult> VerifyPaymentLinkAsync(
        string linkId,
        CancellationToken cancellationToken = default);

    Task<CashfreePaymentLinkVerificationResult> VerifyPaymentLinkAsync(
        string linkId,
        PgProperty? property,
        CancellationToken cancellationToken = default);

    bool VerifyWebhookSignature(
        string rawPayload,
        string timestampHeader,
        string signatureHeader,
        PgProperty? property = null);
}

public class CashfreeService : ICashfreeService
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly CashfreeOptions _options;
    private readonly IPropertySecretProtector _secretProtector;
    private readonly ILogger<CashfreeService> _logger;

    public CashfreeService(
        IHttpClientFactory httpClientFactory,
        IOptions<CashfreeOptions> options,
        IPropertySecretProtector secretProtector,
        ILogger<CashfreeService> logger)
    {
        _httpClientFactory = httpClientFactory;
        _options = options.Value;
        _secretProtector = secretProtector;
        _logger = logger;
    }

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(_options.AppId) &&
        !string.IsNullOrWhiteSpace(_options.SecretKey);

    public bool IsConfiguredForProperty(PgProperty? property)
    {
        var (appId, secretKey) = ResolveCredentials(property);
        return !string.IsNullOrWhiteSpace(appId) && !string.IsNullOrWhiteSpace(secretKey);
    }

    private (string AppId, string SecretKey) ResolveCredentials(PgProperty? property)
    {
        if (property is not null && !string.IsNullOrWhiteSpace(property.CashfreeAppId))
        {
            var decryptedSecret = _secretProtector.Unprotect(property.CashfreeSecretKey);
            if (!string.IsNullOrWhiteSpace(decryptedSecret))
            {
                return (property.CashfreeAppId.Trim(), decryptedSecret);
            }
        }
        return (_options.AppId.Trim(), _options.SecretKey.Trim());
    }

    public string SdkEnvironment =>
        string.Equals(_options.Environment?.Trim(), "PRODUCTION", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(_options.Environment?.Trim(), "LIVE", StringComparison.OrdinalIgnoreCase)
            ? "production"
            : "sandbox";

    private string BaseApiUrl =>
        SdkEnvironment == "production"
            ? "https://api.cashfree.com/pg"
            : "https://sandbox.cashfree.com/pg";

    private string ApiVersion =>
        string.IsNullOrWhiteSpace(_options.ApiVersion) ? "2023-08-01" : _options.ApiVersion.Trim();

    public async Task<CashfreeOrderCreated> CreateOrderAsync(
        PgProperty property,
        RentInvoice invoice,
        decimal amountInr,
        string? returnUrlOverride = null,
        CancellationToken cancellationToken = default)
    {
        var orderId = $"INV_{invoice.Id}_{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}_{Guid.NewGuid().ToString("N")[..4]}";

        if (!IsConfiguredForProperty(property))
        {
            if (!_options.AllowSimulatedOrders)
            {
                throw new InvalidOperationException("Cashfree credentials (Cashfree:AppId and Cashfree:SecretKey) are not configured for this property or platform.");
            }

            var simulatedOrderId = $"cf_sim_{invoice.Id}_{Guid.NewGuid():N}"[..28];
            var simulatedSessionId = $"session_sim_{Guid.NewGuid():N}";
            return new CashfreeOrderCreated(
                simulatedOrderId,
                simulatedSessionId,
                SdkEnvironment,
                IsSimulated: true);
        }

        var guest = invoice.Stay.GuestUser;
        var normalizedPhone = NormalizeCustomerPhone(guest?.Phone);
        var effectiveReturnUrl = !string.IsNullOrWhiteSpace(returnUrlOverride)
            ? returnUrlOverride.Trim()
            : _options.ReturnUrl?.Trim();

        var payload = new Dictionary<string, object?>
        {
            ["order_id"] = orderId,
            ["order_amount"] = Math.Round(amountInr, 2, MidpointRounding.AwayFromZero),
            ["order_currency"] = "INR",
            ["customer_details"] = new Dictionary<string, string?>
            {
                ["customer_id"] = $"guest_{invoice.Stay.GuestUserId}",
                ["customer_name"] = string.IsNullOrWhiteSpace(guest?.FullName) ? $"Guest {invoice.Stay.GuestUserId}" : guest.FullName.Trim(),
                ["customer_email"] = string.IsNullOrWhiteSpace(guest?.Email) ? $"guest{invoice.Stay.GuestUserId}@pgms.local" : guest.Email.Trim(),
                ["customer_phone"] = normalizedPhone
            },
            ["order_note"] = $"PGMS Rent Invoice {invoice.BillingMonth} (#{invoice.Id}) - {property.Name}",
            ["order_tags"] = new Dictionary<string, string>
            {
                ["invoiceId"] = invoice.Id.ToString(),
                ["propertyId"] = invoice.PropertyId.ToString(),
                ["pgOwnerId"] = invoice.PgOwnerId.ToString(),
                ["billingMonth"] = invoice.BillingMonth
            }
        };

        if (!string.IsNullOrWhiteSpace(effectiveReturnUrl))
        {
            payload["order_meta"] = new Dictionary<string, string>
            {
                ["return_url"] = effectiveReturnUrl
            };
        }

        var client = _httpClientFactory.CreateClient("Cashfree");
        using var request = CreateCashfreeRequest(HttpMethod.Post, $"{BaseApiUrl}/orders", property);
        request.Content = new StringContent(
            JsonSerializer.Serialize(payload),
            Encoding.UTF8,
            "application/json");

        using var response = await client.SendAsync(request, cancellationToken);
        var responseBody = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"Cashfree order creation failed ({(int)response.StatusCode}): {responseBody}");
        }

        using var doc = JsonDocument.Parse(responseBody);
        var root = doc.RootElement;
        var createdOrderId = root.TryGetProperty("order_id", out var oidProp) ? oidProp.GetString() : null;
        var paymentSessionId = root.TryGetProperty("payment_session_id", out var sessionProp) ? sessionProp.GetString() : null;

        if (string.IsNullOrWhiteSpace(createdOrderId) || string.IsNullOrWhiteSpace(paymentSessionId))
        {
            throw new InvalidOperationException("Cashfree order response did not include order_id or payment_session_id.");
        }

        return new CashfreeOrderCreated(
            createdOrderId,
            paymentSessionId,
            SdkEnvironment,
            IsSimulated: false);
    }

    public Task<CashfreeOrderVerificationResult> VerifyOrderAsync(
        string orderId,
        CancellationToken cancellationToken = default) =>
        VerifyOrderAsync(orderId, null, cancellationToken);

    public async Task<CashfreeOrderVerificationResult> VerifyOrderAsync(
        string orderId,
        PgProperty? property,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(orderId))
        {
            throw new ArgumentException("Order ID is required.", nameof(orderId));
        }

        if (!IsConfiguredForProperty(property))
        {
            throw new InvalidOperationException("Cashfree credentials (AppId and SecretKey) are not configured for this PG property or platform.");
        }

        var client = _httpClientFactory.CreateClient("Cashfree");
        var escapedOrderId = Uri.EscapeDataString(orderId.Trim());

        var orderUrl = $"{BaseApiUrl}/orders/{escapedOrderId}";
        using var orderReq = CreateCashfreeRequest(HttpMethod.Get, orderUrl, property);
        using var orderResp = await client.SendAsync(orderReq, cancellationToken);
        var orderBody = await orderResp.Content.ReadAsStringAsync(cancellationToken);

        _logger.LogInformation(
            "Cashfree VerifyOrder GET {Url} -> HTTP {StatusCode} (order_id={OrderId})",
            orderUrl, (int)orderResp.StatusCode, orderId.Trim());

        if (!orderResp.IsSuccessStatusCode)
        {
            _logger.LogWarning(
                "Cashfree VerifyOrder failed for {OrderId}: HTTP {StatusCode} {Body}",
                orderId.Trim(), (int)orderResp.StatusCode, orderBody);
            throw new InvalidOperationException($"Cashfree order lookup failed ({(int)orderResp.StatusCode}): {orderBody}");
        }

        using var orderDoc = JsonDocument.Parse(orderBody);
        var orderRoot = orderDoc.RootElement;
        var resolvedOrderId = orderRoot.TryGetProperty("order_id", out var oidProp)
            ? oidProp.GetString() ?? orderId.Trim()
            : orderId.Trim();
        var orderStatus = orderRoot.TryGetProperty("order_status", out var statusProp)
            ? statusProp.GetString() ?? string.Empty
            : string.Empty;
        var orderAmount = TryReadDecimal(orderRoot, "order_amount");
        var invoiceIdTag = TryReadInvoiceIdTag(orderRoot);

        _logger.LogInformation(
            "Cashfree VerifyOrder result: order_id={OrderId}, order_status={OrderStatus}, amount={Amount}",
            resolvedOrderId, orderStatus, orderAmount);

        var isPaid = string.Equals(orderStatus, "PAID", StringComparison.OrdinalIgnoreCase);
        string? cfPaymentId = null;
        decimal paymentAmount = orderAmount;
        string? paymentGroup = null;

        // Always inspect /payments when PAID, or as a fallback when order_status hasn't settled yet
        var paymentsUrl = $"{BaseApiUrl}/orders/{escapedOrderId}/payments";
        using var paymentsReq = CreateCashfreeRequest(HttpMethod.Get, paymentsUrl, property);
        using var paymentsResp = await client.SendAsync(paymentsReq, cancellationToken);
        _logger.LogInformation(
            "Cashfree VerifyOrder payments GET {Url} -> HTTP {StatusCode}",
            paymentsUrl, (int)paymentsResp.StatusCode);

        if (paymentsResp.IsSuccessStatusCode)
        {
            var paymentsBody = await paymentsResp.Content.ReadAsStringAsync(cancellationToken);
            using var paymentsDoc = JsonDocument.Parse(paymentsBody);
            if (paymentsDoc.RootElement.ValueKind == JsonValueKind.Array)
            {
                foreach (var paymentEl in paymentsDoc.RootElement.EnumerateArray())
                {
                    var pStatus = paymentEl.TryGetProperty("payment_status", out var psProp)
                        ? psProp.GetString()
                        : null;
                    if (string.Equals(pStatus, "SUCCESS", StringComparison.OrdinalIgnoreCase))
                    {
                        isPaid = true;
                        cfPaymentId = TryReadStringOrNumber(paymentEl, "cf_payment_id");
                        var amt = TryReadDecimal(paymentEl, "payment_amount");
                        if (amt > 0m) paymentAmount = amt;
                        paymentGroup = paymentEl.TryGetProperty("payment_group", out var pgProp)
                            ? pgProp.GetString()
                            : null;
                        _logger.LogInformation(
                            "Cashfree VerifyOrder found SUCCESS payment: order_id={OrderId}, cf_payment_id={PaymentId}, amount={Amount}",
                            resolvedOrderId, cfPaymentId, paymentAmount);
                        break;
                    }
                }
            }
        }

        if (isPaid)
        {
            cfPaymentId ??= $"cf_paid_{resolvedOrderId}";
            if (!string.Equals(orderStatus, "PAID", StringComparison.OrdinalIgnoreCase))
            {
                orderStatus = "PAID";
            }
        }

        return new CashfreeOrderVerificationResult(
            resolvedOrderId,
            orderStatus,
            isPaid,
            cfPaymentId,
            paymentAmount,
            paymentGroup,
            invoiceIdTag);
    }

    public async Task<CashfreePaymentLinkCreated> CreatePaymentLinkAsync(
        PgProperty property,
        string linkId,
        decimal amountInr,
        string purpose,
        string customerName,
        string customerPhone,
        string? customerEmail,
        string? returnUrlOverride = null,
        CancellationToken cancellationToken = default)
    {
        if (!IsConfiguredForProperty(property))
        {
            throw new InvalidOperationException("Cashfree credentials (AppId and SecretKey) are not configured for this PG property or platform.");
        }

        if (amountInr <= 0m)
        {
            throw new InvalidOperationException("Payment link amount must be greater than zero.");
        }

        var normalizedPhone = NormalizeCustomerPhone(customerPhone);
        var effectiveReturnUrl = !string.IsNullOrWhiteSpace(returnUrlOverride)
            ? returnUrlOverride.Trim()
            : _options.LinkReturnUrl?.Trim();

        var sanitizedPurpose = string.IsNullOrWhiteSpace(purpose)
            ? $"PGMS Payment - {property.Name}"
            : purpose.Trim();
        if (sanitizedPurpose.Length > 200)
        {
            sanitizedPurpose = sanitizedPurpose[..200];
        }

        var payload = new Dictionary<string, object?>
        {
            ["link_id"] = linkId.Trim(),
            ["link_amount"] = Math.Round(amountInr, 2, MidpointRounding.AwayFromZero),
            ["link_currency"] = "INR",
            ["link_purpose"] = sanitizedPurpose,
            ["customer_details"] = new Dictionary<string, string?>
            {
                ["customer_name"] = string.IsNullOrWhiteSpace(customerName) ? "PGMS Guest" : customerName.Trim(),
                ["customer_phone"] = normalizedPhone,
                ["customer_email"] = string.IsNullOrWhiteSpace(customerEmail) ? $"guest.{normalizedPhone}@pgms.local" : customerEmail.Trim()
            },
            ["link_notify"] = new Dictionary<string, bool>
            {
                ["send_sms"] = false,
                ["send_email"] = false
            }
        };

        if (!string.IsNullOrWhiteSpace(effectiveReturnUrl))
        {
            payload["link_meta"] = new Dictionary<string, string>
            {
                ["return_url"] = effectiveReturnUrl
            };
        }

        var client = _httpClientFactory.CreateClient("Cashfree");
        using var request = CreateCashfreeRequest(HttpMethod.Post, $"{BaseApiUrl}/links", property);
        request.Content = new StringContent(
            JsonSerializer.Serialize(payload),
            Encoding.UTF8,
            "application/json");

        using var response = await client.SendAsync(request, cancellationToken);
        var responseBody = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"Cashfree payment link creation failed ({(int)response.StatusCode}): {responseBody}");
        }

        using var doc = JsonDocument.Parse(responseBody);
        var root = doc.RootElement;
        var resolvedLinkId = root.TryGetProperty("link_id", out var lidProp) ? lidProp.GetString() : linkId;
        var cfLinkId = TryReadStringOrNumber(root, "cf_link_id");
        var linkUrl = root.TryGetProperty("link_url", out var urlProp) ? urlProp.GetString() : null;
        var linkStatus = root.TryGetProperty("link_status", out var statusProp) ? statusProp.GetString() ?? "ACTIVE" : "ACTIVE";

        if (string.IsNullOrWhiteSpace(resolvedLinkId) || string.IsNullOrWhiteSpace(linkUrl))
        {
            throw new InvalidOperationException("Cashfree payment link response did not include link_id or link_url.");
        }

        return new CashfreePaymentLinkCreated(
            resolvedLinkId,
            cfLinkId,
            linkUrl,
            linkStatus,
            SdkEnvironment);
    }

    public Task<CashfreePaymentLinkVerificationResult> VerifyPaymentLinkAsync(
        string linkId,
        CancellationToken cancellationToken = default) =>
        VerifyPaymentLinkAsync(linkId, null, cancellationToken);

    public async Task<CashfreePaymentLinkVerificationResult> VerifyPaymentLinkAsync(
        string linkId,
        PgProperty? property,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(linkId))
        {
            throw new ArgumentException("Cashfree link ID is required.", nameof(linkId));
        }

        if (!IsConfiguredForProperty(property))
        {
            throw new InvalidOperationException("Cashfree credentials (AppId and SecretKey) are not configured for this PG property or platform.");
        }

        var client = _httpClientFactory.CreateClient("Cashfree");
        var escapedLinkId = Uri.EscapeDataString(linkId.Trim());

        var linkUrl = $"{BaseApiUrl}/links/{escapedLinkId}";
        using var linkReq = CreateCashfreeRequest(HttpMethod.Get, linkUrl, property);
        using var linkResp = await client.SendAsync(linkReq, cancellationToken);
        var linkBody = await linkResp.Content.ReadAsStringAsync(cancellationToken);

        _logger.LogInformation(
            "Cashfree VerifyPaymentLink GET {Url} -> HTTP {StatusCode} (link_id={LinkId})",
            linkUrl, (int)linkResp.StatusCode, linkId.Trim());

        if (!linkResp.IsSuccessStatusCode)
        {
            _logger.LogWarning(
                "Cashfree VerifyPaymentLink failed for {LinkId}: HTTP {StatusCode} {Body}",
                linkId.Trim(), (int)linkResp.StatusCode, linkBody);
            throw new InvalidOperationException($"Cashfree payment link lookup failed ({(int)linkResp.StatusCode}): {linkBody}");
        }

        using var linkDoc = JsonDocument.Parse(linkBody);
        var linkRoot = linkDoc.RootElement;
        var resolvedLinkId = linkRoot.TryGetProperty("link_id", out var lidProp)
            ? lidProp.GetString() ?? linkId.Trim()
            : linkId.Trim();
        var cfLinkId = TryReadStringOrNumber(linkRoot, "cf_link_id");
        var linkStatus = linkRoot.TryGetProperty("link_status", out var statusProp)
            ? statusProp.GetString() ?? string.Empty
            : string.Empty;
        var amountPaid = TryReadDecimal(linkRoot, "link_amount_paid");
        if (amountPaid <= 0m)
        {
            amountPaid = TryReadDecimal(linkRoot, "link_amount");
        }

        _logger.LogInformation(
            "Cashfree VerifyPaymentLink result: link_id={LinkId}, link_status={LinkStatus}, amount_paid={AmountPaid}",
            resolvedLinkId, linkStatus, amountPaid);

        var isPaid = string.Equals(linkStatus, "PAID", StringComparison.OrdinalIgnoreCase);
        string? transactionId = null;

        if (isPaid)
        {
            transactionId = await TryResolveLinkTransactionIdAsync(client, escapedLinkId, property, cancellationToken)
                ?? cfLinkId
                ?? resolvedLinkId;
        }

        return new CashfreePaymentLinkVerificationResult(
            resolvedLinkId,
            cfLinkId,
            linkStatus,
            isPaid,
            transactionId,
            amountPaid);
    }

    private async Task<string?> TryResolveLinkTransactionIdAsync(
        HttpClient client,
        string escapedLinkId,
        PgProperty? property,
        CancellationToken cancellationToken)
    {
        try
        {
            using var ordersReq = CreateCashfreeRequest(HttpMethod.Get, $"{BaseApiUrl}/links/{escapedLinkId}/orders", property);
            using var ordersResp = await client.SendAsync(ordersReq, cancellationToken);
            if (!ordersResp.IsSuccessStatusCode)
            {
                return null;
            }

            var ordersBody = await ordersResp.Content.ReadAsStringAsync(cancellationToken);
            using var ordersDoc = JsonDocument.Parse(ordersBody);

            JsonElement ordersArray;
            if (ordersDoc.RootElement.ValueKind == JsonValueKind.Array)
            {
                ordersArray = ordersDoc.RootElement;
            }
            else if (ordersDoc.RootElement.ValueKind == JsonValueKind.Object &&
                     ordersDoc.RootElement.TryGetProperty("orders", out var nestedOrders) &&
                     nestedOrders.ValueKind == JsonValueKind.Array)
            {
                ordersArray = nestedOrders;
            }
            else
            {
                return null;
            }

            foreach (var orderEl in ordersArray.EnumerateArray())
            {
                var orderStatus = orderEl.TryGetProperty("order_status", out var osProp) ? osProp.GetString() : null;
                var orderId = orderEl.TryGetProperty("order_id", out var oidProp) ? oidProp.GetString() : null;
                if (string.IsNullOrWhiteSpace(orderId))
                {
                    continue;
                }

                if (!string.Equals(orderStatus, "PAID", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                using var paymentsReq = CreateCashfreeRequest(HttpMethod.Get, $"{BaseApiUrl}/orders/{Uri.EscapeDataString(orderId)}/payments", property);
                using var paymentsResp = await client.SendAsync(paymentsReq, cancellationToken);
                if (paymentsResp.IsSuccessStatusCode)
                {
                    var paymentsBody = await paymentsResp.Content.ReadAsStringAsync(cancellationToken);
                    using var paymentsDoc = JsonDocument.Parse(paymentsBody);
                    if (paymentsDoc.RootElement.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var payEl in paymentsDoc.RootElement.EnumerateArray())
                        {
                            var payStatus = payEl.TryGetProperty("payment_status", out var psProp) ? psProp.GetString() : null;
                            if (string.Equals(payStatus, "SUCCESS", StringComparison.OrdinalIgnoreCase))
                            {
                                var cfPaymentId = TryReadStringOrNumber(payEl, "cf_payment_id");
                                if (!string.IsNullOrWhiteSpace(cfPaymentId))
                                {
                                    return cfPaymentId;
                                }
                            }
                        }
                    }
                }

                return orderId;
            }
        }
        catch
        {
            // Fall back to cf_link_id / link_id if order lookup fails.
        }

        return null;
    }

    public bool VerifyWebhookSignature(string rawPayload, string timestampHeader, string signatureHeader, PgProperty? property = null)
    {
        if (string.IsNullOrWhiteSpace(rawPayload) ||
            string.IsNullOrWhiteSpace(timestampHeader) ||
            string.IsNullOrWhiteSpace(signatureHeader))
        {
            return false;
        }

        var signedPayloadBytes = Encoding.UTF8.GetBytes($"{timestampHeader.Trim()}{rawPayload}");
        var providedBytes = Encoding.UTF8.GetBytes(signatureHeader.Trim());

        var candidateSecrets = new List<string>();
        if (property is not null)
        {
            var propWebhookSecret = _secretProtector.Unprotect(property.CashfreeWebhookSecret);
            if (!string.IsNullOrWhiteSpace(propWebhookSecret))
            {
                candidateSecrets.Add(propWebhookSecret);
            }
            var propSecretKey = _secretProtector.Unprotect(property.CashfreeSecretKey);
            if (!string.IsNullOrWhiteSpace(propSecretKey) &&
                !candidateSecrets.Contains(propSecretKey, StringComparer.Ordinal))
            {
                candidateSecrets.Add(propSecretKey);
            }
        }
        if (!string.IsNullOrWhiteSpace(_options.SecretKey) &&
            !candidateSecrets.Contains(_options.SecretKey.Trim(), StringComparer.Ordinal))
        {
            candidateSecrets.Add(_options.SecretKey.Trim());
        }
        if (!string.IsNullOrWhiteSpace(_options.WebhookSecret) &&
            !candidateSecrets.Contains(_options.WebhookSecret.Trim(), StringComparer.Ordinal))
        {
            candidateSecrets.Add(_options.WebhookSecret.Trim());
        }

        foreach (var secret in candidateSecrets)
        {
            using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
            var hash = hmac.ComputeHash(signedPayloadBytes);
            var expectedBase64 = Convert.ToBase64String(hash);
            var expectedBytes = Encoding.UTF8.GetBytes(expectedBase64);

            if (expectedBytes.Length == providedBytes.Length &&
                CryptographicOperations.FixedTimeEquals(expectedBytes, providedBytes))
            {
                return true;
            }
        }

        return false;
    }

    private HttpRequestMessage CreateCashfreeRequest(HttpMethod method, string url, PgProperty? property = null)
    {
        var (appId, secretKey) = ResolveCredentials(property);
        var request = new HttpRequestMessage(method, url);
        request.Headers.Add("x-client-id", appId);
        request.Headers.Add("x-client-secret", secretKey);
        request.Headers.Add("x-api-version", ApiVersion);
        request.Headers.Add("Accept", "application/json");
        return request;
    }

    public static Domain.Enums.PaymentMode MapPaymentMode(string? paymentGroup) =>
        paymentGroup?.ToLowerInvariant() switch
        {
            "upi" => Domain.Enums.PaymentMode.Upi,
            "credit_card" or "debit_card" or "card" => Domain.Enums.PaymentMode.Card,
            "net_banking" or "netbanking" => Domain.Enums.PaymentMode.BankTransfer,
            _ => Domain.Enums.PaymentMode.Cashfree
        };

    private static string NormalizeCustomerPhone(string? rawPhone)
    {
        if (string.IsNullOrWhiteSpace(rawPhone))
        {
            return "9999999999";
        }

        var digits = new string(rawPhone.Where(char.IsDigit).ToArray());
        if (digits.Length == 12 && digits.StartsWith("91", StringComparison.Ordinal))
        {
            return digits[2..];
        }
        if (digits.Length == 11 && digits.StartsWith("0", StringComparison.Ordinal))
        {
            return digits[1..];
        }
        if (digits.Length >= 10)
        {
            return digits[^10..];
        }

        return "9999999999";
    }

    private static decimal TryReadDecimal(JsonElement element, string propertyName)
    {
        if (!element.TryGetProperty(propertyName, out var prop))
        {
            return 0m;
        }

        if (prop.ValueKind == JsonValueKind.Number && prop.TryGetDecimal(out var decVal))
        {
            return decVal;
        }

        if (prop.ValueKind == JsonValueKind.String && decimal.TryParse(prop.GetString(), out var strVal))
        {
            return strVal;
        }

        return 0m;
    }

    private static string? TryReadStringOrNumber(JsonElement element, string propertyName)
    {
        if (!element.TryGetProperty(propertyName, out var prop))
        {
            return null;
        }

        return prop.ValueKind switch
        {
            JsonValueKind.String => prop.GetString(),
            JsonValueKind.Number => prop.GetRawText(),
            _ => null
        };
    }

    private static int? TryReadInvoiceIdTag(JsonElement orderElement)
    {
        if (!orderElement.TryGetProperty("order_tags", out var tags) || tags.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        if (tags.TryGetProperty("invoiceId", out var invProp))
        {
            if (invProp.ValueKind == JsonValueKind.Number && invProp.TryGetInt32(out var idNum))
            {
                return idNum;
            }
            if (invProp.ValueKind == JsonValueKind.String && int.TryParse(invProp.GetString(), out var idStr))
            {
                return idStr;
            }
        }

        return null;
    }
}
