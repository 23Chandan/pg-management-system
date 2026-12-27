using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PgManagement.Api.Data;
using PgManagement.Api.Domain.Entities;
using PgManagement.Api.Domain.Enums;
using PgManagement.Api.DTOs;
using PgManagement.Api.Services;

namespace PgManagement.Api.Controllers;

[ApiController]
[Route("api/payments")]
public class PaymentsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ICashfreeService _cashfreeService;
    private readonly IGuestOnboardingService _onboardingService;
    private readonly ITenantContext _tenantContext;
    private readonly IInvoiceReceiptService _invoiceReceiptService;
    private readonly IWhatsAppService _whatsAppService;

    public PaymentsController(
        AppDbContext db,
        ICashfreeService cashfreeService,
        IGuestOnboardingService onboardingService,
        ITenantContext tenantContext,
        IInvoiceReceiptService invoiceReceiptService,
        IWhatsAppService whatsAppService)
    {
        _db = db;
        _cashfreeService = cashfreeService;
        _onboardingService = onboardingService;
        _tenantContext = tenantContext;
        _invoiceReceiptService = invoiceReceiptService;
        _whatsAppService = whatsAppService;
    }

    [HttpGet("cashfree/verify/{orderId}")]
    [AllowAnonymous]
    public async Task<ActionResult<CashfreePaymentVerificationDto>> VerifyCashfreeOrderByOrderId(
        string orderId,
        [FromQuery] int? invoiceId = null,
        CancellationToken cancellationToken = default)
    {
        var trimmedOrderId = (orderId ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(trimmedOrderId))
        {
            return BadRequest(new { message = "Order ID is required." });
        }

        var invoice = await ResolveInvoiceAsync(trimmedOrderId, invoiceId, cancellationToken);
        if (invoice is null)
        {
            return NotFound(new { message = "Matching rent invoice was not found for this Cashfree order." });
        }

        CashfreeOrderVerificationResult verification;
        try
        {
            verification = await _cashfreeService.VerifyOrderAsync(trimmedOrderId, invoice.Property, cancellationToken);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }

        var roomNumber = invoice.Stay?.Bed?.Unit?.Name ?? "-";
        var bedLabel = invoice.Stay?.Bed?.BedLabel ?? "Unassigned";
        var guestUserId = invoice.Stay?.GuestUserId;
        var guestName = invoice.Stay?.GuestUser?.FullName;

        if (!verification.IsPaid)
        {
            var statusLabel = string.Equals(verification.OrderStatus, "EXPIRED", StringComparison.OrdinalIgnoreCase) ||
                              string.Equals(verification.OrderStatus, "TERMINATED", StringComparison.OrdinalIgnoreCase) ||
                              string.Equals(verification.OrderStatus, "FAILED", StringComparison.OrdinalIgnoreCase)
                ? "failed"
                : "pending";

            return Ok(new CashfreePaymentVerificationDto(
                statusLabel,
                invoice.Id,
                verification.OrderId,
                verification.OrderStatus,
                null,
                verification.AmountPaid > 0m ? verification.AmountPaid : Math.Max(0m, invoice.TotalAmount - invoice.AmountPaid),
                invoice.Status,
                AlreadyProcessed: false,
                GuestUserId: guestUserId,
                GuestName: guestName,
                PropertyName: invoice.Property.Name,
                RoomNumber: roomNumber,
                BedLabel: bedLabel,
                BillingMonth: invoice.BillingMonth));
        }

        var balanceDue = Math.Max(0m, invoice.TotalAmount - invoice.AmountPaid);
        var amountToRecord = verification.AmountPaid > 0m ? verification.AmountPaid : balanceDue;
        var paymentMode = CashfreeService.MapPaymentMode(verification.PaymentGroup);
        var paymentId = verification.PaymentId ?? $"cf_paid_{verification.OrderId}";

        var activation = await _onboardingService.ActivateFromCashfreeWebhookAsync(
            invoice,
            verification.OrderId,
            paymentId,
            amountToRecord,
            paymentMode,
            cancellationToken);

        if (!activation.Success)
        {
            return StatusCode(activation.StatusCode, new { message = activation.ErrorMessage });
        }

        var paidAt = await _db.PaymentTransactions
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(pt => pt.GatewayPaymentId == activation.PaymentId)
            .Select(pt => (DateTime?)pt.PaidAt)
            .FirstOrDefaultAsync(cancellationToken);

        return Ok(new CashfreePaymentVerificationDto(
            activation.Status == "already_processed" ? "already_processed" : "paid",
            invoice.Id,
            verification.OrderId,
            verification.OrderStatus,
            activation.PaymentId,
            activation.Amount,
            activation.InvoiceStatus,
            AlreadyProcessed: activation.Status == "already_processed",
            GuestUserId: guestUserId,
            GuestName: guestName,
            PropertyName: invoice.Property.Name,
            RoomNumber: roomNumber,
            BedLabel: bedLabel,
            BillingMonth: invoice.BillingMonth,
            PaidAt: paidAt ?? DateTime.UtcNow));
    }

    private async Task<RentInvoice?> ResolveInvoiceAsync(string orderId, int? fallbackInvoiceId, CancellationToken cancellationToken)
    {
        var query = _db.RentInvoices
            .IgnoreQueryFilters()
            .Include(i => i.Property)
            .Include(i => i.Stay)
                .ThenInclude(s => s.GuestUser)
            .Include(i => i.Stay)
                .ThenInclude(s => s.Bed)
                    .ThenInclude(b => b!.Unit);

        var invoice = await query.FirstOrDefaultAsync(i => i.GatewayOrderId == orderId, cancellationToken);
        if (invoice is not null)
        {
            return invoice;
        }

        var candidateId = fallbackInvoiceId ?? TryParseInvoiceIdFromOrderId(orderId);
        if (candidateId.HasValue)
        {
            return await query.FirstOrDefaultAsync(i => i.Id == candidateId.Value, cancellationToken);
        }

        return null;
    }

    public record VerifyScreenshotRequest(string? UtrReference = null, string? SourceType = null);
    public record RejectScreenshotRequest(string? Reason = null, string? SourceType = null);

    [HttpGet("{id:int}/screenshot")]
    [Authorize(Roles = "SuperAdmin,PgOwner,PgManager")]
    public async Task<IActionResult> GetScreenshot(
        int id,
        [FromQuery] string? sourceType = null,
        CancellationToken cancellationToken = default)
    {
        if (!string.Equals(sourceType, "PaymentTransaction", StringComparison.OrdinalIgnoreCase))
        {
            var opMeta = await _db.OnboardingPayments
                .AsNoTracking()
                .Where(p => p.Id == id)
                .Select(p => new
                {
                    p.Id,
                    p.ScreenshotContentType,
                    Timestamp = p.ScreenshotReceivedAt ?? new DateTimeOffset(p.CreatedAt, TimeSpan.Zero),
                    HasImg = p.ScreenshotImageData != null && p.ScreenshotImageData.Length > 0
                })
                .FirstOrDefaultAsync(cancellationToken);

            if (opMeta is { HasImg: true })
            {
                var etag = $"\"ss-op-{opMeta.Id}-{opMeta.Timestamp.Ticks}\"";
                Response.Headers.CacheControl = "private, max-age=86400";
                Response.Headers.ETag = etag;
                if (Request.Headers.IfNoneMatch.Any(v => string.Equals(v?.Trim(), etag, StringComparison.Ordinal)))
                {
                    return StatusCode(StatusCodes.Status304NotModified);
                }

                var opData = await _db.OnboardingPayments
                    .AsNoTracking()
                    .Where(p => p.Id == id)
                    .Select(p => p.ScreenshotImageData)
                    .FirstOrDefaultAsync(cancellationToken);

                if (opData is { Length: > 0 })
                {
                    return File(opData, opMeta.ScreenshotContentType ?? "image/jpeg");
                }
            }
        }

        var txMeta = await _db.PaymentTransactions
            .AsNoTracking()
            .Where(t => t.Id == id)
            .Select(t => new
            {
                t.Id,
                t.ScreenshotContentType,
                Timestamp = t.ScreenshotReceivedAt ?? new DateTimeOffset(t.PaidAt, TimeSpan.Zero),
                HasImg = t.ScreenshotImageData != null && t.ScreenshotImageData.Length > 0
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (txMeta is { HasImg: true })
        {
            var etag = $"\"ss-tx-{txMeta.Id}-{txMeta.Timestamp.Ticks}\"";
            Response.Headers.CacheControl = "private, max-age=86400";
            Response.Headers.ETag = etag;
            if (Request.Headers.IfNoneMatch.Any(v => string.Equals(v?.Trim(), etag, StringComparison.Ordinal)))
            {
                return StatusCode(StatusCodes.Status304NotModified);
            }

            var txData = await _db.PaymentTransactions
                .AsNoTracking()
                .Where(t => t.Id == id)
                .Select(t => t.ScreenshotImageData)
                .FirstOrDefaultAsync(cancellationToken);

            if (txData is { Length: > 0 })
            {
                return File(txData, txMeta.ScreenshotContentType ?? "image/jpeg");
            }
        }

        return NotFound();
    }

    [HttpPost("{id:int}/verify-screenshot")]
    [Authorize(Roles = "SuperAdmin,PgOwner,PgManager")]
    public async Task<IActionResult> VerifyScreenshot(
        int id,
        [FromBody] VerifyScreenshotRequest? request,
        CancellationToken cancellationToken)
    {
        var sourceType = request?.SourceType?.Trim();
        var utr = string.IsNullOrWhiteSpace(request?.UtrReference) ? null : request!.UtrReference!.Trim();
        var now = DateTime.UtcNow;
        var nowOffset = DateTimeOffset.UtcNow;
        var approverId = _tenantContext.CurrentUserId;
        var approverName = approverId.HasValue
            ? await _db.Users.AsNoTracking().Where(u => u.Id == approverId.Value).Select(u => u.FullName).FirstOrDefaultAsync(cancellationToken)
            : null;

        if (!string.Equals(sourceType, "PaymentTransaction", StringComparison.OrdinalIgnoreCase))
        {
            var op = await _db.OnboardingPayments
                .Include(p => p.Property)
                    .ThenInclude(prop => prop.PaymentSettings)
                .Include(p => p.AdvanceBooking)
                    .ThenInclude(b => b!.Bed)
                .Include(p => p.GuestStay)
                    .ThenInclude(s => s!.Bed)
                .FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

            if (op is not null)
            {
                op.PaymentStatus = OnboardingPaymentStatus.Paid;
                op.VerificationStatus = "Paid";
                op.UtrReference = utr ?? op.UtrReference;
                op.TransactionId = op.UtrReference ?? op.TransactionId ?? $"UPI_{op.Id}_{nowOffset.ToUnixTimeSeconds()}";
                op.VerifiedByUserId = approverId;
                op.VerifiedAt = nowOffset;
                op.ApprovedByUserName = approverName;
                op.PaidDate ??= now;
                op.UpdatedAt = now;

                if (op.AdvanceBooking is not null)
                {
                    op.AdvanceBooking.PaymentStatus = AdvancePaymentStatus.Paid;
                    op.AdvanceBooking.BookingStatus = BookingStatus.Confirmed;
                    op.AdvanceBooking.VerificationStatus = "Paid";
                    if (op.AdvanceBooking.Bed is not null && op.AdvanceBooking.Bed.Status == BedStatus.Vacant)
                    {
                        op.AdvanceBooking.Bed.Status = BedStatus.Reserved;
                    }
                }

                if (op.GuestStay is not null)
                {
                    op.GuestStay.StayStatus = GuestStayStatus.Active;
                    op.GuestStay.IsActive = true;
                    if (op.GuestStay.Bed is not null)
                    {
                        op.GuestStay.Bed.Status = BedStatus.Occupied;
                    }
                }

                if (op.GuestStayId.HasValue)
                {
                    var linkedInvite = await _db.GuestOnboardingInvites
                        .IgnoreQueryFilters()
                        .FirstOrDefaultAsync(g => g.GuestStayId == op.GuestStayId.Value, cancellationToken);
                    if (linkedInvite is not null)
                    {
                        linkedInvite.OnboardingStatus = GuestOnboardingStatus.Active;
                        linkedInvite.PaidAtUtc ??= now;
                        linkedInvite.CompletedAt ??= now;
                        linkedInvite.PaymentReceivedAmount = Math.Max(linkedInvite.PaymentReceivedAmount, op.Amount);
                    }
                }

                // Auto-supersede any other stale Pending OnboardingPayments for the same PG + phone/guest/bed
                var opDigits = new string((op.GuestPhone ?? string.Empty).Where(char.IsDigit).ToArray());
                var opLast10 = opDigits.Length > 10 ? opDigits[^10..] : opDigits;
                var siblingPendingOps = await _db.OnboardingPayments
                    .IgnoreQueryFilters()
                    .Where(other =>
                        other.Id != op.Id &&
                        other.PropertyId == op.PropertyId &&
                        other.PaymentStatus == OnboardingPaymentStatus.Pending &&
                        other.VerificationStatus != "Superseded" &&
                        ((op.GuestStayId.HasValue && other.GuestStayId == op.GuestStayId) ||
                         (op.GuestUserId.HasValue && other.GuestUserId == op.GuestUserId) ||
                         (!string.IsNullOrEmpty(opLast10) &&
                          (other.GuestPhoneNormalized == opLast10 || other.GuestPhone.EndsWith(opLast10)))))
                    .ToListAsync(cancellationToken);

                foreach (var sibling in siblingPendingOps)
                {
                    sibling.VerificationStatus = "Superseded";
                    sibling.UpdatedAt = now;
                }

                await _db.SaveChangesAsync(cancellationToken);

                // If linked to an invoice, mark paid & auto-send PDF receipt
                ReceiptLinksResult? receiptResult = null;
                if (op.GuestStayId.HasValue)
                {
                    var linkedInv = await _db.RentInvoices
                        .Include(i => i.Property)
                            .ThenInclude(p => p.PaymentSettings)
                        .Include(i => i.Stay)
                            .ThenInclude(s => s.GuestUser)
                        .Include(i => i.Stay)
                            .ThenInclude(s => s.Bed)
                                .ThenInclude(b => b!.Unit)
                                    .ThenInclude(u => u.Floor)
                        .Include(i => i.PaymentTransactions)
                        .Where(i => i.StayId == op.GuestStayId.Value)
                        .OrderBy(i => i.DueDate)
                        .FirstOrDefaultAsync(cancellationToken);

                    if (linkedInv is not null)
                    {
                        linkedInv.AmountPaid = Math.Max(linkedInv.AmountPaid, linkedInv.TotalAmount);
                        linkedInv.Status = InvoiceStatus.Paid;
                        linkedInv.VerificationStatus = "Paid";
                        await _db.SaveChangesAsync(cancellationToken);
                        receiptResult = await _invoiceReceiptService.TrySendPaymentReceiptAsync(linkedInv, null, cancellationToken);
                    }
                }

                if (receiptResult is null && !string.IsNullOrWhiteSpace(op.GuestPhone))
                {
                    var msg = $"Hello {op.GuestName}, your payment of INR {op.Amount:N2} for {op.Property?.Name ?? "PG"} has been verified and marked PAID. Thank you!";
                    await _whatsAppService.SendTextMessageAsync(op.GuestPhone, msg, allowTemplateFallback: true, cancellationToken: cancellationToken);
                }

                return Ok(new
                {
                    status = "paid",
                    sourceType = "OnboardingPayment",
                    id = op.Id,
                    verificationStatus = op.VerificationStatus,
                    receiptPdfUrl = receiptResult?.ReceiptPdfUrl,
                    whatsappReceiptUrl = receiptResult?.WhatsappReceiptUrl
                });
            }
        }

        var tx = await _db.PaymentTransactions
            .Include(t => t.Invoice)
                .ThenInclude(i => i.Property)
                    .ThenInclude(p => p.PaymentSettings)
            .Include(t => t.Invoice)
                .ThenInclude(i => i.Stay)
                    .ThenInclude(s => s.GuestUser)
            .Include(t => t.Invoice)
                .ThenInclude(i => i.Stay)
                    .ThenInclude(s => s.Bed)
                        .ThenInclude(b => b!.Unit)
                            .ThenInclude(u => u.Floor)
            .Include(t => t.Invoice)
                .ThenInclude(i => i.PaymentTransactions)
            .FirstOrDefaultAsync(t => t.Id == id, cancellationToken);

        if (tx is null)
        {
            return NotFound(new { message = "Payment record not found." });
        }

        tx.ApprovalStatus = PaymentApprovalStatus.Approved;
        tx.VerificationStatus = "Paid";
        tx.UtrReference = utr ?? tx.UtrReference;
        tx.GatewayPaymentId = tx.UtrReference ?? tx.GatewayPaymentId ?? $"UPI_{tx.Id}_{nowOffset.ToUnixTimeSeconds()}";
        tx.VerifiedByUserId = approverId;
        tx.ReviewedByUserId = approverId;
        tx.ApprovedByUserName = approverName;
        tx.VerifiedAt = nowOffset;
        tx.ReviewedAt = now;

        var invoice = tx.Invoice;
        invoice.AmountPaid = Math.Min(invoice.TotalAmount, invoice.AmountPaid + tx.Amount);
        invoice.Status = invoice.AmountPaid >= invoice.TotalAmount ? InvoiceStatus.Paid : InvoiceStatus.Partial;
        invoice.VerificationStatus = invoice.Status == InvoiceStatus.Paid ? "Paid" : "Partial";

        if (invoice.Stay is not null && invoice.Stay.StayStatus == GuestStayStatus.PendingVerification)
        {
            invoice.Stay.StayStatus = GuestStayStatus.Active;
            invoice.Stay.IsActive = true;
            if (invoice.Stay.Bed is not null)
            {
                invoice.Stay.Bed.Status = BedStatus.Occupied;
            }
        }

        var invInvite = await _db.GuestOnboardingInvites
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(g => g.InitialInvoiceId == invoice.Id || g.GuestStayId == invoice.StayId, cancellationToken);
        if (invInvite is not null && invInvite.OnboardingStatus != GuestOnboardingStatus.Active)
        {
            invInvite.OnboardingStatus = GuestOnboardingStatus.Active;
            invInvite.PaidAtUtc ??= now;
            invInvite.CompletedAt ??= now;
            invInvite.PaymentReceivedAmount = Math.Max(invInvite.PaymentReceivedAmount, tx.Amount);
        }

        await _db.SaveChangesAsync(cancellationToken);

        var receipt = await _invoiceReceiptService.TrySendPaymentReceiptAsync(invoice, null, cancellationToken);

        return Ok(new
        {
            status = "paid",
            sourceType = "PaymentTransaction",
            id = tx.Id,
            invoiceId = invoice.Id,
            verificationStatus = tx.VerificationStatus,
            receiptPdfUrl = receipt.ReceiptPdfUrl,
            whatsappReceiptUrl = receipt.WhatsappReceiptUrl
        });
    }

    [HttpPost("{id:int}/reject-screenshot")]
    [Authorize(Roles = "SuperAdmin,PgOwner,PgManager")]
    public async Task<IActionResult> RejectScreenshot(
        int id,
        [FromBody] RejectScreenshotRequest? request,
        CancellationToken cancellationToken)
    {
        var sourceType = request?.SourceType?.Trim();
        var reason = string.IsNullOrWhiteSpace(request?.Reason)
            ? "Screenshot could not be verified. Please share a clearer payment screenshot."
            : request!.Reason!.Trim();

        if (!string.Equals(sourceType, "PaymentTransaction", StringComparison.OrdinalIgnoreCase))
        {
            var op = await _db.OnboardingPayments
                .Include(p => p.Property)
                .Include(p => p.AdvanceBooking)
                .FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

            if (op is not null)
            {
                op.VerificationStatus = "AwaitingScreenshot";
                op.UpdatedAt = DateTime.UtcNow;
                if (op.AdvanceBooking is not null)
                {
                    op.AdvanceBooking.VerificationStatus = "AwaitingScreenshot";
                }
                await _db.SaveChangesAsync(cancellationToken);

                if (!string.IsNullOrWhiteSpace(op.GuestPhone))
                {
                    var reply = $"Hello {op.GuestName}, we could not verify your payment screenshot for {op.Property?.Name ?? "PG"} (INR {op.Amount:N2}). Reason: {reason}. Please share a clearer payment screenshot in this same WhatsApp chat.";
                    await _whatsAppService.SendTextMessageAsync(op.GuestPhone, reply, allowTemplateFallback: true, cancellationToken: cancellationToken);
                }

                return Ok(new { status = "rejected", verificationStatus = op.VerificationStatus, sourceType = "OnboardingPayment", id = op.Id });
            }
        }

        var tx = await _db.PaymentTransactions
            .Include(t => t.Invoice)
                .ThenInclude(i => i.Property)
            .Include(t => t.Invoice)
                .ThenInclude(i => i.Stay)
                    .ThenInclude(s => s.GuestUser)
            .FirstOrDefaultAsync(t => t.Id == id, cancellationToken);

        if (tx is null)
        {
            return NotFound(new { message = "Payment record not found." });
        }

        tx.ApprovalStatus = PaymentApprovalStatus.Rejected;
        tx.VerificationStatus = "AwaitingScreenshot";
        tx.RejectionReason = reason;
        tx.ReviewedByUserId = _tenantContext.CurrentUserId;
        tx.ReviewedAt = DateTime.UtcNow;
        tx.Invoice.VerificationStatus = "AwaitingScreenshot";
        await _db.SaveChangesAsync(cancellationToken);

        var guestPhone = tx.Invoice?.Stay?.GuestUser?.Phone;
        var guestName = tx.Invoice?.Stay?.GuestUser?.FullName ?? "Guest";
        if (!string.IsNullOrWhiteSpace(guestPhone))
        {
            var reply = $"Hello {guestName}, we could not verify your payment screenshot for {tx.Invoice?.Property?.Name ?? "PG"} (INR {tx.Amount:N2}). Reason: {reason}. Please share a clearer payment screenshot in this same WhatsApp chat.";
            await _whatsAppService.SendTextMessageAsync(guestPhone, reply, allowTemplateFallback: true, cancellationToken: cancellationToken);
        }

        return Ok(new { status = "rejected", verificationStatus = tx.VerificationStatus, sourceType = "PaymentTransaction", id = tx.Id });
    }

    internal static int? TryParseInvoiceIdFromOrderId(string? orderId)
    {
        if (string.IsNullOrWhiteSpace(orderId)) return null;
        var trimmed = orderId.Trim();
        foreach (var prefix in new[] { "INV_", "cf_inv_" })
        {
            if (trimmed.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                var rest = trimmed[prefix.Length..];
                var sepIdx = rest.IndexOf('_');
                var numPart = sepIdx > 0 ? rest[..sepIdx] : rest;
                if (int.TryParse(numPart, out var parsed) && parsed > 0)
                {
                    return parsed;
                }
            }
        }
        return null;
    }
}
