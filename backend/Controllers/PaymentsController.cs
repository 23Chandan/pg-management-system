using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PgManagement.Api.Data;
using PgManagement.Api.Domain.Entities;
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

    public PaymentsController(
        AppDbContext db,
        ICashfreeService cashfreeService,
        IGuestOnboardingService onboardingService)
    {
        _db = db;
        _cashfreeService = cashfreeService;
        _onboardingService = onboardingService;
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
