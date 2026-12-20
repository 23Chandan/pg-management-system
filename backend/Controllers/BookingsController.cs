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
[Authorize(Roles = "SuperAdmin,PgOwner,PgManager")]
public class BookingsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ITenantContext _tenantContext;
    private readonly IGuestCheckInService _checkInService;
    private readonly IOnboardingPaymentService _paymentService;

    public BookingsController(
        AppDbContext db,
        ITenantContext tenantContext,
        IGuestCheckInService checkInService,
        IOnboardingPaymentService paymentService)
    {
        _db = db;
        _tenantContext = tenantContext;
        _checkInService = checkInService;
        _paymentService = paymentService;
    }

    [HttpGet]
    public async Task<ActionResult<List<AdvanceBookingDto>>> GetBookings(
        [FromQuery] int? propertyId = null,
        [FromQuery] BookingStatus? bookingStatus = null,
        [FromQuery] AdvancePaymentStatus? paymentStatus = null,
        [FromQuery] int? bedId = null)
    {
        if (propertyId.HasValue &&
            _tenantContext.RestrictToAssignedProperties &&
            !_tenantContext.AssignedPropertyIds.Contains(propertyId.Value))
        {
            return Forbid();
        }

        var query = _db.AdvanceBookings
            .AsNoTracking()
            .Include(ab => ab.Property)
            .Include(ab => ab.Bed)
                .ThenInclude(b => b.Unit)
            .Include(ab => ab.OnboardingPayment)
            .AsQueryable();

        if (propertyId.HasValue)
        {
            query = query.Where(ab => ab.PropertyId == propertyId.Value);
        }

        if (bookingStatus.HasValue)
        {
            query = query.Where(ab => ab.BookingStatus == bookingStatus.Value);
        }

        if (paymentStatus.HasValue)
        {
            query = query.Where(ab => ab.PaymentStatus == paymentStatus.Value);
        }

        if (bedId.HasValue)
        {
            query = query.Where(ab => ab.BedId == bedId.Value);
        }

        var bookings = await query
            .OrderBy(ab => ab.ExpectedCheckInDate)
            .ThenByDescending(ab => ab.CreatedAt)
            .ToListAsync();

        return Ok(bookings.Select(DomainMappers.ToAdvanceBookingDto).ToList());
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<AdvanceBookingDto>> GetBooking(int id)
    {
        var booking = await _db.AdvanceBookings
            .AsNoTracking()
            .Include(ab => ab.Property)
            .Include(ab => ab.Bed)
                .ThenInclude(b => b.Unit)
            .Include(ab => ab.OnboardingPayment)
            .FirstOrDefaultAsync(ab => ab.Id == id);

        if (booking is null)
        {
            return NotFound(new { message = "Advance booking not found in your scope." });
        }

        return Ok(DomainMappers.ToAdvanceBookingDto(booking));
    }

    [HttpPost]
    public async Task<ActionResult<AdvanceBookingDto>> CreateBooking([FromBody] CreateAdvanceBookingRequest request)
    {
        if (_tenantContext.IsSuperAdmin &&
            request.OwnerId.HasValue &&
            _tenantContext.EffectiveOwnerId.HasValue &&
            request.OwnerId.Value != _tenantContext.EffectiveOwnerId.Value)
        {
            return BadRequest(new { message = "Body ownerId does not match target ownerId header/query parameter." });
        }

        await using var transaction = await _db.Database.BeginTransactionAsync();

        var bed = await _db.Beds
            .Include(b => b.Property)
            .Include(b => b.Unit)
            .FirstOrDefaultAsync(b => b.Id == request.BedId);

        if (bed is null)
        {
            return NotFound(new { message = "Bed not found in your scope." });
        }

        if (_tenantContext.IsSuperAdmin && request.OwnerId.HasValue && bed.PgOwnerId != request.OwnerId.Value)
        {
            return StatusCode(StatusCodes.Status403Forbidden,
                new { message = "Bed does not belong to the specified ownerId." });
        }

        if (request.PropertyId.HasValue && bed.PropertyId != request.PropertyId.Value)
        {
            return BadRequest(new { message = "Bed does not belong to the specified propertyId." });
        }

        if (bed.Status != BedStatus.Vacant)
        {
            return Conflict(new { message = $"Bed '{bed.BedLabel}' cannot be booked because its status is {bed.Status}." });
        }

        var activeBookingExists = await _db.AdvanceBookings.AnyAsync(ab =>
            ab.BedId == bed.Id &&
            (ab.BookingStatus == BookingStatus.Pending || ab.BookingStatus == BookingStatus.Confirmed));

        if (activeBookingExists)
        {
            return Conflict(new { message = $"Bed '{bed.BedLabel}' already has an active advance booking." });
        }

        if (request.TokenAmount <= 0m)
        {
            return BadRequest(new { message = "Reservation / Security Deposit (INR) is mandatory and must be greater than 0." });
        }

        var settings = await _db.PropertyPaymentSettings
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.PropertyId == bed.PropertyId);

        var enableCashfree = settings?.EnableCashfree ?? true;
        var enableDirectUpi = settings?.EnableDirectUpi ?? false;
        var enableCash = settings?.EnableCash ?? true;

        var resolvedMethod = !string.IsNullOrWhiteSpace(request.PaymentMethod)
            ? request.PaymentMethod.Trim()
            : (request.PaymentMode == OnboardingPaymentMode.Online ? "Cashfree" : "Cash");

        if (string.Equals(resolvedMethod, "Cashfree", StringComparison.OrdinalIgnoreCase) && !enableCashfree)
        {
            return BadRequest(new { message = "Cashfree gateway is disabled for this property in Rules & Payment Settings." });
        }
        if (string.Equals(resolvedMethod, "DirectUpi", StringComparison.OrdinalIgnoreCase) && !enableDirectUpi)
        {
            return BadRequest(new { message = "Direct UPI is disabled for this property in Rules & Payment Settings." });
        }
        if (string.Equals(resolvedMethod, "Cash", StringComparison.OrdinalIgnoreCase) && !enableCash)
        {
            return BadRequest(new { message = "Cash payment is disabled for this property in Rules & Payment Settings." });
        }

        var effectiveMode = string.Equals(resolvedMethod, "Cashfree", StringComparison.OrdinalIgnoreCase)
            ? OnboardingPaymentMode.Online
            : OnboardingPaymentMode.Cash;

        var isDirectUpi = string.Equals(resolvedMethod, "DirectUpi", StringComparison.OrdinalIgnoreCase);
        var hasUtr = !string.IsNullOrWhiteSpace(request.UtrReference);

        bed.Status = BedStatus.Reserved;

        var effectivePaymentStatus = effectiveMode == OnboardingPaymentMode.Online
            ? AdvancePaymentStatus.Pending
            : (isDirectUpi
                ? (hasUtr ? AdvancePaymentStatus.Paid : AdvancePaymentStatus.Pending)
                : (request.CashReceived ? AdvancePaymentStatus.Paid : request.PaymentStatus));

        var verificationStatus = effectiveMode == OnboardingPaymentMode.Online
            ? "Pending"
            : (isDirectUpi
                ? (hasUtr ? "Paid" : "AwaitingScreenshot")
                : (effectivePaymentStatus == AdvancePaymentStatus.Paid ? "Paid" : "Pending"));

        var booking = new AdvanceBooking
        {
            PgOwnerId = bed.PgOwnerId,
            PropertyId = bed.PropertyId,
            BedId = bed.Id,
            GuestName = request.GuestName.Trim(),
            GuestPhone = request.GuestPhone.Trim(),
            ExpectedCheckInDate = request.ExpectedCheckInDate,
            TokenAmount = request.TokenAmount,
            PaymentMode = effectiveMode,
            PaymentMethod = resolvedMethod,
            VerificationStatus = verificationStatus,
            Notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim(),
            PaymentStatus = effectivePaymentStatus,
            BookingStatus = effectivePaymentStatus == AdvancePaymentStatus.Paid
                ? BookingStatus.Confirmed
                : BookingStatus.Pending,
            CreatedAt = DateTime.UtcNow
        };

        _db.AdvanceBookings.Add(booking);
        await _db.SaveChangesAsync();

        OnboardingPayment payment;
        try
        {
            payment = await _paymentService.CreatePaymentAsync(
                bed.Property,
                OnboardingPaymentType.AdvanceBooking,
                booking.Id,
                guestStayId: null,
                guestUserId: null,
                booking.GuestName,
                booking.GuestPhone,
                request.GuestEmail,
                bed.Unit.Name,
                bed.BedLabel,
                booking.TokenAmount,
                effectiveMode,
                effectivePaymentStatus == AdvancePaymentStatus.Paid,
                request.ReturnUrl);

            payment.PaymentMethod = resolvedMethod;
            payment.VerificationStatus = verificationStatus;
            if (hasUtr)
            {
                payment.UtrReference = request.UtrReference!.Trim();
                payment.TransactionId = payment.UtrReference;
                payment.VerifiedAt = DateTimeOffset.UtcNow;
                payment.VerifiedByUserId = _tenantContext.CurrentUserId;
            }
            await _db.SaveChangesAsync();
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }

        await transaction.CommitAsync();

        if ((payment.PaymentMode == OnboardingPaymentMode.Online && !string.IsNullOrWhiteSpace(payment.PaymentLink)) ||
            (isDirectUpi && !hasUtr))
        {
            await _paymentService.TrySendPaymentLinkWhatsAppAsync(payment);
        }

        booking.Property = bed.Property;
        booking.Bed = bed;
        booking.OnboardingPayment = payment;

        return CreatedAtAction(nameof(GetBooking), new { id = booking.Id }, DomainMappers.ToAdvanceBookingDto(booking));
    }

    [HttpPatch("{id:int}/payment")]
    public async Task<ActionResult<AdvanceBookingDto>> UpdateBookingPayment(
        int id,
        [FromBody] UpdateBookingPaymentRequest request)
    {
        var booking = await _db.AdvanceBookings
            .Include(ab => ab.Property)
            .Include(ab => ab.Bed)
                .ThenInclude(b => b.Unit)
            .Include(ab => ab.OnboardingPayment)
            .FirstOrDefaultAsync(ab => ab.Id == id);

        if (booking is null)
        {
            return NotFound(new { message = "Advance booking not found in your scope." });
        }

        if (booking.BookingStatus is BookingStatus.Cancelled or BookingStatus.CheckedIn)
        {
            return BadRequest(new { message = $"Cannot update payment for a booking in {booking.BookingStatus} status." });
        }

        booking.PaymentStatus = request.PaymentStatus;

        if (request.BookingStatus.HasValue)
        {
            if (request.BookingStatus.Value is BookingStatus.Cancelled or BookingStatus.CheckedIn)
            {
                return BadRequest(new { message = "Use /cancel or /check-in endpoints for Cancelled and CheckedIn transitions." });
            }
            booking.BookingStatus = request.BookingStatus.Value;
        }
        else if (request.PaymentStatus == AdvancePaymentStatus.Paid && booking.BookingStatus == BookingStatus.Pending)
        {
            booking.BookingStatus = BookingStatus.Confirmed;
        }

        var sendReceipt = false;
        if (request.PaymentStatus == AdvancePaymentStatus.Paid &&
            booking.OnboardingPayment is { PaymentStatus: OnboardingPaymentStatus.Pending } op)
        {
            op.PaymentStatus = OnboardingPaymentStatus.Paid;
            op.PaidDate ??= DateTime.UtcNow;
            op.UpdatedAt = DateTime.UtcNow;
            sendReceipt = true;
        }

        await _db.SaveChangesAsync();

        if (sendReceipt && booking.OnboardingPayment is not null)
        {
            await _paymentService.TrySendPaymentReceiptWhatsAppAsync(booking.OnboardingPayment);
        }

        return Ok(DomainMappers.ToAdvanceBookingDto(booking));
    }

    [HttpPost("{id:int}/cancel")]
    public async Task<ActionResult<AdvanceBookingDto>> CancelBooking(
        int id,
        [FromBody] CancelBookingRequest? request = null)
    {
        await using var transaction = await _db.Database.BeginTransactionAsync();

        var booking = await _db.AdvanceBookings
            .Include(ab => ab.Property)
            .Include(ab => ab.Bed)
                .ThenInclude(b => b.Unit)
            .Include(ab => ab.OnboardingPayment)
            .FirstOrDefaultAsync(ab => ab.Id == id);

        if (booking is null)
        {
            return NotFound(new { message = "Advance booking not found in your scope." });
        }

        if (booking.BookingStatus == BookingStatus.CheckedIn)
        {
            return Conflict(new { message = "Cannot cancel a booking that has already been checked in." });
        }

        if (booking.BookingStatus == BookingStatus.Cancelled)
        {
            return BadRequest(new { message = "Booking is already cancelled." });
        }

        booking.BookingStatus = BookingStatus.Cancelled;
        if (request?.PaymentStatus is { } updatedPaymentStatus)
        {
            booking.PaymentStatus = updatedPaymentStatus;
        }

        if (booking.Bed.Status == BedStatus.Reserved)
        {
            booking.Bed.Status = BedStatus.Vacant;
        }

        await _db.SaveChangesAsync();
        await transaction.CommitAsync();

        return Ok(DomainMappers.ToAdvanceBookingDto(booking));
    }

    [HttpPost("{id:int}/check-in")]
    public async Task<ActionResult<GuestStayDto>> CheckInBooking(
        int id,
        [FromBody] ConvertBookingCheckInRequest? request = null)
    {
        var body = request ?? new ConvertBookingCheckInRequest();
        var checkInRequest = new GuestCheckInRequest(
            AdvanceBookingId: id,
            BedId: null,
            GuestUserId: body.GuestUserId,
            FullName: body.FullName,
            Email: body.Email,
            Phone: body.Phone,
            Password: body.Password,
            DateOfBirth: body.DateOfBirth,
            CheckInDate: body.CheckInDate,
            AgreedMonthlyRent: body.AgreedMonthlyRent,
            DepositPaid: body.DepositPaid,
            IdProofNumber: body.IdProofNumber,
            IdProofUrl: body.IdProofUrl,
            MarkBookingPaymentPaid: body.MarkBookingPaymentPaid,
            OwnerId: body.OwnerId);

        var result = await _checkInService.CheckInAsync(checkInRequest);
        if (!result.Success)
        {
            return StatusCode(result.StatusCode, new { message = result.ErrorMessage });
        }

        return CreatedAtAction(
            nameof(GuestsController.GetStay),
            "Guests",
            new { stayId = result.Stay!.Id },
            result.Stay);
    }
}
