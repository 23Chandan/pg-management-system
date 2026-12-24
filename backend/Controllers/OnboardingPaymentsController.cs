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

    public OnboardingPaymentsController(
        AppDbContext db,
        ITenantContext tenantContext,
        IOnboardingPaymentService paymentService)
    {
        _db = db;
        _tenantContext = tenantContext;
        _paymentService = paymentService;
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
            var updated = await _paymentService.MarkCashPaidAsync(payment, request?.TransactionId);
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
