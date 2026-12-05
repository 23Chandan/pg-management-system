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
[AllowAnonymous]
public class PublicController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IGuestOnboardingService _onboardingService;
    private readonly ICashfreeService _cashfreeService;
    private readonly IOnlinePaymentRecorder _paymentRecorder;

    public PublicController(
        AppDbContext db,
        IGuestOnboardingService onboardingService,
        ICashfreeService cashfreeService,
        IOnlinePaymentRecorder paymentRecorder)
    {
        _db = db;
        _onboardingService = onboardingService;
        _cashfreeService = cashfreeService;
        _paymentRecorder = paymentRecorder;
    }

    [HttpGet("pgs")]
    public async Task<ActionResult<List<PublicPgListingDto>>> GetPublicDirectory(
        [FromQuery] string? city = null,
        [FromQuery] string? sharing = null,
        [FromQuery] bool availableOnly = false)
    {
        var properties = await _db.PgProperties
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Include(p => p.Rooms)
                .ThenInclude(r => r.Beds)
            .Include(p => p.FoodMenus)
            .OrderBy(p => p.Name)
            .ToListAsync();

        if (!string.IsNullOrWhiteSpace(city))
        {
            var cityTerm = city.Trim().ToLowerInvariant();
            properties = properties.Where(p => p.City.ToLowerInvariant().Contains(cityTerm)).ToList();
        }

        var listings = new List<PublicPgListingDto>();
        foreach (var p in properties)
        {
            var availableBeds = p.Rooms.SelectMany(r => r.Beds).Count(b => b.Status == BedStatus.Available);
            var totalBeds = p.Rooms.SelectMany(r => r.Beds).Count();

            if (availableOnly && availableBeds == 0)
            {
                continue;
            }

            var sharingOptions = p.Rooms
                .GroupBy(r => r.SharingType)
                .Select(g => new PublicSharingSummaryDto(
                    g.Key,
                    g.Min(r => r.BaseRent),
                    g.SelectMany(r => r.Beds).Count(b => b.Status == BedStatus.Available)))
                .OrderBy(s => s.StartingRent)
                .ToList();

            if (!string.IsNullOrWhiteSpace(sharing))
            {
                var sharingTerm = sharing.Trim().ToLowerInvariant();
                if (!sharingOptions.Any(s => s.SharingType.ToLowerInvariant().Contains(sharingTerm) && s.AvailableBeds > 0))
                {
                    continue;
                }
            }

            var startingRent = sharingOptions.Count > 0 ? sharingOptions.Min(s => s.StartingRent) : (decimal?)null;

            var menuPreview = p.FoodMenus
                .OrderBy(m => m.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)m.DayOfWeek)
                .Select(m => new PublicFoodMenuItemDto(m.DayOfWeek.ToString(), m.Breakfast, m.Lunch, m.Dinner))
                .ToList();

            listings.Add(new PublicPgListingDto(
                p.Id,
                p.PropertyCode,
                p.Name,
                p.Address,
                p.City,
                totalBeds,
                availableBeds,
                startingRent,
                sharingOptions,
                menuPreview));
        }

        return Ok(listings);
    }

    [HttpGet("pgs/{propertyCode}")]
    public async Task<ActionResult<PublicPgDetailDto>> GetPublicPgByCode(string propertyCode)
    {
        var code = propertyCode.Trim().ToUpperInvariant();
        var property = await _db.PgProperties
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Include(p => p.Rooms)
                .ThenInclude(r => r.Beds)
            .Include(p => p.FoodMenus)
            .FirstOrDefaultAsync(p => p.PropertyCode.ToUpper() == code);

        if (property is null)
        {
            return NotFound(new { message = "PG property code not found." });
        }

        var availableBeds = property.Rooms
            .OrderBy(r => r.Floor)
            .ThenBy(r => r.RoomNumber)
            .SelectMany(r => r.Beds
                .Where(b => b.Status == BedStatus.Available)
                .OrderBy(b => b.BedLabel)
                .Select(b => new PublicAvailableBedDto(
                    b.Id,
                    b.BedLabel,
                    r.Id,
                    r.RoomNumber,
                    r.Floor,
                    r.SharingType,
                    r.BaseRent,
                    r.SecurityDeposit,
                    r.IsAc,
                    r.HasAttachedBathroom)))
            .ToList();

        var sharingOptions = property.Rooms
            .GroupBy(r => r.SharingType)
            .Select(g => new PublicSharingSummaryDto(
                g.Key,
                g.Min(r => r.BaseRent),
                g.SelectMany(r => r.Beds).Count(b => b.Status == BedStatus.Available)))
            .OrderBy(s => s.StartingRent)
            .ToList();

        var menu = property.FoodMenus
            .OrderBy(m => m.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)m.DayOfWeek)
            .Select(m => new PublicFoodMenuItemDto(m.DayOfWeek.ToString(), m.Breakfast, m.Lunch, m.Dinner))
            .ToList();

        return Ok(new PublicPgDetailDto(
            property.Id,
            property.PropertyCode,
            property.Name,
            property.Address,
            property.City,
            availableBeds.Count,
            availableBeds,
            sharingOptions,
            menu));
    }

    [HttpPost("join/{propertyCode}")]
    public async Task<ActionResult<QrSelfOnboardingResponseDto>> SubmitSelfOnboarding(
        string propertyCode,
        [FromBody] QrSelfOnboardingRequest request)
    {
        var code = propertyCode.Trim().ToUpperInvariant();
        var property = await _db.PgProperties
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(p => p.PropertyCode.ToUpper() == code);

        if (property is null)
        {
            return NotFound(new { message = "PG property code not found." });
        }

        Bed? selectedBed = null;
        if (request.PreferredBedId.HasValue)
        {
            selectedBed = await _db.Beds
                .IgnoreQueryFilters()
                .Include(b => b.Room)
                .FirstOrDefaultAsync(b => b.Id == request.PreferredBedId.Value && b.PropertyId == property.Id);

            if (selectedBed is null)
            {
                return BadRequest(new { message = "Selected bed does not belong to this PG property." });
            }

            if (selectedBed.Status != BedStatus.Available)
            {
                return Conflict(new { message = $"Bed '{selectedBed.BedLabel}' is no longer available." });
            }
        }

        var email = request.Email.Trim().ToLowerInvariant();
        var phone = request.Phone.Trim();

        await using var transaction = await _db.Database.BeginTransactionAsync();

        var existingUser = await _db.Users
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(u => u.Email.ToLower() == email);

        User guestUser;
        if (existingUser is not null)
        {
            if (existingUser.Role != UserRole.Guest || existingUser.ParentOwnerId != property.OwnerId)
            {
                return Conflict(new { message = "An account with this email already exists. Please use a different email or contact PG management." });
            }

            var hasOpenStay = await _db.GuestStays
                .IgnoreQueryFilters()
                .AnyAsync(s => s.GuestUserId == existingUser.Id &&
                    (s.IsActive || s.StayStatus == GuestStayStatus.PendingVerification));

            if (hasOpenStay)
            {
                return Conflict(new { message = "You already have an active or pending onboarding stay." });
            }

            guestUser = existingUser;
            guestUser.FullName = request.FullName.Trim();
            guestUser.Phone = phone;
            guestUser.DateOfBirth ??= request.DateOfBirth;
            guestUser.PropertyId = property.Id;
        }
        else
        {
            var rawPassword = string.IsNullOrWhiteSpace(request.Password)
                ? $"Pg@{new string(phone.Where(char.IsDigit).TakeLast(6).ToArray()).PadLeft(6, '0')}"
                : request.Password;

            guestUser = new User
            {
                FullName = request.FullName.Trim(),
                Email = email,
                Phone = phone,
                PasswordHash = BCrypt.Net.BCrypt.HashPassword(rawPassword),
                Role = UserRole.Guest,
                ParentOwnerId = property.OwnerId,
                PropertyId = property.Id,
                DateOfBirth = request.DateOfBirth,
                IsActive = true,
                CreatedAt = DateTime.UtcNow
            };
            _db.Users.Add(guestUser);
            await _db.SaveChangesAsync();
        }

        var stay = new GuestStay
        {
            PgOwnerId = property.OwnerId,
            PropertyId = property.Id,
            GuestUserId = guestUser.Id,
            BedId = selectedBed?.Id,
            CheckInDate = request.ExpectedCheckInDate ?? DateOnly.FromDateTime(DateTime.UtcNow),
            AgreedMonthlyRent = selectedBed?.Room.BaseRent ?? 0m,
            DepositPaid = selectedBed?.Room.SecurityDeposit ?? 0m,
            IdProofNumber = string.IsNullOrWhiteSpace(request.IdProofNumber) ? null : request.IdProofNumber.Trim(),
            CheckoutNotes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim(),
            StayStatus = GuestStayStatus.PendingVerification,
            IsActive = false,
            CreatedAt = DateTime.UtcNow
        };

        _db.GuestStays.Add(stay);
        await _db.SaveChangesAsync();
        await transaction.CommitAsync();

        return Ok(new QrSelfOnboardingResponseDto(
            stay.Id,
            guestUser.Id,
            property.PropertyCode,
            property.Name,
            stay.StayStatus.ToString(),
            selectedBed?.BedLabel,
            "Onboarding request submitted! PG management will verify your details and assign your bed shortly."));
    }

    [HttpGet("onboard/{token}")]
    public async Task<ActionResult<PublicOnboardingInviteDetailDto>> GetInviteByToken(
        string token,
        [FromQuery] string? frontendBaseUrl = null)
    {
        var detail = await _onboardingService.GetPublicInviteByTokenAsync(token, frontendBaseUrl ?? string.Empty);
        if (detail is null)
        {
            return NotFound(new { message = "Onboarding invite link is invalid or expired." });
        }

        return Ok(detail);
    }

    [HttpPost("onboard/{token}")]
    public async Task<ActionResult<CompleteSelfOnboardingResponseDto>> CompleteInviteOnboarding(
        string token,
        [FromBody] CompleteSelfOnboardingRequest request)
    {
        try
        {
            var result = await _onboardingService.CompleteSelfOnboardingAsync(
                token,
                request,
                request.FrontendBaseUrl ?? string.Empty);
            return Ok(result);
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpGet("pay/{invoiceId:int}")]
    public async Task<ActionResult<PublicPayInvoiceDto>> GetPublicInvoice(int invoiceId)
    {
        var invoice = await _db.RentInvoices
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Include(i => i.Property)
            .Include(i => i.Stay)
                .ThenInclude(s => s.GuestUser)
            .Include(i => i.Stay)
                .ThenInclude(s => s.Bed)
                    .ThenInclude(b => b!.Room)
            .FirstOrDefaultAsync(i => i.Id == invoiceId);

        if (invoice is null)
        {
            return NotFound(new { message = "Invoice not found." });
        }

        var invite = await _db.GuestOnboardingInvites
            .IgnoreQueryFilters()
            .AsNoTracking()
            .FirstOrDefaultAsync(inv => inv.InitialInvoiceId == invoice.Id);

        var balanceDue = Math.Max(0m, invoice.TotalAmount - invoice.AmountPaid);

        return Ok(new PublicPayInvoiceDto(
            invoice.Id,
            invoice.Property.Name,
            invoice.Property.Address,
            invoice.Stay.GuestUser.FullName,
            invoice.Stay.GuestUser.Phone,
            invoice.Stay.Bed?.Room.RoomNumber ?? "-",
            invoice.Stay.Bed?.BedLabel ?? "Unassigned",
            invoice.BillingMonth,
            invoice.BaseRent,
            invoice.OtherCharges,
            invoice.ElectricityCharges,
            invoice.LateFee,
            invoice.Discount,
            invoice.TotalAmount,
            invoice.AmountPaid,
            balanceDue,
            invoice.DueDate,
            invoice.Status.ToString(),
            invoice.GatewayOrderId,
            invite?.CheckoutPaymentUrl));
    }

    [HttpPost("pay/{invoiceId:int}/cashfree-link")]
    public async Task<ActionResult<object>> CreateOrGetPublicCashfreeLink(
        int invoiceId,
        [FromQuery] string? frontendBaseUrl = null)
    {
        var invoice = await _db.RentInvoices
            .IgnoreQueryFilters()
            .Include(i => i.Property)
            .Include(i => i.Stay)
                .ThenInclude(s => s.GuestUser)
            .Include(i => i.Stay)
                .ThenInclude(s => s.Bed)
            .FirstOrDefaultAsync(i => i.Id == invoiceId);

        if (invoice is null)
        {
            return NotFound(new { message = "Invoice not found." });
        }

        var balanceDue = Math.Max(0m, invoice.TotalAmount - invoice.AmountPaid);
        if (balanceDue <= 0m || invoice.Status == InvoiceStatus.Paid)
        {
            return BadRequest(new { message = "Invoice is already paid." });
        }

        if (!_cashfreeService.IsConfigured)
        {
            return BadRequest(new { message = "Cashfree gateway is not configured." });
        }

        var baseUrl = string.IsNullOrWhiteSpace(frontendBaseUrl) ? "http://localhost:3000" : frontendBaseUrl.TrimEnd('/');
        var linkId = $"pgms_inv_{invoice.Id}_{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}_{Guid.NewGuid():N}"[..36];
        var created = await _cashfreeService.CreatePaymentLinkAsync(
            invoice.Property,
            linkId,
            balanceDue,
            $"PGMS Rent Invoice {invoice.BillingMonth} ({invoice.Property.Name})",
            invoice.Stay.GuestUser.FullName,
            invoice.Stay.GuestUser.Phone,
            invoice.Stay.GuestUser.Email,
            $"{baseUrl}/pay/{invoice.Id}?link_id={{link_id}}");

        invoice.GatewayOrderId = created.LinkId;
        await _db.SaveChangesAsync();

        return Ok(new { linkId = created.LinkId, linkUrl = created.LinkUrl });
    }

    [HttpPost("pay/{invoiceId:int}/verify-cashfree")]
    public async Task<ActionResult<CashfreePaymentVerificationDto>> VerifyPublicCashfreeLink(
        int invoiceId,
        [FromBody] VerifyCashfreeOrderRequest request)
    {
        var invoice = await _db.RentInvoices
            .IgnoreQueryFilters()
            .Include(i => i.Property)
            .Include(i => i.Stay)
                .ThenInclude(s => s.GuestUser)
            .FirstOrDefaultAsync(i => i.Id == invoiceId);

        if (invoice is null)
        {
            return NotFound(new { message = "Invoice not found." });
        }

        var linkId = request.OrderId.Trim();
        var verification = await _cashfreeService.VerifyPaymentLinkAsync(linkId);
        if (!verification.IsPaid)
        {
            return Ok(new CashfreePaymentVerificationDto(
                "pending",
                invoice.Id,
                verification.LinkId,
                verification.LinkStatus,
                null,
                verification.AmountPaid,
                invoice.Status,
                AlreadyProcessed: false));
        }

        var balanceDue = Math.Max(0m, invoice.TotalAmount - invoice.AmountPaid);
        var amountToRecord = verification.AmountPaid > 0m ? verification.AmountPaid : balanceDue;
        var paymentId = verification.TransactionId ?? $"cf_link_{verification.LinkId}";

        var recordResult = await _paymentRecorder.RecordCapturedPaymentAsync(
            invoice,
            verification.LinkId,
            paymentId,
            amountToRecord,
            PaymentMode.Cashfree,
            "Cashfree");

        return Ok(new CashfreePaymentVerificationDto(
            recordResult.AlreadyProcessed ? "already_processed" : "paid",
            invoice.Id,
            verification.LinkId,
            verification.LinkStatus,
            recordResult.PaymentId,
            recordResult.Amount,
            recordResult.InvoiceStatus,
            recordResult.AlreadyProcessed));
    }
}
