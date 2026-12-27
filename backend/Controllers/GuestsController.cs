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
[Route("api/[controller]")]
[Authorize]
public class GuestsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ITenantContext _tenantContext;
    private readonly IGuestCheckInService _checkInService;
    private readonly IPrivateFileStorageService _fileStorage;

    public GuestsController(
        AppDbContext db,
        ITenantContext tenantContext,
        IGuestCheckInService checkInService,
        IPrivateFileStorageService fileStorage)
    {
        _db = db;
        _tenantContext = tenantContext;
        _checkInService = checkInService;
        _fileStorage = fileStorage;
    }

    [HttpGet]
    [Authorize(Roles = "SuperAdmin,PgOwner,PgManager")]
    public async Task<ActionResult<List<GuestListItemDto>>> GetGuests(
        [FromQuery] int? propertyId = null,
        [FromQuery] bool? activeOnly = null,
        [FromQuery] string? search = null)
    {
        if (propertyId.HasValue &&
            _tenantContext.RestrictToAssignedProperties &&
            !_tenantContext.AssignedPropertyIds.Contains(propertyId.Value))
        {
            return Forbid();
        }

        var query = _db.Users
            .AsNoTracking()
            .Where(u => u.Role == UserRole.Guest)
            .Include(u => u.GuestStays.Where(s => s.IsActive))
                .ThenInclude(s => s.Property)
            .Include(u => u.GuestStays.Where(s => s.IsActive))
                .ThenInclude(s => s.Bed)
                    .ThenInclude(b => b.Unit)
            .AsQueryable();

        if (_tenantContext.IsSuperAdmin)
        {
            if (_tenantContext.EffectiveOwnerId.HasValue)
            {
                var ownerId = _tenantContext.EffectiveOwnerId.Value;
                query = query.Where(u => u.ParentOwnerId == ownerId);
            }
        }
        else if (_tenantContext.CurrentRole == UserRole.PgOwner)
        {
            var ownerId = _tenantContext.CurrentUserId!.Value;
            query = query.Where(u => u.ParentOwnerId == ownerId);
        }
        else if (_tenantContext.CurrentRole == UserRole.PgManager)
        {
            var ownerId = _tenantContext.EffectiveOwnerId;
            var allowedPropIds = _tenantContext.AssignedPropertyIds;

            query = query.Where(u =>
                u.ParentOwnerId == ownerId &&
                ((u.PropertyId.HasValue && allowedPropIds.Contains(u.PropertyId.Value)) ||
                 u.GuestStays.Any(s => allowedPropIds.Contains(s.PropertyId))));
        }

        if (propertyId.HasValue)
        {
            query = query.Where(u =>
                u.PropertyId == propertyId.Value ||
                u.GuestStays.Any(s => s.IsActive && s.PropertyId == propertyId.Value));
        }

        if (activeOnly == true)
        {
            query = query.Where(u => u.IsActive && u.GuestStays.Any(s => s.IsActive));
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(u =>
                u.FullName.ToLower().Contains(term) ||
                (u.Email != null && u.Email.ToLower().Contains(term)) ||
                u.Phone.Contains(term));
        }

        var guests = await query
            .OrderByDescending(u => u.CreatedAt)
            .ToListAsync();

        var result = guests.Select(g =>
        {
            var activeStay = g.GuestStays.FirstOrDefault(s => s.IsActive);
            return new GuestListItemDto(
                g.Id,
                g.FullName,
                g.Email ?? string.Empty,
                g.Phone,
                g.ParentOwnerId,
                g.PropertyId,
                g.DateOfBirth,
                g.IsActive,
                g.CreatedAt,
                activeStay is null ? null : DomainMappers.ToGuestStayDto(activeStay));
        }).ToList();

        return Ok(result);
    }

    [HttpGet("{id:int}")]
    [Authorize(Roles = "SuperAdmin,PgOwner,PgManager")]
    public async Task<ActionResult<GuestDetailDto>> GetGuest(int id)
    {
        var guest = await _db.Users
            .AsNoTracking()
            .Where(u => u.Id == id && u.Role == UserRole.Guest)
            .Include(u => u.ScopedProperty)
            .Include(u => u.GuestStays)
                .ThenInclude(s => s.Property)
            .Include(u => u.GuestStays)
                .ThenInclude(s => s.Bed)
                    .ThenInclude(b => b!.Unit)
            .FirstOrDefaultAsync();

        if (guest is null)
        {
            return NotFound(new { message = "Guest not found in your scope." });
        }

        if (_tenantContext.IsSuperAdmin)
        {
            if (_tenantContext.EffectiveOwnerId.HasValue && guest.ParentOwnerId != _tenantContext.EffectiveOwnerId.Value)
            {
                return Forbid();
            }
        }
        else if (_tenantContext.CurrentRole == UserRole.PgOwner)
        {
            if (guest.ParentOwnerId != _tenantContext.CurrentUserId)
            {
                return Forbid();
            }
        }
        else if (_tenantContext.CurrentRole == UserRole.PgManager)
        {
            var ownerId = _tenantContext.EffectiveOwnerId;
            var allowedPropIds = _tenantContext.AssignedPropertyIds;
            var inScope = guest.ParentOwnerId == ownerId &&
                ((guest.PropertyId.HasValue && allowedPropIds.Contains(guest.PropertyId.Value)) ||
                 guest.GuestStays.Any(s => allowedPropIds.Contains(s.PropertyId)));
            if (!inScope)
            {
                return Forbid();
            }
        }

        foreach (var stay in guest.GuestStays)
        {
            stay.GuestUser = guest;
        }

        var orderedStays = guest.GuestStays
            .OrderByDescending(s => s.IsActive)
            .ThenByDescending(s => s.CheckInDate)
            .ThenByDescending(s => s.Id)
            .ToList();

        var activeStay = orderedStays.FirstOrDefault(s => s.IsActive)
            ?? orderedStays.FirstOrDefault(s => s.StayStatus == GuestStayStatus.PendingVerification);

        var stayIds = orderedStays.Select(s => s.Id).ToList();

        var rawInvoices = stayIds.Count == 0
            ? new List<PgManagement.Api.Domain.Entities.RentInvoice>()
            : await _db.RentInvoices
                .AsNoTracking()
                .Include(i => i.Property)
                .Include(i => i.Stay)
                    .ThenInclude(s => s.GuestUser)
                .Include(i => i.Stay)
                    .ThenInclude(s => s.Bed)
                        .ThenInclude(b => b!.Unit)
                .Where(i => stayIds.Contains(i.StayId))
                .OrderByDescending(i => i.BillingMonth)
                .ThenByDescending(i => i.Id)
                .ToListAsync();

        var invoiceIds = rawInvoices.Select(i => i.Id).ToList();
        var txLookup = invoiceIds.Count == 0
            ? new Dictionary<int, List<PaymentTransactionDto>>()
            : (await _db.PaymentTransactions
                .AsNoTracking()
                .Where(pt => invoiceIds.Contains(pt.InvoiceId))
                .OrderByDescending(pt => pt.PaidAt)
                .Select(DomainMappers.PaymentTransactionProjection)
                .ToListAsync())
                .GroupBy(pt => pt.InvoiceId)
                .ToDictionary(g => g.Key, g => g.ToList());

        var invoices = rawInvoices
            .Select(i => DomainMappers.ToRentInvoiceDto(
                i,
                txLookup.TryGetValue(i.Id, out var txs) ? txs : new List<PaymentTransactionDto>()))
            .ToList();

        var onboardingPayments = await _db.OnboardingPayments
            .AsNoTracking()
            .Where(p => p.GuestUserId == guest.Id || (p.GuestStayId.HasValue && stayIds.Contains(p.GuestStayId.Value)))
            .OrderByDescending(p => p.CreatedAt)
            .Select(DomainMappers.OnboardingPaymentProjection)
            .ToListAsync();

        var communications = (await _db.CommunicationLogs
            .AsNoTracking()
            .Include(l => l.Property)
            .Where(l => l.GuestId == guest.Id)
            .OrderByDescending(l => l.SentAt)
            .Take(20)
            .ToListAsync())
            .Select(l => DomainMappers.ToCommunicationLogDto(
                l,
                l.Property?.Name ?? string.Empty,
                guest.FullName,
                guest.Phone,
                guest.Email ?? string.Empty))
            .ToList();

        return Ok(new GuestDetailDto(
            guest.Id,
            guest.FullName,
            guest.Email ?? string.Empty,
            guest.Phone,
            guest.ParentOwnerId,
            guest.PropertyId,
            guest.ScopedProperty?.Name ?? activeStay?.Property?.Name,
            guest.DateOfBirth,
            guest.IsActive,
            guest.CreatedAt,
            activeStay is null ? null : DomainMappers.ToGuestStayDto(activeStay),
            orderedStays.Select(DomainMappers.ToGuestStayDto).ToList(),
            invoices,
            onboardingPayments,
            communications));
    }

    [HttpGet("my-stay")]
    [Authorize(Roles = "Guest")]
    public async Task<ActionResult<List<GuestStayDto>>> GetMyStays()
    {
        var guestUserId = _tenantContext.CurrentUserId!.Value;

        var stays = await _db.GuestStays
            .AsNoTracking()
            .Include(s => s.Property)
            .Include(s => s.Bed)
                .ThenInclude(b => b.Unit)
            .Include(s => s.GuestUser)
            .Where(s => s.GuestUserId == guestUserId)
            .OrderByDescending(s => s.IsActive)
            .ThenByDescending(s => s.CheckInDate)
            .ToListAsync();

        return Ok(stays.Select(DomainMappers.ToGuestStayDto).ToList());
    }

    [HttpPut("my-profile")]
    [Authorize(Roles = "Guest")]
    public async Task<ActionResult<object>> UpdateMyProfile([FromBody] UpdateGuestProfileRequest request)
    {
        var guestUserId = _tenantContext.CurrentUserId!.Value;
        var user = await _db.Users
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(u => u.Id == guestUserId);

        if (user is null)
        {
            return NotFound(new { message = "Guest account not found." });
        }

        var normalizedEmail = request.Email.Trim().ToLowerInvariant();
        if (!string.Equals(user.Email, normalizedEmail, StringComparison.OrdinalIgnoreCase))
        {
            var emailTaken = await _db.Users
                .IgnoreQueryFilters()
                .AnyAsync(u => u.Id != user.Id && u.Email != null && u.Email.ToLower() == normalizedEmail);
            if (emailTaken)
            {
                return Conflict(new { message = "Another account already uses this email address." });
            }
            user.Email = normalizedEmail;
        }

        user.Phone = request.Phone.Trim();

        var activeStay = await _db.GuestStays
            .Include(s => s.Property)
            .Include(s => s.Bed)
                .ThenInclude(b => b!.Unit)
            .Include(s => s.GuestUser)
            .Where(s => s.GuestUserId == guestUserId && s.IsActive)
            .OrderByDescending(s => s.CheckInDate)
            .FirstOrDefaultAsync();

        if (activeStay is not null)
        {
            activeStay.EmergencyContactName = string.IsNullOrWhiteSpace(request.EmergencyContactName)
                ? null
                : request.EmergencyContactName.Trim();
            activeStay.EmergencyContactPhone = string.IsNullOrWhiteSpace(request.EmergencyContactPhone)
                ? null
                : request.EmergencyContactPhone.Trim();
            activeStay.IdProofType = string.IsNullOrWhiteSpace(request.IdProofType)
                ? activeStay.IdProofType
                : request.IdProofType.Trim();
            activeStay.IdProofNumber = string.IsNullOrWhiteSpace(request.IdProofNumber)
                ? activeStay.IdProofNumber
                : request.IdProofNumber.Trim();
            if (!string.IsNullOrWhiteSpace(request.IdProofBase64))
            {
                try
                {
                    activeStay.IdProofFileKey = await _fileStorage.SaveIdProofFromDataUrlAsync(
                        activeStay.PgOwnerId,
                        request.IdProofBase64);
                    activeStay.IdProofUrl = null;
                }
                catch (InvalidOperationException ex)
                {
                    return BadRequest(new { message = ex.Message });
                }
            }
            else if (!string.IsNullOrWhiteSpace(request.IdProofFileKey))
            {
                var trimmedKey = request.IdProofFileKey.Trim().Replace('\\', '/').TrimStart('/');
                if (!trimmedKey.StartsWith($"{activeStay.PgOwnerId}/", StringComparison.Ordinal))
                {
                    return BadRequest(new { message = "Invalid ID proof file key for this stay." });
                }
                activeStay.IdProofFileKey = trimmedKey;
                activeStay.IdProofUrl = null;
            }
            else if (!string.IsNullOrWhiteSpace(request.IdProofUrl))
            {
                var trimmedUrl = request.IdProofUrl.Trim();
                if (!Uri.TryCreate(trimmedUrl, UriKind.Absolute, out var uri) ||
                    (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
                {
                    return BadRequest(new { message = "External ID proof URL must be a valid http(s) URL." });
                }
                activeStay.IdProofUrl = trimmedUrl;
            }
        }

        await _db.SaveChangesAsync();

        return Ok(new
        {
            message = "Profile and KYC details updated successfully.",
            phone = user.Phone,
            email = user.Email,
            stay = activeStay is null ? null : DomainMappers.ToGuestStayDto(activeStay)
        });
    }

    [HttpGet("stays")]
    [Authorize(Roles = "SuperAdmin,PgOwner,PgManager")]
    public async Task<ActionResult<List<GuestStayDto>>> GetStays(
        [FromQuery] int? propertyId = null,
        [FromQuery] bool? isActive = null)
    {
        if (propertyId.HasValue &&
            _tenantContext.RestrictToAssignedProperties &&
            !_tenantContext.AssignedPropertyIds.Contains(propertyId.Value))
        {
            return Forbid();
        }

        var query = _db.GuestStays
            .AsNoTracking()
            .Include(s => s.Property)
            .Include(s => s.Bed)
                .ThenInclude(b => b.Unit)
            .Include(s => s.GuestUser)
            .AsQueryable();

        if (propertyId.HasValue)
        {
            query = query.Where(s => s.PropertyId == propertyId.Value);
        }

        if (isActive.HasValue)
        {
            query = query.Where(s => s.IsActive == isActive.Value);
        }

        var stays = await query
            .OrderByDescending(s => s.IsActive)
            .ThenByDescending(s => s.CheckInDate)
            .ToListAsync();

        return Ok(stays.Select(DomainMappers.ToGuestStayDto).ToList());
    }

    [HttpGet("stays/{stayId:int}")]
    [Authorize(Roles = "SuperAdmin,PgOwner,PgManager,Guest")]
    public async Task<ActionResult<GuestStayDto>> GetStay(int stayId)
    {
        var stay = await _db.GuestStays
            .AsNoTracking()
            .Include(s => s.Property)
            .Include(s => s.Bed)
                .ThenInclude(b => b.Unit)
            .Include(s => s.GuestUser)
            .FirstOrDefaultAsync(s => s.Id == stayId);

        if (stay is null)
        {
            return NotFound(new { message = "Guest stay not found in your scope." });
        }

        if (_tenantContext.CurrentRole == UserRole.Guest && stay.GuestUserId != _tenantContext.CurrentUserId)
        {
            return Forbid();
        }

        return Ok(DomainMappers.ToGuestStayDto(stay));
    }

    [HttpPost("check-in")]
    [Authorize(Roles = "SuperAdmin,PgOwner,PgManager")]
    public async Task<ActionResult<GuestStayDto>> CheckIn([FromBody] GuestCheckInRequest request)
    {
        var result = await _checkInService.CheckInAsync(request);
        if (!result.Success)
        {
            return StatusCode(result.StatusCode, new { message = result.ErrorMessage });
        }

        return CreatedAtAction(nameof(GetStay), new { stayId = result.Stay!.Id }, result.Stay);
    }

    [HttpPost("stays/{stayId:int}/check-out")]
    [Authorize(Roles = "SuperAdmin,PgOwner,PgManager")]
    public async Task<ActionResult<GuestStayDto>> CheckOut(
        int stayId,
        [FromBody] GuestCheckOutRequest? request = null)
    {
        await using var transaction = await _db.Database.BeginTransactionAsync();

        var stay = await _db.GuestStays
            .Include(s => s.Property)
                .ThenInclude(p => p.PaymentSettings)
            .Include(s => s.Bed)
                .ThenInclude(b => b.Unit)
            .Include(s => s.GuestUser)
            .FirstOrDefaultAsync(s => s.Id == stayId);

        if (stay is null)
        {
            return NotFound(new { message = "Guest stay not found in your scope." });
        }

        if (!stay.IsActive)
        {
            return BadRequest(new { message = "Guest stay is already checked out." });
        }

        var settlementMode = (request?.SettlementMode ?? "RefundAndCheckOut").Trim();
        var approverId = _tenantContext.CurrentUserId;
        var approverName = approverId.HasValue
            ? await _db.Users.AsNoTracking().Where(u => u.Id == approverId.Value).Select(u => u.FullName).FirstOrDefaultAsync()
            : null;
        var nowUtc = DateTime.UtcNow;

        if (string.Equals(settlementMode, "AdjustCurrentBill", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(settlementMode, "AdjustNextMonthBill", StringComparison.OrdinalIgnoreCase))
        {
            if (stay.DepositPaid <= 0m)
            {
                return BadRequest(new { message = "No security deposit is held on this stay to adjust." });
            }

            RentInvoice? targetInvoice;
            if (string.Equals(settlementMode, "AdjustCurrentBill", StringComparison.OrdinalIgnoreCase))
            {
                targetInvoice = await _db.RentInvoices
                    .Where(i => i.StayId == stay.Id && i.Status != InvoiceStatus.Paid && i.AmountPaid < i.TotalAmount)
                    .OrderBy(i => i.DueDate)
                    .ThenBy(i => i.Id)
                    .FirstOrDefaultAsync();

                if (targetInvoice is null)
                {
                    return BadRequest(new { message = "No open/unpaid invoice found for the current month." });
                }
            }
            else
            {
                var nextDue = stay.NextDueDate == default
                    ? DateOnly.FromDateTime(nowUtc.AddMinutes(330)).AddMonths(1)
                    : stay.NextDueDate;
                var nextMonthKey = nextDue.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture);
                targetInvoice = await _db.RentInvoices
                    .Where(i => i.StayId == stay.Id && i.BillingMonth == nextMonthKey)
                    .OrderByDescending(i => i.Id)
                    .FirstOrDefaultAsync();

                if (targetInvoice is null)
                {
                    targetInvoice = new RentInvoice
                    {
                        PgOwnerId = stay.PgOwnerId,
                        PropertyId = stay.PropertyId,
                        StayId = stay.Id,
                        BillingMonth = nextMonthKey,
                        BaseRent = stay.AgreedMonthlyRent,
                        ElectricityCharges = 0m,
                        OtherCharges = 0m,
                        LateFee = 0m,
                        Discount = 0m,
                        TotalAmount = stay.AgreedMonthlyRent,
                        AmountPaid = 0m,
                        DueDate = nextDue,
                        Status = InvoiceStatus.Unpaid,
                        VerificationStatus = "Unpaid"
                    };
                    _db.RentInvoices.Add(targetInvoice);
                    await _db.SaveChangesAsync();
                }
            }

            var balanceDue = Math.Max(0m, Math.Round(targetInvoice.TotalAmount - targetInvoice.AmountPaid, 2));
            if (balanceDue <= 0m)
            {
                return BadRequest(new { message = $"Invoice #{targetInvoice.Id} ({targetInvoice.BillingMonth}) is already settled." });
            }

            var maxApplicable = Math.Min(stay.DepositPaid, balanceDue);
            var appliedAmount = request?.AppliedDepositAmount is > 0m
                ? Math.Min(maxApplicable, Math.Round(request.AppliedDepositAmount.Value, 2))
                : maxApplicable;

            stay.DepositPaid = Math.Round(stay.DepositPaid - appliedAmount, 2);
            if (!string.IsNullOrWhiteSpace(request?.CheckoutNotes))
            {
                stay.CheckoutNotes = request.CheckoutNotes.Trim();
            }

            targetInvoice.AmountPaid = Math.Round(targetInvoice.AmountPaid + appliedAmount, 2);
            if (targetInvoice.AmountPaid >= targetInvoice.TotalAmount)
            {
                targetInvoice.Status = InvoiceStatus.Paid;
                targetInvoice.VerificationStatus = "Paid";
            }
            else if (targetInvoice.AmountPaid > 0m)
            {
                targetInvoice.Status = InvoiceStatus.Partial;
            }

            _db.PaymentTransactions.Add(new PaymentTransaction
            {
                PgOwnerId = stay.PgOwnerId,
                PropertyId = stay.PropertyId,
                InvoiceId = targetInvoice.Id,
                Amount = appliedAmount,
                PaymentMode = PaymentMode.DepositAdjusted,
                PaymentMethod = "DepositAdjusted",
                VerificationStatus = "Paid",
                ApprovalStatus = PaymentApprovalStatus.Approved,
                ReviewedByUserId = approverId,
                ReviewedAt = nowUtc,
                VerifiedByUserId = approverId,
                VerifiedAt = DateTimeOffset.UtcNow,
                ApprovedByUserName = approverName,
                UtrReference = "Adjusted from Security Deposit",
                GatewayPaymentId = "Adjusted from Security Deposit",
                PaidAt = nowUtc
            });

            await _db.SaveChangesAsync();
            await transaction.CommitAsync();

            return Ok(DomainMappers.ToGuestStayDto(stay));
        }

        stay.IsActive = false;
        stay.StayStatus = GuestStayStatus.CheckedOut;
        stay.CheckOutDate = request?.CheckOutDate ?? DateOnly.FromDateTime(DateTime.UtcNow);
        var deduction = Math.Round(request?.DamageDeductionAmount ?? 0m, 2);
        var refund = request?.DepositRefundedAmount.HasValue == true
            ? Math.Round(request.DepositRefundedAmount.Value, 2)
            : Math.Max(0m, Math.Round(stay.DepositPaid - deduction, 2));
        stay.DamageDeductionAmount = deduction;
        stay.DepositRefundedAmount = refund;
        stay.CheckoutNotes = string.IsNullOrWhiteSpace(request?.CheckoutNotes) ? null : request.CheckoutNotes.Trim();

        if (stay.Bed is not null && stay.Bed.Status == BedStatus.Occupied)
        {
            stay.Bed.Status = request?.MarkBedMaintenance == true
                ? BedStatus.Maintenance
                : BedStatus.Vacant;
        }

        await _db.SaveChangesAsync();
        await transaction.CommitAsync();

        return Ok(DomainMappers.ToGuestStayDto(stay));
    }

    [HttpPost("stays/{stayId:int}/give-notice")]
    [Authorize(Roles = "SuperAdmin,PgOwner,PgManager,Guest")]
    public async Task<ActionResult<GuestStayDto>> GiveNotice(
        int stayId,
        [FromBody] GiveNoticeRequest request)
    {
        var stay = await _db.GuestStays
            .Include(s => s.Property)
            .Include(s => s.Bed)
                .ThenInclude(b => b!.Unit)
            .Include(s => s.GuestUser)
            .FirstOrDefaultAsync(s => s.Id == stayId);

        if (stay is null)
        {
            return NotFound(new { message = "Guest stay not found in your scope." });
        }

        if (_tenantContext.CurrentRole == UserRole.Guest && stay.GuestUserId != _tenantContext.CurrentUserId)
        {
            return Forbid();
        }

        if (!stay.IsActive || stay.StayStatus != GuestStayStatus.Active)
        {
            return BadRequest(new { message = "Notice can only be given for an active stay." });
        }

        var noticeDate = request.NoticeGivenDate ?? DateOnly.FromDateTime(DateTime.UtcNow);
        if (request.ExpectedCheckoutDate < noticeDate)
        {
            return BadRequest(new { message = "Expected checkout date cannot be earlier than notice date." });
        }

        stay.NoticeGivenDate = noticeDate;
        stay.ExpectedCheckoutDate = request.ExpectedCheckoutDate;

        await _db.SaveChangesAsync();

        return Ok(DomainMappers.ToGuestStayDto(stay));
    }

    [HttpGet("pending-verifications")]
    [Authorize(Roles = "SuperAdmin,PgOwner,PgManager")]
    public async Task<ActionResult<List<GuestStayDto>>> GetPendingVerifications([FromQuery] int? propertyId = null)
    {
        if (propertyId.HasValue &&
            _tenantContext.RestrictToAssignedProperties &&
            !_tenantContext.AssignedPropertyIds.Contains(propertyId.Value))
        {
            return Forbid();
        }

        var query = _db.GuestStays
            .AsNoTracking()
            .Include(s => s.Property)
            .Include(s => s.Bed)
                .ThenInclude(b => b!.Unit)
            .Include(s => s.GuestUser)
            .Where(s => s.StayStatus == GuestStayStatus.PendingVerification);

        if (propertyId.HasValue)
        {
            query = query.Where(s => s.PropertyId == propertyId.Value);
        }

        var list = await query
            .OrderByDescending(s => s.CreatedAt)
            .ToListAsync();

        return Ok(list.Select(DomainMappers.ToGuestStayDto).ToList());
    }

    [HttpPost("stays/{stayId:int}/approve-onboarding")]
    [Authorize(Roles = "SuperAdmin,PgOwner,PgManager")]
    public async Task<ActionResult<GuestStayDto>> ApproveOnboarding(
        int stayId,
        [FromBody] ApproveOnboardingRequest request)
    {
        await using var transaction = await _db.Database.BeginTransactionAsync();

        var stay = await _db.GuestStays
            .Include(s => s.Property)
            .Include(s => s.GuestUser)
            .FirstOrDefaultAsync(s => s.Id == stayId);

        if (stay is null)
        {
            return NotFound(new { message = "Onboarding request not found in your scope." });
        }

        if (stay.StayStatus != GuestStayStatus.PendingVerification)
        {
            return BadRequest(new { message = $"Stay is not pending verification (current status: {stay.StayStatus})." });
        }

        var bed = await _db.Beds
            .Include(b => b.Unit)
            .FirstOrDefaultAsync(b => b.Id == request.BedId && b.PropertyId == stay.PropertyId);

        if (bed is null)
        {
            return BadRequest(new { message = "Selected bed does not exist in this property." });
        }

        if (bed.Status != BedStatus.Vacant)
        {
            return Conflict(new { message = $"Bed '{bed.BedLabel}' is currently {bed.Status} and cannot be assigned." });
        }

        var hasOtherActiveStay = await _db.GuestStays
            .IgnoreQueryFilters()
            .AnyAsync(s => s.Id != stay.Id && s.GuestUserId == stay.GuestUserId && s.IsActive);

        if (hasOtherActiveStay)
        {
            return Conflict(new { message = "This guest already has another active stay." });
        }

        stay.BedId = bed.Id;
        stay.Bed = bed;
        stay.CheckInDate = request.CheckInDate ?? stay.CheckInDate;
        stay.AgreedMonthlyRent = request.AgreedMonthlyRent ?? bed.MonthlyRent;
        stay.DepositPaid = request.DepositPaid ?? (bed.Unit.SecurityDeposit ?? 0m);
        stay.StayStatus = GuestStayStatus.Active;
        stay.IsActive = true;

        bed.Status = BedStatus.Occupied;
        stay.GuestUser.IsActive = true;
        stay.GuestUser.PropertyId = stay.PropertyId;

        await _db.SaveChangesAsync();
        await transaction.CommitAsync();

        return Ok(DomainMappers.ToGuestStayDto(stay));
    }

    [HttpPost("stays/{stayId:int}/reject-onboarding")]
    [Authorize(Roles = "SuperAdmin,PgOwner,PgManager")]
    public async Task<ActionResult<GuestStayDto>> RejectOnboarding(int stayId)
    {
        var stay = await _db.GuestStays
            .Include(s => s.Property)
            .Include(s => s.Bed)
                .ThenInclude(b => b!.Unit)
            .Include(s => s.GuestUser)
            .FirstOrDefaultAsync(s => s.Id == stayId);

        if (stay is null)
        {
            return NotFound(new { message = "Onboarding request not found in your scope." });
        }

        if (stay.StayStatus != GuestStayStatus.PendingVerification)
        {
            return BadRequest(new { message = "Only pending verification stays can be rejected." });
        }

        stay.StayStatus = GuestStayStatus.Rejected;
        stay.IsActive = false;

        await _db.SaveChangesAsync();

        return Ok(DomainMappers.ToGuestStayDto(stay));
    }

    [HttpGet("stays/{stayId:int}/aadhaar/{side}")]
    [Authorize(Roles = "SuperAdmin,PgOwner,PgManager")]
    public async Task<IActionResult> GetAadhaarImage(int stayId, string side, CancellationToken cancellationToken)
    {
        var normalizedSide = (side ?? string.Empty).Trim().ToLowerInvariant();
        if (normalizedSide is not ("front" or "back"))
        {
            return BadRequest(new { message = "Side must be 'front' or 'back'." });
        }

        var meta = await _db.GuestStays
            .AsNoTracking()
            .Where(s => s.Id == stayId)
            .Select(s => new
            {
                s.Id,
                s.CreatedAt,
                ContentType = normalizedSide == "front" ? s.AadhaarFrontContentType : s.AadhaarBackContentType,
                HasData = normalizedSide == "front"
                    ? s.AadhaarFrontImageData != null && s.AadhaarFrontImageData.Length > 0
                    : s.AadhaarBackImageData != null && s.AadhaarBackImageData.Length > 0
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (meta is null || !meta.HasData)
        {
            return NotFound();
        }

        var etag = $"\"aadhaar-{normalizedSide}-{meta.Id}-{meta.CreatedAt.Ticks}\"";
        Response.Headers.CacheControl = "private, max-age=86400";
        Response.Headers.ETag = etag;
        if (Request.Headers.IfNoneMatch.Any(v => string.Equals(v?.Trim(), etag, StringComparison.Ordinal)))
        {
            return StatusCode(StatusCodes.Status304NotModified);
        }

        var bytes = await _db.GuestStays
            .AsNoTracking()
            .Where(s => s.Id == stayId)
            .Select(s => normalizedSide == "front" ? s.AadhaarFrontImageData : s.AadhaarBackImageData)
            .FirstOrDefaultAsync(cancellationToken);

        if (bytes is null || bytes.Length == 0)
        {
            return NotFound();
        }

        return File(bytes, meta.ContentType ?? "image/jpeg");
    }
}
