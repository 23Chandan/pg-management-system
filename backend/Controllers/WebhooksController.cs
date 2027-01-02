using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PgManagement.Api.Data;
using PgManagement.Api.Domain.Entities;
using PgManagement.Api.Domain.Enums;
using PgManagement.Api.Services;

namespace PgManagement.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class WebhooksController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IRazorpayService _razorpayService;
    private readonly ICashfreeService _cashfreeService;
    private readonly IOnlinePaymentRecorder _paymentRecorder;
    private readonly IGuestOnboardingService _onboardingService;
    private readonly IPropertySecretProtector _secretProtector;
    private readonly IWhatsAppNotificationService _whatsAppNotificationService;
    private readonly IOptionsMonitor<WhatsAppOptions> _whatsAppOptions;
    private readonly IWebHostEnvironment _env;
    private readonly ILogger<WebhooksController> _logger;

    public WebhooksController(
        AppDbContext db,
        IRazorpayService razorpayService,
        ICashfreeService cashfreeService,
        IOnlinePaymentRecorder paymentRecorder,
        IGuestOnboardingService onboardingService,
        IPropertySecretProtector secretProtector,
        IWhatsAppNotificationService whatsAppNotificationService,
        IOptionsMonitor<WhatsAppOptions> whatsAppOptions,
        IWebHostEnvironment env,
        ILogger<WebhooksController> logger)
    {
        _db = db;
        _razorpayService = razorpayService;
        _cashfreeService = cashfreeService;
        _paymentRecorder = paymentRecorder;
        _onboardingService = onboardingService;
        _secretProtector = secretProtector;
        _whatsAppNotificationService = whatsAppNotificationService;
        _whatsAppOptions = whatsAppOptions;
        _env = env;
        _logger = logger;
    }

    [HttpPost("razorpay")]
    [AllowAnonymous]
    public async Task<IActionResult> RazorpayWebhook()
    {
        var signatureHeader = Request.Headers["X-Razorpay-Signature"].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(signatureHeader))
        {
            return BadRequest(new { message = "Missing X-Razorpay-Signature header." });
        }

        string rawBody;
        using (var reader = new StreamReader(Request.Body, Encoding.UTF8))
        {
            rawBody = await reader.ReadToEndAsync();
        }

        if (string.IsNullOrWhiteSpace(rawBody))
        {
            return BadRequest(new { message = "Empty webhook payload." });
        }

        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(rawBody);
        }
        catch (JsonException)
        {
            return BadRequest(new { message = "Invalid JSON payload." });
        }

        using (doc)
        {
            var root = doc.RootElement;
            var eventName = root.TryGetProperty("event", out var eventProp)
                ? eventProp.GetString() ?? string.Empty
                : string.Empty;

            var (paymentId, orderId, amountPaise, method, noteInvoiceId) = ExtractRazorpayFields(root);

            var invoice = await ResolveInvoiceAsync(orderId, noteInvoiceId);

            var isValidSignature = _razorpayService.VerifyWebhookSignature(
                rawBody,
                signatureHeader,
                _secretProtector.Unprotect(invoice?.Property.RazorpayWebhookSecret));

            if (!isValidSignature)
            {
                _logger.LogWarning("Rejected Razorpay webhook due to invalid signature. Event={Event}", eventName);
                return Unauthorized(new { message = "Invalid Razorpay webhook signature." });
            }

            if (eventName is not ("payment.captured" or "order.paid"))
            {
                return Ok(new { status = "ignored", eventName });
            }

            if (invoice is null)
            {
                return NotFound(new { message = "Matching RentInvoice could not be resolved from order_id or notes." });
            }

            if (string.IsNullOrWhiteSpace(paymentId) || amountPaise <= 0)
            {
                return BadRequest(new { message = "Webhook payment payload is missing payment id or valid amount." });
            }

            var amountInr = Math.Round(amountPaise / 100m, 2, MidpointRounding.AwayFromZero);
            var result = await _paymentRecorder.RecordCapturedPaymentAsync(
                invoice,
                orderId,
                paymentId,
                amountInr,
                MapRazorpayPaymentMode(method),
                "Razorpay");

            if (result.AlreadyProcessed)
            {
                return Ok(new { status = "already_processed", paymentId = result.PaymentId, invoiceId = result.InvoiceId });
            }

            return Ok(new
            {
                status = "captured",
                invoiceId = result.InvoiceId,
                paymentId = result.PaymentId,
                amount = result.Amount,
                invoiceStatus = result.InvoiceStatus.ToString()
            });
        }
    }

    [HttpPost("cashfree")]
    [AllowAnonymous]
    public async Task<IActionResult> CashfreeWebhook()
    {
        var timestampHeader = Request.Headers["x-webhook-timestamp"].FirstOrDefault();
        var signatureHeader = Request.Headers["x-webhook-signature"].FirstOrDefault();

        if (string.IsNullOrWhiteSpace(timestampHeader) || string.IsNullOrWhiteSpace(signatureHeader))
        {
            return BadRequest(new { message = "Missing x-webhook-timestamp or x-webhook-signature header." });
        }

        string rawBody;
        using (var reader = new StreamReader(Request.Body, Encoding.UTF8))
        {
            rawBody = await reader.ReadToEndAsync();
        }

        if (string.IsNullOrWhiteSpace(rawBody))
        {
            return BadRequest(new { message = "Empty webhook payload." });
        }

        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(rawBody);
        }
        catch (JsonException)
        {
            return BadRequest(new { message = "Invalid JSON payload." });
        }

        using (doc)
        {
            var root = doc.RootElement;
            var eventType = root.TryGetProperty("type", out var typeProp)
                ? typeProp.GetString() ?? string.Empty
                : string.Empty;

            var (paymentId, orderId, amountInr, paymentGroup, paymentStatus, tagInvoiceId) = ExtractCashfreeFields(root);
            var invoice = await ResolveInvoiceAsync(orderId, tagInvoiceId);

            if (!_cashfreeService.VerifyWebhookSignature(rawBody, timestampHeader, signatureHeader, invoice?.Property))
            {
                _logger.LogWarning("Rejected Cashfree webhook due to invalid signature.");
                return Unauthorized(new { message = "Invalid Cashfree webhook signature." });
            }

            if (!string.Equals(eventType, "PAYMENT_SUCCESS_WEBHOOK", StringComparison.OrdinalIgnoreCase))
            {
                return Ok(new { status = "ignored", eventType });
            }

            if (!string.IsNullOrWhiteSpace(paymentStatus) &&
                !string.Equals(paymentStatus, "SUCCESS", StringComparison.OrdinalIgnoreCase))
            {
                return Ok(new { status = "ignored", eventType, paymentStatus });
            }

            if (invoice is null)
            {
                return NotFound(new { message = "Matching RentInvoice could not be resolved from Cashfree order_id or order_tags." });
            }

            if (string.IsNullOrWhiteSpace(paymentId) || amountInr <= 0m)
            {
                return BadRequest(new { message = "Cashfree webhook payload is missing cf_payment_id or valid payment_amount." });
            }

            var result = await _onboardingService.ActivateFromCashfreeWebhookAsync(
                invoice,
                orderId,
                paymentId,
                amountInr,
                CashfreeService.MapPaymentMode(paymentGroup));

            if (!result.Success)
            {
                return StatusCode(result.StatusCode, new { message = result.ErrorMessage, status = result.Status });
            }

            if (result.Status == "already_processed")
            {
                return Ok(new { status = "already_processed", paymentId = result.PaymentId, invoiceId = result.InvoiceId });
            }

            return Ok(new
            {
                status = result.Status,
                invoiceId = result.InvoiceId,
                paymentId = result.PaymentId,
                amount = result.Amount,
                invoiceStatus = result.InvoiceStatus.ToString(),
                refundFlagged = result.RefundFlagged
            });
        }
    }

    private async Task<RentInvoice?> ResolveInvoiceAsync(string? orderId, int? tagInvoiceId)
    {
        RentInvoice? invoice = null;
        if (!string.IsNullOrWhiteSpace(orderId))
        {
            invoice = await _db.RentInvoices
                .IgnoreQueryFilters()
                .Include(i => i.Property)
                .Include(i => i.Stay)
                .FirstOrDefaultAsync(i => i.GatewayOrderId == orderId);
        }

        var candidateId = tagInvoiceId ?? PaymentsController.TryParseInvoiceIdFromOrderId(orderId);
        if (invoice is null && candidateId.HasValue)
        {
            invoice = await _db.RentInvoices
                .IgnoreQueryFilters()
                .Include(i => i.Property)
                .Include(i => i.Stay)
                .FirstOrDefaultAsync(i => i.Id == candidateId.Value);
        }

        return invoice;
    }

    private static (string? PaymentId, string? OrderId, long AmountPaise, string? Method, int? NoteInvoiceId)
        ExtractRazorpayFields(JsonElement root)
    {
        if (!root.TryGetProperty("payload", out var payload))
        {
            return (null, null, 0, null, null);
        }

        string? paymentId = null;
        string? orderId = null;
        long amountPaise = 0;
        string? method = null;
        int? noteInvoiceId = null;

        if (payload.TryGetProperty("payment", out var paymentWrapper) &&
            paymentWrapper.TryGetProperty("entity", out var paymentEntity))
        {
            paymentId = paymentEntity.TryGetProperty("id", out var idProp) ? idProp.GetString() : null;
            orderId = paymentEntity.TryGetProperty("order_id", out var orderIdProp) ? orderIdProp.GetString() : null;
            amountPaise = paymentEntity.TryGetProperty("amount", out var amtProp) && amtProp.TryGetInt64(out var amt) ? amt : 0;
            method = paymentEntity.TryGetProperty("method", out var methodProp) ? methodProp.GetString() : null;
            noteInvoiceId = TryReadInvoiceId(paymentEntity, "notes");
        }

        if (payload.TryGetProperty("order", out var orderWrapper) &&
            orderWrapper.TryGetProperty("entity", out var orderEntity))
        {
            orderId ??= orderEntity.TryGetProperty("id", out var oidProp) ? oidProp.GetString() : null;
            if (amountPaise <= 0 && orderEntity.TryGetProperty("amount_paid", out var paidProp) && paidProp.TryGetInt64(out var paidAmt))
            {
                amountPaise = paidAmt;
            }
            noteInvoiceId ??= TryReadInvoiceId(orderEntity, "notes");
        }

        return (paymentId, orderId, amountPaise, method, noteInvoiceId);
    }

    private static (string? PaymentId, string? OrderId, decimal AmountInr, string? PaymentGroup, string? PaymentStatus, int? TagInvoiceId)
        ExtractCashfreeFields(JsonElement root)
    {
        if (!root.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object)
        {
            return (null, null, 0m, null, null, null);
        }

        string? paymentId = null;
        string? orderId = null;
        decimal amountInr = 0m;
        string? paymentGroup = null;
        string? paymentStatus = null;
        int? tagInvoiceId = null;

        if (data.TryGetProperty("order", out var orderEl) && orderEl.ValueKind == JsonValueKind.Object)
        {
            orderId = orderEl.TryGetProperty("order_id", out var oidProp) ? oidProp.GetString() : null;
            amountInr = TryReadDecimal(orderEl, "order_amount");
            tagInvoiceId = TryReadInvoiceId(orderEl, "order_tags");
        }

        if (data.TryGetProperty("payment", out var paymentEl) && paymentEl.ValueKind == JsonValueKind.Object)
        {
            paymentId = TryReadStringOrNumber(paymentEl, "cf_payment_id");
            var paidAmt = TryReadDecimal(paymentEl, "payment_amount");
            if (paidAmt > 0m)
            {
                amountInr = paidAmt;
            }
            paymentGroup = paymentEl.TryGetProperty("payment_group", out var pgProp) ? pgProp.GetString() : null;
            paymentStatus = paymentEl.TryGetProperty("payment_status", out var psProp) ? psProp.GetString() : null;
        }

        return (paymentId, orderId, amountInr, paymentGroup, paymentStatus, tagInvoiceId);
    }

    private static int? TryReadInvoiceId(JsonElement entity, string containerPropertyName)
    {
        if (!entity.TryGetProperty(containerPropertyName, out var container) || container.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        if (container.TryGetProperty("invoiceId", out var invProp))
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

    private static PaymentMode MapRazorpayPaymentMode(string? method) =>
        method?.ToLowerInvariant() switch
        {
            "upi" => PaymentMode.Upi,
            "card" => PaymentMode.Card,
            "netbanking" => PaymentMode.BankTransfer,
            _ => PaymentMode.Razorpay
        };

    [HttpGet("whatsapp")]
    [AllowAnonymous]
    public IActionResult WhatsAppVerify(
        [FromQuery(Name = "hub.mode")] string? mode,
        [FromQuery(Name = "hub.verify_token")] string? verifyToken,
        [FromQuery(Name = "hub.challenge")] string? challenge)
    {
        var expected = _whatsAppOptions.CurrentValue.WebhookVerifyToken?.Trim();
        var received = verifyToken?.Trim();
        if (string.Equals(mode?.Trim(), "subscribe", StringComparison.OrdinalIgnoreCase) &&
            !string.IsNullOrWhiteSpace(expected) &&
            string.Equals(received, expected, StringComparison.Ordinal))
        {
            return Content(challenge ?? string.Empty, "text/plain");
        }

        return Unauthorized(new { message = "Invalid WhatsApp webhook verify token." });
    }

    [HttpPost("whatsapp")]
    [AllowAnonymous]
    public async Task<IActionResult> WhatsAppWebhook(CancellationToken cancellationToken)
    {
        string rawBody;
        using (var reader = new StreamReader(Request.Body, Encoding.UTF8))
        {
            rawBody = await reader.ReadToEndAsync(cancellationToken);
        }

        if (string.IsNullOrWhiteSpace(rawBody))
        {
            return Ok(new { status = "ignored", reason = "empty" });
        }

        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(rawBody);
        }
        catch (JsonException)
        {
            return BadRequest(new { message = "Invalid JSON payload." });
        }

        var processedCount = 0;
        try
        {
            using (doc)
            {
                if (!doc.RootElement.TryGetProperty("entry", out var entries) || entries.ValueKind != JsonValueKind.Array)
                {
                    return Ok(new { status = "ok", processedCount });
                }

                foreach (var entry in entries.EnumerateArray())
                {
                    if (!entry.TryGetProperty("changes", out var changes) || changes.ValueKind != JsonValueKind.Array)
                        continue;

                    foreach (var change in changes.EnumerateArray())
                    {
                        if (!change.TryGetProperty("value", out var value))
                            continue;

                        // Handle async delivery status callbacks (sent, delivered, read, failed)
                        if (value.TryGetProperty("statuses", out var statuses) &&
                            statuses.ValueKind == JsonValueKind.Array)
                        {
                            foreach (var st in statuses.EnumerateArray())
                            {
                                var wamid = st.TryGetProperty("id", out var stIdProp) ? stIdProp.GetString() : null;
                                var stStatus = st.TryGetProperty("status", out var stValProp) ? stValProp.GetString() : null;
                                var recipientId = st.TryGetProperty("recipient_id", out var recProp) ? recProp.GetString() : null;

                                string? metaErrorSummary = null;
                                if (st.TryGetProperty("errors", out var errs) && errs.ValueKind == JsonValueKind.Array && errs.GetArrayLength() > 0)
                                {
                                    var errParts = new List<string>();
                                    foreach (var err in errs.EnumerateArray())
                                    {
                                        var code = err.TryGetProperty("code", out var cProp) ? cProp.ToString() : "";
                                        var title = err.TryGetProperty("title", out var ttProp) ? ttProp.GetString() : "";
                                        var details = err.TryGetProperty("error_data", out var edProp) && edProp.TryGetProperty("details", out var detProp)
                                            ? detProp.GetString()
                                            : (err.TryGetProperty("message", out var msgProp) ? msgProp.GetString() : "");
                                        errParts.Add($"Meta {code}: {title} {details}".Trim());
                                    }
                                    metaErrorSummary = string.Join("; ", errParts);
                                }

                                _logger.LogInformation(
                                    "[WhatsApp Webhook] Status callback Wamid={Wamid} Status={Status} Recipient={Recipient} Error={Error}",
                                    wamid,
                                    stStatus,
                                    recipientId,
                                    metaErrorSummary ?? "(none)");

                                if (!string.IsNullOrWhiteSpace(wamid))
                                {
                                    var log = await _db.CommunicationLogs
                                        .IgnoreQueryFilters()
                                        .FirstOrDefaultAsync(l => l.ExternalMessageId == wamid, cancellationToken);

                                    if (log is not null)
                                    {
                                        if (string.Equals(stStatus, "failed", StringComparison.OrdinalIgnoreCase))
                                        {
                                            log.Status = CommunicationStatus.Failed;
                                            log.ErrorMessage = string.IsNullOrWhiteSpace(metaErrorSummary)
                                                ? "Meta WhatsApp async delivery failed."
                                                : (metaErrorSummary.Length > 980 ? metaErrorSummary[..980] : metaErrorSummary);
                                            if (!log.MessageBody.Contains(log.ErrorMessage, StringComparison.Ordinal))
                                            {
                                                log.MessageBody = $"{log.MessageBody} | Delivery Failed: {log.ErrorMessage}";
                                            }
                                            await _db.SaveChangesAsync(cancellationToken);
                                            processedCount++;
                                        }
                                        else if (string.Equals(stStatus, "delivered", StringComparison.OrdinalIgnoreCase) ||
                                                 string.Equals(stStatus, "read", StringComparison.OrdinalIgnoreCase))
                                        {
                                            log.Status = CommunicationStatus.Sent;
                                            await _db.SaveChangesAsync(cancellationToken);
                                            processedCount++;
                                        }
                                    }
                                }
                            }
                        }

                        if (!value.TryGetProperty("messages", out var messages) ||
                            messages.ValueKind != JsonValueKind.Array)
                            continue;

                        foreach (var msg in messages.EnumerateArray())
                        {
                            var msgType = msg.TryGetProperty("type", out var tProp) ? tProp.GetString() : null;
                            var fromRaw = msg.TryGetProperty("from", out var fProp) ? fProp.GetString() : null;
                            var last10 = ExtractLast10Digits(fromRaw);

                            string? mediaId = null;
                            if (string.Equals(msgType, "image", StringComparison.OrdinalIgnoreCase))
                            {
                                mediaId = msg.TryGetProperty("image", out var imgProp) && imgProp.TryGetProperty("id", out var idProp)
                                    ? idProp.GetString()
                                    : null;
                            }
                            else if (string.Equals(msgType, "document", StringComparison.OrdinalIgnoreCase))
                            {
                                var docMime = msg.TryGetProperty("document", out var docProp) && docProp.TryGetProperty("mime_type", out var mProp)
                                    ? mProp.GetString()
                                    : null;
                                if (!string.IsNullOrWhiteSpace(docMime) && docMime.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
                                {
                                    mediaId = docProp.TryGetProperty("id", out var dIdProp) ? dIdProp.GetString() : null;
                                }
                            }

                            _logger.LogInformation(
                                "[WhatsApp Webhook] Incoming message Type={Type} From={From} Last10={Last10} MediaId={MediaId}",
                                msgType,
                                fromRaw,
                                last10,
                                mediaId);

                            if (string.IsNullOrWhiteSpace(last10) || string.IsNullOrWhiteSpace(mediaId))
                            {
                                continue;
                            }

                            var media = await _whatsAppNotificationService.DownloadMediaAsync(mediaId, cancellationToken);
                            if (media is null || media.Value.Bytes.Length == 0)
                            {
                                _logger.LogWarning(
                                    "[WhatsApp Webhook] Media download returned empty/null for MediaId={MediaId} Last10={Last10}",
                                    mediaId,
                                    last10);
                                continue;
                            }

                            var nowOffset = DateTimeOffset.UtcNow;

                            // 1. Match latest open OnboardingPayment (Pending — includes self-registration & advance bookings)
                            var openOnboardingPayments = await _db.OnboardingPayments
                                .IgnoreQueryFilters()
                                .Include(op => op.AdvanceBooking)
                                .Where(op => op.PaymentStatus == OnboardingPaymentStatus.Pending)
                                .OrderByDescending(op => op.CreatedAt)
                                .ToListAsync(cancellationToken);

                            var matchedOp = openOnboardingPayments.FirstOrDefault(op =>
                                (!string.IsNullOrWhiteSpace(op.GuestPhoneNormalized) ? op.GuestPhoneNormalized : ExtractLast10Digits(op.GuestPhone)) == last10);
                            if (matchedOp is not null)
                            {
                                matchedOp.ScreenshotImageData = media.Value.Bytes;
                                matchedOp.ScreenshotContentType = media.Value.ContentType;
                                matchedOp.GuestPhoneNormalized = last10;
                                matchedOp.ScreenshotImageUrl = $"/api/payments/{matchedOp.Id}/screenshot?sourceType=OnboardingPayment";
                                matchedOp.ScreenshotReceivedAt = nowOffset;
                                matchedOp.VerificationStatus = "ScreenshotReceived";
                                matchedOp.PaymentMethod = "DirectUpi";
                                matchedOp.UpdatedAt = DateTime.UtcNow;
                                if (matchedOp.AdvanceBooking is not null)
                                {
                                    matchedOp.AdvanceBooking.VerificationStatus = "ScreenshotReceived";
                                }
                                await _db.SaveChangesAsync(cancellationToken);
                                _logger.LogInformation(
                                    "[WhatsApp Webhook] Screenshot attached to OnboardingPayment #{Id} for Last10={Phone}",
                                    matchedOp.Id,
                                    last10);
                                processedCount++;
                                continue;
                            }

                            // 2. Match latest open RentInvoice (Unpaid, Partial, Overdue, AwaitingScreenshot)
                            var openInvoices = await _db.RentInvoices
                                .IgnoreQueryFilters()
                                .Include(i => i.Stay)
                                    .ThenInclude(s => s.GuestUser)
                                .Where(i => i.Status != InvoiceStatus.Paid)
                                .OrderByDescending(i => i.DueDate)
                                .ThenByDescending(i => i.Id)
                                .ToListAsync(cancellationToken);

                            var matchedInvoice = openInvoices.FirstOrDefault(i =>
                                ExtractLast10Digits(i.Stay?.GuestUser?.Phone) == last10);

                            if (matchedInvoice is not null)
                            {
                                var balanceDue = Math.Max(0m, matchedInvoice.TotalAmount - matchedInvoice.AmountPaid);
                                var tx = new PaymentTransaction
                                {
                                    PgOwnerId = matchedInvoice.PgOwnerId,
                                    PropertyId = matchedInvoice.PropertyId,
                                    InvoiceId = matchedInvoice.Id,
                                    Amount = balanceDue > 0 ? balanceDue : matchedInvoice.TotalAmount,
                                    PaymentMode = PaymentMode.Upi,
                                    PaymentMethod = "DirectUpi",
                                    VerificationStatus = "ScreenshotReceived",
                                    ApprovalStatus = PaymentApprovalStatus.PendingApproval,
                                    ScreenshotImageData = media.Value.Bytes,
                                    ScreenshotContentType = media.Value.ContentType,
                                    GuestPhoneNormalized = last10,
                                    ScreenshotReceivedAt = nowOffset,
                                    PaidAt = DateTime.UtcNow
                                };
                                _db.PaymentTransactions.Add(tx);
                                matchedInvoice.PaymentMethod = "DirectUpi";
                                matchedInvoice.VerificationStatus = "ScreenshotReceived";
                                await _db.SaveChangesAsync(cancellationToken);
                                tx.ProofScreenshotUrl = $"/api/payments/{tx.Id}/screenshot?sourceType=PaymentTransaction";
                                tx.ScreenshotImageUrl = tx.ProofScreenshotUrl;
                                await _db.SaveChangesAsync(cancellationToken);
                                _logger.LogInformation(
                                    "[WhatsApp Webhook] Screenshot attached to Invoice #{InvoiceId} (Tx #{TxId}) for Last10={Phone}",
                                    matchedInvoice.Id,
                                    tx.Id,
                                    last10);
                                processedCount++;
                            }
                            else
                            {
                                _logger.LogWarning(
                                    "[WhatsApp Webhook] No open OnboardingPayment or RentInvoice matched Last10={Phone}",
                                    last10);
                            }
                        }
                    }
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[WhatsApp Webhook] Unhandled exception processing incoming webhook.");
        }

        return Ok(new { status = "ok", processedCount });
    }

    private static string ExtractLast10Digits(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone)) return string.Empty;
        var digits = new string(phone.Where(char.IsDigit).ToArray());
        return digits.Length > 10 ? digits[^10..] : digits;
    }
}
