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
[Route("api/onboarding-payments")]
[Authorize]
public class OnboardingPaymentsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ITenantContext _tenantContext;
    private readonly IOnboardingPaymentService _paymentService;
    private readonly IInvoiceReceiptService _invoiceReceiptService;

    public OnboardingPaymentsController(
        AppDbContext db,
        ITenantContext tenantContext,
        IOnboardingPaymentService paymentService,
        IInvoiceReceiptService invoiceReceiptService)
    {
        _db = db;
        _tenantContext = tenantContext;
        _paymentService = paymentService;
        _invoiceReceiptService = invoiceReceiptService;
    }

    [HttpGet]
    [Authorize(Roles = "SuperAdmin,PgOwner,PgManager")]
    public async Task<ActionResult<List<OnboardingPaymentDto>>> GetPayments(
        [FromQuery] int? propertyId = null,
        [FromQuery] OnboardingPaymentStatus? status = null,
        [FromQuery] OnboardingPaymentMode? mode = null,
        [FromQuery] OnboardingPaymentType? type = null)
    {
        if (propertyId.HasValue &&
            _tenantContext.RestrictToAssignedProperties &&
            !_tenantContext.AssignedPropertyIds.Contains(propertyId.Value))
        {
            return Forbid();
        }

        var query = _db.OnboardingPayments
            .AsNoTracking()
            .Include(op => op.Property)
            .AsQueryable();

        if (propertyId.HasValue)
        {
            query = query.Where(op => op.PropertyId == propertyId.Value);
        }

        if (status.HasValue)
        {
            query = query.Where(op => op.PaymentStatus == status.Value);
        }

        if (mode.HasValue)
        {
            query = query.Where(op => op.PaymentMode == mode.Value);
        }

        if (type.HasValue)
        {
            query = query.Where(op => op.PaymentType == type.Value);
        }

        var payments = await query
            .OrderByDescending(op => op.CreatedAt)
            .Take(200)
            .Select(DomainMappers.OnboardingPaymentProjection)
            .ToListAsync();

        return Ok(payments);
    }

    [HttpGet("my")]
    [Authorize(Roles = "Guest")]
    public async Task<ActionResult<List<OnboardingPaymentDto>>> GetMyPayments()
    {
        var guestUserId = _tenantContext.CurrentUserId!.Value;
        var guestUser = await _db.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == guestUserId);

        if (guestUser is null)
        {
            return Unauthorized();
        }

        var normalizedGuestDigits = NormalizeLastTenDigits(guestUser.Phone);
        var guestEmailLower = (guestUser.Email ?? string.Empty).Trim().ToLowerInvariant();

        var candidates = await _db.OnboardingPayments
            .AsNoTracking()
            .OrderByDescending(op => op.CreatedAt)
            .Take(200)
            .Select(DomainMappers.OnboardingPaymentProjection)
            .ToListAsync();

        var matched = candidates
            .Where(op =>
                op.GuestUserId == guestUserId ||
                (!string.IsNullOrWhiteSpace(op.GuestEmail) &&
                 string.Equals(op.GuestEmail.Trim(), guestEmailLower, StringComparison.OrdinalIgnoreCase)) ||
                (!string.IsNullOrEmpty(normalizedGuestDigits) &&
                 NormalizeLastTenDigits(op.GuestPhone) == normalizedGuestDigits))
            .ToList();

        return Ok(matched);
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<OnboardingPaymentDto>> GetPayment(int id)
    {
        var paymentDto = await _db.OnboardingPayments
            .AsNoTracking()
            .Where(op => op.Id == id)
            .Select(DomainMappers.OnboardingPaymentProjection)
            .FirstOrDefaultAsync();

        if (paymentDto is null)
        {
            return NotFound(new { message = "Payment record not found in your scope." });
        }

        if (_tenantContext.CurrentRole == UserRole.Guest)
        {
            var paymentEntity = await _db.OnboardingPayments
                .AsNoTracking()
                .Where(op => op.Id == id)
                .Select(op => new OnboardingPayment
                {
                    Id = op.Id,
                    GuestUserId = op.GuestUserId,
                    GuestEmail = op.GuestEmail,
                    GuestPhone = op.GuestPhone
                })
                .FirstOrDefaultAsync();
            if (paymentEntity is null || !await IsOwnedByCurrentGuestAsync(paymentEntity))
            {
                return Forbid();
            }
        }

        return Ok(paymentDto);
    }

    [HttpPost("{id:int}/verify")]
    public async Task<ActionResult<OnboardingPaymentVerifyResultDto>> VerifyPaymentStatus(int id)
    {
        var payment = await _db.OnboardingPayments
            .Include(op => op.Property)
            .FirstOrDefaultAsync(op => op.Id == id);

        if (payment is null)
        {
            return NotFound(new { message = "Payment record not found in your scope." });
        }

        if (_tenantContext.CurrentRole == UserRole.Guest && !await IsOwnedByCurrentGuestAsync(payment))
        {
            return Forbid();
        }

        try
        {
            var outcome = await _paymentService.VerifyCashfreeLinkAsync(payment);
            return Ok(new OnboardingPaymentVerifyResultDto(
                outcome.ResultStatus,
                outcome.CashfreeLinkStatus,
                DomainMappers.ToOnboardingPaymentDto(outcome.Payment)));
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("{id:int}/mark-cash-paid")]
    [Authorize(Roles = "SuperAdmin,PgOwner,PgManager")]
    public async Task<ActionResult<OnboardingPaymentDto>> MarkCashPaid(
        int id,
        [FromBody] MarkOnboardingCashPaidRequest? request = null)
    {
        var payment = await _db.OnboardingPayments
            .Include(op => op.Property)
            .FirstOrDefaultAsync(op => op.Id == id);

        if (payment is null)
        {
            return NotFound(new { message = "Payment record not found in your scope." });
        }

        if (payment.PaymentStatus == OnboardingPaymentStatus.Paid)
        {
            return Ok(DomainMappers.ToOnboardingPaymentDto(payment));
        }

        try
        {
            var approverId = _tenantContext.CurrentUserId;
            var approverName = approverId.HasValue
                ? await _db.Users.AsNoTracking().Where(u => u.Id == approverId.Value).Select(u => u.FullName).FirstOrDefaultAsync()
                : null;

            payment.VerificationStatus = "Paid";
            payment.VerifiedByUserId = approverId;
            payment.VerifiedAt = DateTimeOffset.UtcNow;
            payment.ApprovedByUserName = approverName;

            var updated = await _paymentService.MarkCashPaidAsync(payment, request?.TransactionId);

            // Auto-supersede any other stale Pending OnboardingPayments for the same PG + phone/guest/stay
            var payDigits = new string((updated.GuestPhone ?? string.Empty).Where(char.IsDigit).ToArray());
            var payLast10 = payDigits.Length > 10 ? payDigits[^10..] : payDigits;
            var siblingPendingOps = await _db.OnboardingPayments
                .IgnoreQueryFilters()
                .Where(other =>
                    other.Id != updated.Id &&
                    other.PropertyId == updated.PropertyId &&
                    other.PaymentStatus == OnboardingPaymentStatus.Pending &&
                    other.VerificationStatus != "Superseded" &&
                    ((updated.GuestStayId.HasValue && other.GuestStayId == updated.GuestStayId) ||
                     (updated.GuestUserId.HasValue && other.GuestUserId == updated.GuestUserId) ||
                     (!string.IsNullOrEmpty(payLast10) &&
                      (other.GuestPhoneNormalized == payLast10 || other.GuestPhone.EndsWith(payLast10)))))
                .ToListAsync();

            foreach (var sibling in siblingPendingOps)
            {
                sibling.VerificationStatus = "Superseded";
                sibling.UpdatedAt = DateTime.UtcNow;
            }
            if (siblingPendingOps.Count > 0)
            {
                await _db.SaveChangesAsync();
            }

            if (updated.GuestStayId.HasValue)
            {
                var stay = await _db.GuestStays
                    .Include(s => s.Bed)
                    .FirstOrDefaultAsync(s => s.Id == updated.GuestStayId.Value);
                if (stay is not null)
                {
                    stay.StayStatus = GuestStayStatus.Active;
                    stay.IsActive = true;
                    if (stay.Bed is not null) stay.Bed.Status = BedStatus.Occupied;
                }

                var linkedInvite = await _db.GuestOnboardingInvites
                    .IgnoreQueryFilters()
                    .FirstOrDefaultAsync(g => g.GuestStayId == updated.GuestStayId.Value);
                if (linkedInvite is not null)
                {
                    linkedInvite.OnboardingStatus = GuestOnboardingStatus.Active;
                    linkedInvite.PaidAtUtc ??= DateTime.UtcNow;
                    linkedInvite.CompletedAt ??= DateTime.UtcNow;
                    if (linkedInvite.InitialInvoiceId.HasValue)
                    {
                        var inv = await _db.RentInvoices
                            .Include(i => i.Property)
                                .ThenInclude(p => p.PaymentSettings)
                            .Include(i => i.Stay)
                                .ThenInclude(s => s.GuestUser)
                            .Include(i => i.Stay)
                                .ThenInclude(s => s.Bed)
                                    .ThenInclude(b => b!.Unit)
                                        .ThenInclude(u => u.Floor)
                            .Include(i => i.PaymentTransactions)
                            .FirstOrDefaultAsync(i => i.Id == linkedInvite.InitialInvoiceId.Value);
                        if (inv is not null)
                        {
                            inv.AmountPaid = inv.TotalAmount;
                            inv.Status = InvoiceStatus.Paid;
                            inv.VerificationStatus = "Paid";
                            await _db.SaveChangesAsync();
                            await _invoiceReceiptService.TrySendPaymentReceiptAsync(inv, null);
                        }
                    }
                    else
                    {
                        await _db.SaveChangesAsync();
                    }
                }
            }

            return Ok(DomainMappers.ToOnboardingPaymentDto(updated));
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("{id:int}/send-reminder")]
    [Authorize(Roles = "SuperAdmin,PgOwner,PgManager")]
    public async Task<ActionResult<WhatsAppDispatchResponseDto>> SendReminder(
        int id,
        [FromBody] SendOnboardingPaymentReminderRequest? request = null)
    {
        var payment = await _db.OnboardingPayments
            .Include(op => op.Property)
            .FirstOrDefaultAsync(op => op.Id == id);

        if (payment is null)
        {
            return NotFound(new { message = "Payment record not found in your scope." });
        }

        if (payment.PaymentStatus == OnboardingPaymentStatus.Paid)
        {
            return BadRequest(new { message = "This payment is already marked Paid." });
        }

        var result = await _paymentService.SendPaymentReminderAsync(
            payment,
            request?.AllowTemplateFallback,
            request?.TemplateName,
            request?.LanguageCode,
            request?.ReturnUrl);

        return Ok(result);
    }

    [HttpPost("send-due-reminders")]
    [Authorize(Roles = "SuperAdmin,PgOwner,PgManager")]
    public async Task<ActionResult<PendingPaymentRemindersBatchResultDto>> SendDueReminders(
        [FromBody] SendDueOnboardingRemindersRequest? request = null)
    {
        if (request?.PropertyId is not null &&
            _tenantContext.RestrictToAssignedProperties &&
            !_tenantContext.AssignedPropertyIds.Contains(request.PropertyId.Value))
        {
            return Forbid();
        }

        var result = await _paymentService.SendPendingDueRemindersAsync(
            request?.PropertyId,
            request?.Mode,
            request?.Type,
            request?.AllowTemplateFallback);

        return Ok(result);
    }

    [HttpPost("sync-pending")]
    public async Task<ActionResult<SyncPendingOnboardingPaymentsResultDto>> SyncPendingPayments(
        [FromQuery] int? propertyId = null)
    {
        if (propertyId.HasValue &&
            _tenantContext.RestrictToAssignedProperties &&
            !_tenantContext.AssignedPropertyIds.Contains(propertyId.Value))
        {
            return Forbid();
        }

        if (_tenantContext.CurrentRole == UserRole.Guest)
        {
            var guestUserId = _tenantContext.CurrentUserId!.Value;
            var guestUser = await _db.Users
                .AsNoTracking()
                .FirstOrDefaultAsync(u => u.Id == guestUserId);

            if (guestUser is null)
            {
                return Unauthorized();
            }

            var guestResult = await _paymentService.SyncPendingOnlinePaymentsAsync(
                propertyId: null,
                guestUserId: guestUserId,
                guestPhone: guestUser.Phone,
                guestEmail: guestUser.Email);

            return Ok(guestResult);
        }

        var result = await _paymentService.SyncPendingOnlinePaymentsAsync(propertyId);
        return Ok(result);
    }

    [HttpPost("cashfree/sync-return")]
    [AllowAnonymous]
    public async Task<ActionResult<OnboardingPaymentVerifyResultDto>> SyncCashfreeReturn(
        [FromBody] SyncCashfreeReturnRequest request)
    {
        var linkId = request.LinkId.Trim();
        var payment = await _db.OnboardingPayments
            .IgnoreQueryFilters()
            .Include(op => op.Property)
            .FirstOrDefaultAsync(op => op.CashfreeLinkId == linkId);

        if (payment is null)
        {
            return NotFound(new { message = "Matching payment record not found for this Cashfree link ID." });
        }

        try
        {
            var outcome = await _paymentService.VerifyCashfreeLinkAsync(payment);
            var dto = DomainMappers.ToOnboardingPaymentDto(outcome.Payment);
            var maskedDto = dto with
            {
                GuestPhone = OnboardingSecurityHelper.MaskPhone(dto.GuestPhone),
                GuestEmail = null
            };
            return Ok(new OnboardingPaymentVerifyResultDto(
                outcome.ResultStatus,
                outcome.CashfreeLinkStatus,
                maskedDto));
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    private async Task<bool> IsOwnedByCurrentGuestAsync(OnboardingPayment payment)
    {
        var guestUserId = _tenantContext.CurrentUserId;
        if (!guestUserId.HasValue)
        {
            return false;
        }

        if (payment.GuestUserId == guestUserId.Value)
        {
            return true;
        }

        var guestUser = await _db.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == guestUserId.Value);

        if (guestUser is null)
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(payment.GuestEmail) &&
            !string.IsNullOrWhiteSpace(guestUser.Email) &&
            string.Equals(payment.GuestEmail.Trim(), guestUser.Email.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var guestDigits = NormalizeLastTenDigits(guestUser.Phone);
        return !string.IsNullOrEmpty(guestDigits) &&
               NormalizeLastTenDigits(payment.GuestPhone) == guestDigits;
    }

    private static string NormalizeLastTenDigits(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone))
        {
            return string.Empty;
        }

        var digits = new string(phone.Where(char.IsDigit).ToArray());
        return digits.Length >= 10 ? digits[^10..] : digits;
    }
}
