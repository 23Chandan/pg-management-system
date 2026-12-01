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
    private readonly IRentCalculationService _rentService;
    private readonly ILogger<WebhooksController> _logger;

    public WebhooksController(
        AppDbContext db,
        IRazorpayService razorpayService,
        IRentCalculationService rentService,
        ILogger<WebhooksController> logger)
    {
        _db = db;
        _razorpayService = razorpayService;
        _rentService = rentService;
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

            var (paymentId, orderId, amountPaise, method, noteInvoiceId) = ExtractPaymentFields(root);

            RentInvoice? invoice = null;
            if (!string.IsNullOrWhiteSpace(orderId))
            {
                invoice = await _db.RentInvoices
                    .IgnoreQueryFilters()
                    .Include(i => i.Property)
                    .Include(i => i.Stay)
                    .FirstOrDefaultAsync(i => i.GatewayOrderId == orderId);
            }

            if (invoice is null && noteInvoiceId.HasValue)
            {
                invoice = await _db.RentInvoices
                    .IgnoreQueryFilters()
                    .Include(i => i.Property)
                    .Include(i => i.Stay)
                    .FirstOrDefaultAsync(i => i.Id == noteInvoiceId.Value);
            }

            var isValidSignature = _razorpayService.VerifyWebhookSignature(
                rawBody,
                signatureHeader,
                invoice?.Property.RazorpayKeySecret);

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

            await using var transaction = await _db.Database.BeginTransactionAsync();

            var alreadyCaptured = await _db.PaymentTransactions
                .IgnoreQueryFilters()
                .AnyAsync(pt => pt.GatewayPaymentId == paymentId);

            if (alreadyCaptured)
            {
                return Ok(new { status = "already_processed", paymentId, invoiceId = invoice.Id });
            }

            var amountInr = Math.Round(amountPaise / 100m, 2, MidpointRounding.AwayFromZero);
            var paymentMode = MapPaymentMode(method);

            var paymentTx = new PaymentTransaction
            {
                PgOwnerId = invoice.PgOwnerId,
                PropertyId = invoice.PropertyId,
                InvoiceId = invoice.Id,
                GatewayOrderId = string.IsNullOrWhiteSpace(orderId) ? invoice.GatewayOrderId : orderId,
                GatewayPaymentId = paymentId,
                Amount = amountInr,
                PaymentMode = paymentMode,
                PaidAt = DateTime.UtcNow
            };

            _db.PaymentTransactions.Add(paymentTx);

            invoice.AmountPaid = Math.Round(invoice.AmountPaid + amountInr, 2);
            invoice.Status = _rentService.ComputeInvoiceStatus(
                invoice.TotalAmount,
                invoice.AmountPaid,
                invoice.DueDate,
                _rentService.GetBillingToday());

            _db.CommunicationLogs.Add(new CommunicationLog
            {
                PgOwnerId = invoice.PgOwnerId,
                PropertyId = invoice.PropertyId,
                GuestId = invoice.Stay.GuestUserId,
                Type = CommunicationType.PaymentReceipt,
                Channel = CommunicationChannel.InApp,
                MessageBody = $"Online Razorpay payment ({paymentId}) of INR {amountInr:F2} captured for {invoice.BillingMonth}. Invoice status: {invoice.Status}.",
                Status = CommunicationStatus.Sent,
                SentAt = DateTime.UtcNow
            });

            await _db.SaveChangesAsync();
            await transaction.CommitAsync();

            return Ok(new
            {
                status = "captured",
                invoiceId = invoice.Id,
                paymentId,
                amount = amountInr,
                invoiceStatus = invoice.Status.ToString()
            });
        }
    }

    private static (string? PaymentId, string? OrderId, long AmountPaise, string? Method, int? NoteInvoiceId)
        ExtractPaymentFields(JsonElement root)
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
            noteInvoiceId = TryReadNoteInvoiceId(paymentEntity);
        }

        if (payload.TryGetProperty("order", out var orderWrapper) &&
            orderWrapper.TryGetProperty("entity", out var orderEntity))
        {
            orderId ??= orderEntity.TryGetProperty("id", out var oidProp) ? oidProp.GetString() : null;
            if (amountPaise <= 0 && orderEntity.TryGetProperty("amount_paid", out var paidProp) && paidProp.TryGetInt64(out var paidAmt))
            {
                amountPaise = paidAmt;
            }
            noteInvoiceId ??= TryReadNoteInvoiceId(orderEntity);
        }

        return (paymentId, orderId, amountPaise, method, noteInvoiceId);
    }

    private static int? TryReadNoteInvoiceId(JsonElement entity)
    {
        if (!entity.TryGetProperty("notes", out var notes) || notes.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        if (notes.TryGetProperty("invoiceId", out var invProp))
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

    private static PaymentMode MapPaymentMode(string? method) =>
        method?.ToLowerInvariant() switch
        {
            "upi" => PaymentMode.Upi,
            "card" => PaymentMode.Card,
            "netbanking" => PaymentMode.BankTransfer,
            _ => PaymentMode.Razorpay
        };
}
