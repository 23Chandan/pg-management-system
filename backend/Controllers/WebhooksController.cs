using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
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
    private readonly ILogger<WebhooksController> _logger;

    public WebhooksController(
        AppDbContext db,
        IRazorpayService razorpayService,
        ICashfreeService cashfreeService,
        IOnlinePaymentRecorder paymentRecorder,
        IGuestOnboardingService onboardingService,
        IPropertySecretProtector secretProtector,
        ILogger<WebhooksController> logger)
    {
        _db = db;
        _razorpayService = razorpayService;
        _cashfreeService = cashfreeService;
        _paymentRecorder = paymentRecorder;
        _onboardingService = onboardingService;
        _secretProtector = secretProtector;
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
}
