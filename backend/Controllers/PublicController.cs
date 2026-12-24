using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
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
    private readonly IPublicPaymentTokenService _publicPaymentTokenService;
    private readonly IWhatsAppService _whatsAppService;
    private readonly IWebHostEnvironment _env;

    public PublicController(
        AppDbContext db,
        IGuestOnboardingService onboardingService,
        ICashfreeService cashfreeService,
        IOnlinePaymentRecorder paymentRecorder,
        IPublicPaymentTokenService publicPaymentTokenService,
        IWhatsAppService whatsAppService,
        IWebHostEnvironment env)
    {
        _db = db;
        _onboardingService = onboardingService;
        _cashfreeService = cashfreeService;
        _paymentRecorder = paymentRecorder;
        _publicPaymentTokenService = publicPaymentTokenService;
        _whatsAppService = whatsAppService;
        _env = env;
    }

    [HttpGet("pgs")]
    public async Task<ActionResult<List<PublicPgListingDto>>> GetPublicDirectory(
        [FromQuery] string? city = null,
        [FromQuery] string? sharing = null,
        [FromQuery] bool availableOnly = false,
        [FromQuery] string? search = null,
        [FromQuery] string? pgType = null,
        [FromQuery] decimal? maxRent = null)
    {
        var properties = await _db.PgProperties
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Include(p => p.Units)
                .ThenInclude(u => u.Beds)
            .Include(p => p.FoodMenus)
            .Include(p => p.PropertyAmenities)
                .ThenInclude(pa => pa.Amenity)
            .OrderBy(p => p.Name)
            .ToListAsync();

        var propIds = properties.Select(p => p.Id).ToList();
        var publicImageLookup = propIds.Count == 0
            ? new Dictionary<int, List<int>>()
            : (await _db.PropertyImages
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(i => propIds.Contains(i.PropertyId))
                .OrderBy(i => i.SortOrder)
                .ThenBy(i => i.Id)
                .Select(i => new { i.PropertyId, i.Id })
                .ToListAsync())
                .GroupBy(i => i.PropertyId)
                .ToDictionary(g => g.Key, g => g.Select(i => i.Id).ToList());

        if (!string.IsNullOrWhiteSpace(city))
        {
            var cityTerm = city.Trim().ToLowerInvariant();
            properties = properties.Where(p => p.City.ToLowerInvariant().Contains(cityTerm)).ToList();
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var q = search.Trim().ToLowerInvariant();
            properties = properties.Where(p =>
                p.Name.ToLowerInvariant().Contains(q) ||
                p.City.ToLowerInvariant().Contains(q) ||
                p.Address.ToLowerInvariant().Contains(q)).ToList();
        }

        if (!string.IsNullOrWhiteSpace(pgType) && !string.Equals(pgType.Trim(), "All", StringComparison.OrdinalIgnoreCase))
        {
            var typeTerm = pgType.Trim();
            properties = properties.Where(p => string.Equals(p.PgType, typeTerm, StringComparison.OrdinalIgnoreCase)).ToList();
        }

        var listings = new List<PublicPgListingDto>();
        foreach (var p in properties)
        {
            var availableBeds = p.Units.SelectMany(u => u.Beds).Count(b => b.Status == BedStatus.Vacant);
            var totalBeds = p.Units.SelectMany(u => u.Beds).Count();

            if (availableOnly && availableBeds == 0)
            {
                continue;
            }

            var sharingOptions = p.Units
                .Where(u => u.HasBeds && u.Beds.Count > 0)
                .GroupBy(u => PropertyLayoutHelper.GetSharingLabel(true, u.Beds.Count))
                .Select(g => new PublicSharingSummaryDto(
                    g.Key,
                    g.SelectMany(u => u.Beds).Min(b => b.MonthlyRent),
                    g.SelectMany(u => u.Beds).Count(b => b.Status == BedStatus.Vacant)))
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

            if (maxRent.HasValue && maxRent.Value > 0m && startingRent.HasValue && startingRent.Value > maxRent.Value)
            {
                continue;
            }

            var menuPreview = p.FoodMenus
                .OrderBy(m => m.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)m.DayOfWeek)
                .Select(m => new PublicFoodMenuItemDto(m.DayOfWeek.ToString(), m.Breakfast, m.Lunch, m.Dinner))
                .ToList();

            var orderedImageIds = publicImageLookup.TryGetValue(p.Id, out var imgIds) ? imgIds : new List<int>();
            var coverUrl = orderedImageIds.Count > 0 ? $"/property-images/{orderedImageIds[0]}" : null;

            var amenityNames = p.PropertyAmenities
                .Where(pa => pa.Amenity != null && !string.IsNullOrWhiteSpace(pa.Amenity.Name))
                .Select(pa => pa.Amenity.Name)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(n => n)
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
                menuPreview,
                coverUrl,
                orderedImageIds.Count,
                string.IsNullOrWhiteSpace(p.PgType) ? "Co-living" : p.PgType,
                amenityNames,
                "Partner"));
        }

        return Ok(listings);
    }

    [HttpGet("property-images/{imageId:int}")]
    public async Task<IActionResult> GetPropertyImage(int imageId)
    {
        var meta = await _db.PropertyImages
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(i => i.Id == imageId)
            .Select(i => new
            {
                i.Id,
                i.ContentType,
                i.CreatedAt,
                HasData = i.ImageData != null && i.ImageData.Length > 0
            })
            .FirstOrDefaultAsync();

        if (meta is null || !meta.HasData)
        {
            return NotFound();
        }

        var etag = $"\"propimg-{meta.Id}-{meta.CreatedAt.Ticks}\"";
        Response.Headers.CacheControl = "public, max-age=604800, immutable";
        Response.Headers.ETag = etag;

        if (Request.Headers.IfNoneMatch.Any(v => string.Equals(v?.Trim(), etag, StringComparison.Ordinal)))
        {
            return StatusCode(StatusCodes.Status304NotModified);
        }

        var imageData = await _db.PropertyImages
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(i => i.Id == imageId)
            .Select(i => i.ImageData)
            .FirstOrDefaultAsync();

        if (imageData is null || imageData.Length == 0)
        {
            return NotFound();
        }

        return File(imageData, meta.ContentType);
    }

    [HttpGet("pgs/{propertyCode}")]
    public async Task<ActionResult<PublicPgDetailDto>> GetPublicPgByCode(string propertyCode)
    {
        var code = propertyCode.Trim().ToUpperInvariant();
        var property = await _db.PgProperties
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Include(p => p.Units)
                .ThenInclude(u => u.Floor)
            .Include(p => p.Units)
                .ThenInclude(u => u.Beds)
            .Include(p => p.FoodMenus)
            .FirstOrDefaultAsync(p => p.PropertyCode.ToUpper() == code);

        if (property is null)
        {
            return NotFound(new { message = "PG property code not found." });
        }

        var availableBeds = property.Units
            .Where(u => u.HasBeds)
            .OrderBy(u => u.Floor.Level)
            .ThenBy(u => u.Name)
            .SelectMany(u => PropertyLayoutHelper.OrderBeds(u.Beds)
                .Where(b => b.Status == BedStatus.Vacant)
                .Select(b => new PublicAvailableBedDto(
                    b.Id,
                    b.BedLabel,
                    u.Id,
                    u.Name,
                    u.Floor.Level,
                    PropertyLayoutHelper.GetSharingLabel(u.HasBeds, u.Beds.Count),
                    b.MonthlyRent,
                    u.SecurityDeposit,
                    u.IsAc,
                    u.HasAttachedBathroom,
                    u.HasCommonBathroom)))
            .ToList();

        var sharingOptions = property.Units
            .Where(u => u.HasBeds && u.Beds.Count > 0)
            .GroupBy(u => PropertyLayoutHelper.GetSharingLabel(true, u.Beds.Count))
            .Select(g => new PublicSharingSummaryDto(
                g.Key,
                g.SelectMany(u => u.Beds).Min(b => b.MonthlyRent),
                g.SelectMany(u => u.Beds).Count(b => b.Status == BedStatus.Vacant)))
            .OrderBy(s => s.StartingRent)
            .ToList();

        var menu = property.FoodMenus
            .OrderBy(m => m.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)m.DayOfWeek)
            .Select(m => new PublicFoodMenuItemDto(m.DayOfWeek.ToString(), m.Breakfast, m.Lunch, m.Dinner))
            .ToList();

        var orderedImageIds = await _db.PropertyImages
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(i => i.PropertyId == property.Id)
            .OrderBy(i => i.SortOrder)
            .ThenBy(i => i.Id)
            .Select(i => i.Id)
            .ToListAsync();
        var coverUrl = orderedImageIds.Count > 0 ? $"/property-images/{orderedImageIds[0]}" : null;

        return Ok(new PublicPgDetailDto(
            property.Id,
            property.PropertyCode,
            property.Name,
            property.Address,
            property.City,
            availableBeds.Count,
            availableBeds,
            sharingOptions,
            menu,
            coverUrl,
            orderedImageIds.Count));
    }

    [HttpPost("join/{propertyCode}")]
    [EnableRateLimiting("AuthStrict")]
    public async Task<ActionResult<QrSelfOnboardingResponseDto>> SubmitSelfOnboarding(
        string propertyCode,
        [FromBody] QrSelfOnboardingRequest request)
    {
        if (!OnboardingSecurityHelper.TryNormalizeIndianMobile(request.Phone, out var normalizedPhone))
        {
            return BadRequest(new { message = "Enter a valid 10-digit Indian mobile number (starting with 6-9)." });
        }

        if (!string.IsNullOrWhiteSpace(request.Password) && request.Password.Trim().Length < 6)
        {
            return BadRequest(new { message = "Password must be at least 6 characters." });
        }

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
                .Include(b => b.Unit)
                .FirstOrDefaultAsync(b => b.Id == request.PreferredBedId.Value && b.PropertyId == property.Id);

            if (selectedBed is null)
            {
                return BadRequest(new { message = "Selected bed does not belong to this PG property." });
            }

            if (selectedBed.Status != BedStatus.Vacant)
            {
                return Conflict(new { message = $"Bed '{selectedBed.BedLabel}' is no longer available." });
            }
        }

        var email = request.Email.Trim().ToLowerInvariant();

        await using var transaction = await _db.Database.BeginTransactionAsync();

        var existingUser = await _db.Users
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(u => u.Email != null && u.Email.ToLower() == email);

        User guestUser;
        string? issuedOtp = null;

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
            if (!guestUser.IsActive)
            {
                issuedOtp = OnboardingSecurityHelper.GenerateOtpCode();
                guestUser.OtpCodeHash = OnboardingSecurityHelper.HashOtp(issuedOtp, guestUser.Phone);
                guestUser.OtpExpiresAtUtc = DateTime.UtcNow.AddMinutes(10);
                guestUser.OtpAttempts = 0;
            }
        }
        else
        {
            var rawPassword = string.IsNullOrWhiteSpace(request.Password)
                ? OnboardingSecurityHelper.GenerateSecureToken()
                : request.Password.Trim();

            issuedOtp = OnboardingSecurityHelper.GenerateOtpCode();

            guestUser = new User
            {
                FullName = request.FullName.Trim(),
                Email = email,
                Phone = normalizedPhone,
                PasswordHash = BCrypt.Net.BCrypt.HashPassword(rawPassword),
                Role = UserRole.Guest,
                ParentOwnerId = property.OwnerId,
                PropertyId = property.Id,
                DateOfBirth = request.DateOfBirth,
                IsActive = false,
                OtpCodeHash = OnboardingSecurityHelper.HashOtp(issuedOtp, normalizedPhone),
                OtpExpiresAtUtc = DateTime.UtcNow.AddMinutes(10),
                OtpAttempts = 0,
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
            AgreedMonthlyRent = selectedBed?.MonthlyRent ?? 0m,
            DepositPaid = selectedBed?.Unit.SecurityDeposit ?? 0m,
            IdProofNumber = string.IsNullOrWhiteSpace(request.IdProofNumber) ? null : request.IdProofNumber.Trim(),
            CheckoutNotes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim(),
            StayStatus = GuestStayStatus.PendingVerification,
            IsActive = false,
            CreatedAt = DateTime.UtcNow
        };

        _db.GuestStays.Add(stay);
        await _db.SaveChangesAsync();
        await transaction.CommitAsync();

        var requiresOtp = !guestUser.IsActive && !string.IsNullOrWhiteSpace(issuedOtp);
        if (requiresOtp)
        {
            await _whatsAppService.SendTextMessageAsync(
                guestUser.Phone,
                $"Your PGMS guest verification OTP for {property.Name} is {issuedOtp}. Valid for 10 minutes.",
                allowTemplateFallback: true);
        }

        var maskedPhone = OnboardingSecurityHelper.MaskPhone(guestUser.Phone);
        var message = requiresOtp
            ? $"Onboarding request submitted! Enter the 6-digit OTP sent to {maskedPhone} to activate your guest account."
            : "Onboarding request submitted! PG management will verify your details and assign your bed shortly.";

        return Ok(new QrSelfOnboardingResponseDto(
            stay.Id,
            guestUser.Id,
            property.PropertyCode,
            property.Name,
            stay.StayStatus.ToString(),
            selectedBed?.BedLabel,
            message,
            RequiresOtpVerification: requiresOtp,
            MaskedPhone: requiresOtp ? maskedPhone : null,
            DevOtpPreview: requiresOtp && _env.IsDevelopment() ? issuedOtp : null));
    }

    [HttpPost("join/{propertyCode}/verify-otp")]
    [EnableRateLimiting("AuthStrict")]
    public async Task<ActionResult<JoinOtpResultDto>> VerifyJoinOtp(
        string propertyCode,
        [FromBody] JoinOtpVerifyRequest request)
    {
        if (!OnboardingSecurityHelper.TryNormalizeIndianMobile(request.Phone, out var normalizedPhone))
        {
            return BadRequest(new { message = "Enter a valid 10-digit Indian mobile number." });
        }

        var code = propertyCode.Trim().ToUpperInvariant();
        var property = await _db.PgProperties
            .IgnoreQueryFilters()
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.PropertyCode.ToUpper() == code);

        if (property is null)
        {
            return NotFound(new { message = "PG property code not found." });
        }

        var guest = await _db.Users
            .IgnoreQueryFilters()
            .Where(u => u.Role == UserRole.Guest && u.ParentOwnerId == property.OwnerId && u.Phone == normalizedPhone)
            .OrderByDescending(u => u.CreatedAt)
            .FirstOrDefaultAsync();

        if (guest is null)
        {
            return NotFound(new { message = "Guest account not found for this property and mobile number." });
        }

        if (guest.IsActive)
        {
            return Ok(new JoinOtpResultDto(true, "Your guest account is already verified and active.", OnboardingSecurityHelper.MaskPhone(guest.Phone)));
        }

        if (string.IsNullOrWhiteSpace(guest.OtpCodeHash) || !guest.OtpExpiresAtUtc.HasValue)
        {
            return BadRequest(new { message = "No active OTP found. Please request a new OTP." });
        }

        if (guest.OtpExpiresAtUtc.Value < DateTime.UtcNow)
        {
            return BadRequest(new { message = "OTP has expired. Please request a new OTP." });
        }

        if (guest.OtpAttempts >= 5)
        {
            return BadRequest(new { message = "Too many invalid OTP attempts. Please request a new OTP." });
        }

        if (!OnboardingSecurityHelper.VerifyOtpHash(request.Otp, normalizedPhone, guest.OtpCodeHash))
        {
            guest.OtpAttempts += 1;
            await _db.SaveChangesAsync();
            return BadRequest(new { message = "Invalid OTP code." });
        }

        guest.IsActive = true;
        guest.OtpCodeHash = null;
        guest.OtpExpiresAtUtc = null;
        guest.OtpAttempts = 0;
        await _db.SaveChangesAsync();

        return Ok(new JoinOtpResultDto(
            true,
            "Mobile number verified! Your guest account is now active.",
            OnboardingSecurityHelper.MaskPhone(guest.Phone)));
    }

    [HttpPost("join/{propertyCode}/resend-otp")]
    [EnableRateLimiting("AuthStrict")]
    public async Task<ActionResult<JoinOtpResultDto>> ResendJoinOtp(
        string propertyCode,
        [FromBody] JoinOtpResendRequest request)
    {
        if (!OnboardingSecurityHelper.TryNormalizeIndianMobile(request.Phone, out var normalizedPhone))
        {
            return BadRequest(new { message = "Enter a valid 10-digit Indian mobile number." });
        }

        var code = propertyCode.Trim().ToUpperInvariant();
        var property = await _db.PgProperties
            .IgnoreQueryFilters()
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.PropertyCode.ToUpper() == code);

        if (property is null)
        {
            return NotFound(new { message = "PG property code not found." });
        }

        var guest = await _db.Users
            .IgnoreQueryFilters()
            .Where(u => u.Role == UserRole.Guest && u.ParentOwnerId == property.OwnerId && u.Phone == normalizedPhone)
            .OrderByDescending(u => u.CreatedAt)
            .FirstOrDefaultAsync();

        if (guest is null)
        {
            return NotFound(new { message = "Guest account not found for this property and mobile number." });
        }

        if (guest.IsActive)
        {
            return Ok(new JoinOtpResultDto(true, "Your guest account is already active.", OnboardingSecurityHelper.MaskPhone(guest.Phone)));
        }

        var otp = OnboardingSecurityHelper.GenerateOtpCode();
        guest.OtpCodeHash = OnboardingSecurityHelper.HashOtp(otp, normalizedPhone);
        guest.OtpExpiresAtUtc = DateTime.UtcNow.AddMinutes(10);
        guest.OtpAttempts = 0;
        await _db.SaveChangesAsync();

        await _whatsAppService.SendTextMessageAsync(
            normalizedPhone,
            $"Your PGMS guest verification OTP for {property.Name} is {otp}. Valid for 10 minutes.",
            allowTemplateFallback: true);

        var masked = OnboardingSecurityHelper.MaskPhone(normalizedPhone);
        return Ok(new JoinOtpResultDto(
            false,
            $"Verification OTP resent to {masked}.",
            masked,
            _env.IsDevelopment() ? otp : null));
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

    [HttpGet("onboard/{token}/status")]
    [EnableRateLimiting("PublicPay")]
    public async Task<ActionResult<OnboardingPaymentVerificationDto>> GetOnboardingPaymentStatus(
        string token,
        [FromQuery(Name = "order_id")] string? orderId = null,
        [FromQuery(Name = "link_id")] string? linkId = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var effectiveRef = !string.IsNullOrWhiteSpace(orderId) ? orderId : linkId;
            return Ok(await _onboardingService.VerifyOnboardingPaymentAsync(token, effectiveRef, cancellationToken));
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { message = ex.Message });
        }
    }

    [HttpPost("onboard/{token}/verify-payment")]
    [EnableRateLimiting("PublicPay")]
    public async Task<ActionResult<OnboardingPaymentVerificationDto>> VerifyOnboardingPayment(
        string token,
        [FromQuery(Name = "order_id")] string? orderId = null,
        [FromQuery(Name = "link_id")] string? linkId = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var effectiveRef = !string.IsNullOrWhiteSpace(orderId) ? orderId : linkId;
            return Ok(await _onboardingService.VerifyOnboardingPaymentAsync(token, effectiveRef, cancellationToken));
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { message = ex.Message });
        }
    }

    [HttpPost("onboard/{token}/otp/request")]
    [EnableRateLimiting("AuthStrict")]
    public async Task<ActionResult<PublicOtpResponseDto>> RequestInviteOtp(string token)
    {
        try
        {
            return Ok(await _onboardingService.RequestPublicOtpAsync(token));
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

    [HttpPost("onboard/{token}/otp/verify")]
    [EnableRateLimiting("AuthStrict")]
    public async Task<ActionResult<PublicOtpResponseDto>> VerifyInviteOtp(
        string token,
        [FromBody] PublicOtpVerifyRequest request)
    {
        try
        {
            var result = await _onboardingService.VerifyPublicOtpAsync(token, request.Otp);
            return result.Verified ? Ok(result) : BadRequest(result);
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

    [HttpGet("pay/{token}")]
    [EnableRateLimiting("PublicPay")]
    public async Task<ActionResult<PublicPayInvoiceDto>> GetPublicInvoice(string token)
    {
        int invoiceId;
        int? scopedOwnerId = null;
        string? signedToken = null;

        if (int.TryParse(token?.Trim(), out var numericId) && numericId > 0)
        {
            invoiceId = numericId;
        }
        else if (_publicPaymentTokenService.TryParseInvoiceToken(token, out var parsedInvoiceId, out var pgOwnerId))
        {
            invoiceId = parsedInvoiceId;
            scopedOwnerId = pgOwnerId;
            signedToken = token;
        }
        else
        {
            return NotFound(new { message = "Invoice payment link is invalid or expired." });
        }

        var invoice = await _db.RentInvoices
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Include(i => i.Property)
            .Include(i => i.Stay)
                .ThenInclude(s => s.GuestUser)
            .Include(i => i.Stay)
                .ThenInclude(s => s.Bed)
                    .ThenInclude(b => b!.Unit)
            .FirstOrDefaultAsync(i => i.Id == invoiceId && (!scopedOwnerId.HasValue || i.PgOwnerId == scopedOwnerId.Value));

        if (invoice is null)
        {
            return NotFound(new { message = "Invoice not found." });
        }

        var resolvedToken = signedToken ?? _publicPaymentTokenService.CreateInvoiceToken(invoice.Id, invoice.PgOwnerId);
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
            OnboardingSecurityHelper.MaskPhone(invoice.Stay.GuestUser.Phone),
            invoice.Stay.Bed?.Unit?.Name ?? "-",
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
            invite?.CheckoutPaymentUrl,
            resolvedToken,
            invoice.CashfreePaymentSessionId,
            _cashfreeService.SdkEnvironment));
    }

    [HttpPost("pay/{token}/cashfree-order")]
    [EnableRateLimiting("PublicPay")]
    public async Task<ActionResult<CashfreeOrderResponseDto>> CreateOrGetPublicCashfreeOrder(
        string token,
        [FromQuery] string? frontendBaseUrl = null)
    {
        int invoiceId;
        int? scopedOwnerId = null;
        if (int.TryParse(token?.Trim(), out var numericId) && numericId > 0)
        {
            invoiceId = numericId;
        }
        else if (_publicPaymentTokenService.TryParseInvoiceToken(token, out var parsedInvoiceId, out var pgOwnerId))
        {
            invoiceId = parsedInvoiceId;
            scopedOwnerId = pgOwnerId;
        }
        else
        {
            return NotFound(new { message = "Invoice payment link is invalid or expired." });
        }

        var invoice = await _db.RentInvoices
            .IgnoreQueryFilters()
            .Include(i => i.Property)
            .Include(i => i.Stay)
                .ThenInclude(s => s.GuestUser)
            .FirstOrDefaultAsync(i => i.Id == invoiceId && (!scopedOwnerId.HasValue || i.PgOwnerId == scopedOwnerId.Value));

        if (invoice is null)
        {
            return NotFound(new { message = "Invoice not found." });
        }

        var balanceDue = Math.Round(Math.Max(0m, invoice.TotalAmount - invoice.AmountPaid), 2, MidpointRounding.AwayFromZero);
        if (balanceDue <= 0m || invoice.Status == InvoiceStatus.Paid)
        {
            return BadRequest(new { message = "Invoice is already paid." });
        }

        if (!_cashfreeService.IsConfiguredForProperty(invoice.Property))
        {
            return BadRequest(new { message = "Cashfree gateway is not configured." });
        }

        if (!string.IsNullOrWhiteSpace(invoice.GatewayOrderId) &&
            !string.IsNullOrWhiteSpace(invoice.CashfreePaymentSessionId))
        {
            return Ok(new CashfreeOrderResponseDto(
                invoice.Id,
                invoice.GatewayOrderId,
                invoice.CashfreePaymentSessionId,
                balanceDue,
                "INR",
                _cashfreeService.SdkEnvironment,
                IsSimulated: false));
        }

        var baseUrl = string.IsNullOrWhiteSpace(frontendBaseUrl) ? "http://localhost:3000" : frontendBaseUrl.TrimEnd('/');
        var returnUrl = $"{baseUrl}/payment-status?order_id={{order_id}}&invoice_id={invoice.Id}";
        var created = await _cashfreeService.CreateOrderAsync(
            invoice.Property,
            invoice,
            balanceDue,
            returnUrl);

        invoice.GatewayOrderId = created.OrderId;
        invoice.CashfreePaymentSessionId = created.PaymentSessionId;
        await _db.SaveChangesAsync();

        return Ok(new CashfreeOrderResponseDto(
            invoice.Id,
            created.OrderId,
            created.PaymentSessionId,
            balanceDue,
            "INR",
            created.Environment,
            created.IsSimulated));
    }

    [HttpPost("pay/{token}/cashfree-link")]
    [EnableRateLimiting("PublicPay")]
    public async Task<ActionResult<object>> CreateOrGetPublicCashfreeLink(
        string token,
        [FromQuery] string? frontendBaseUrl = null)
    {
        if (!_publicPaymentTokenService.TryParseInvoiceToken(token, out var invoiceId, out var pgOwnerId))
        {
            return NotFound(new { message = "Invoice payment link is invalid or expired." });
        }

        var invoice = await _db.RentInvoices
            .IgnoreQueryFilters()
            .Include(i => i.Property)
            .Include(i => i.Stay)
                .ThenInclude(s => s.GuestUser)
            .Include(i => i.Stay)
                .ThenInclude(s => s.Bed)
            .FirstOrDefaultAsync(i => i.Id == invoiceId && i.PgOwnerId == pgOwnerId);

        if (invoice is null)
        {
            return NotFound(new { message = "Invoice not found." });
        }

        var balanceDue = Math.Max(0m, invoice.TotalAmount - invoice.AmountPaid);
        if (balanceDue <= 0m || invoice.Status == InvoiceStatus.Paid)
        {
            return BadRequest(new { message = "Invoice is already paid." });
        }

        if (!_cashfreeService.IsConfiguredForProperty(invoice.Property))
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
            invoice.Stay.GuestUser.Email ?? string.Empty,
            $"{baseUrl}/pay/{Uri.EscapeDataString(token)}?link_id={{link_id}}");

        invoice.GatewayOrderId = created.LinkId;
        await _db.SaveChangesAsync();

        return Ok(new { linkId = created.LinkId, linkUrl = created.LinkUrl });
    }

    [HttpPost("pay/{token}/verify-cashfree")]
    [EnableRateLimiting("PublicPay")]
    public async Task<ActionResult<CashfreePaymentVerificationDto>> VerifyPublicCashfreeLink(
        string token,
        [FromBody] VerifyCashfreeOrderRequest request)
    {
        if (!_publicPaymentTokenService.TryParseInvoiceToken(token, out var invoiceId, out var pgOwnerId))
        {
            return NotFound(new { message = "Invoice payment link is invalid or expired." });
        }

        var invoice = await _db.RentInvoices
            .IgnoreQueryFilters()
            .Include(i => i.Property)
            .Include(i => i.Stay)
                .ThenInclude(s => s.GuestUser)
            .FirstOrDefaultAsync(i => i.Id == invoiceId && i.PgOwnerId == pgOwnerId);

        if (invoice is null)
        {
            return NotFound(new { message = "Invoice not found." });
        }

        var linkId = request.OrderId.Trim();
        var verification = await _cashfreeService.VerifyPaymentLinkAsync(linkId, invoice.Property);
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
