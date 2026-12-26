using Microsoft.EntityFrameworkCore;
using PgManagement.Api.Data;
using PgManagement.Api.Domain.Entities;
using PgManagement.Api.Domain.Enums;
using PgManagement.Api.DTOs;

namespace PgManagement.Api.Services;

public record CheckInResult(bool Success, int StatusCode, string? ErrorMessage, GuestStayDto? Stay)
{
    public static CheckInResult Fail(int statusCode, string message) => new(false, statusCode, message, null);
    public static CheckInResult Ok(GuestStayDto stay) => new(true, StatusCodes.Status201Created, null, stay);
}

public interface IGuestCheckInService
{
    Task<CheckInResult> CheckInAsync(GuestCheckInRequest request);
}

public class GuestCheckInService : IGuestCheckInService
{
    private readonly AppDbContext _db;
    private readonly ITenantContext _tenantContext;
    private readonly IOnboardingPaymentService _paymentService;
    private readonly IWhatsAppNotificationService _whatsAppNotificationService;
    private readonly ILogger<GuestCheckInService> _logger;

    public GuestCheckInService(
        AppDbContext db,
        ITenantContext tenantContext,
        IOnboardingPaymentService paymentService,
        IWhatsAppNotificationService whatsAppNotificationService,
        ILogger<GuestCheckInService> logger)
    {
        _db = db;
        _tenantContext = tenantContext;
        _paymentService = paymentService;
        _whatsAppNotificationService = whatsAppNotificationService;
        _logger = logger;
    }

    public async Task<CheckInResult> CheckInAsync(GuestCheckInRequest request)
    {
        if (!request.AdvanceBookingId.HasValue && !request.BedId.HasValue)
        {
            return CheckInResult.Fail(StatusCodes.Status400BadRequest,
                "Either AdvanceBookingId or BedId must be provided for check-in.");
        }

        if (_tenantContext.IsSuperAdmin &&
            request.OwnerId.HasValue &&
            _tenantContext.EffectiveOwnerId.HasValue &&
            request.OwnerId.Value != _tenantContext.EffectiveOwnerId.Value)
        {
            return CheckInResult.Fail(StatusCodes.Status400BadRequest,
                "Body ownerId does not match target ownerId header/query parameter.");
        }

        var requestedAdminOwnerId = _tenantContext.IsSuperAdmin
            ? (request.OwnerId ?? _tenantContext.EffectiveOwnerId)
            : _tenantContext.EffectiveOwnerId;

        await using var transaction = await _db.Database.BeginTransactionAsync();

        AdvanceBooking? booking = null;
        Bed? bed;

        if (request.AdvanceBookingId.HasValue)
        {
            booking = await _db.AdvanceBookings
                .Include(ab => ab.Property)
                .Include(ab => ab.Bed)
                    .ThenInclude(b => b.Unit)
                .FirstOrDefaultAsync(ab => ab.Id == request.AdvanceBookingId.Value);

            if (booking is null)
            {
                return CheckInResult.Fail(StatusCodes.Status404NotFound,
                    "Advance booking not found in your scope.");
            }

            if (requestedAdminOwnerId.HasValue && booking.PgOwnerId != requestedAdminOwnerId.Value)
            {
                return CheckInResult.Fail(StatusCodes.Status403Forbidden,
                    "Advance booking does not belong to the selected owner.");
            }

            if (request.BedId.HasValue && request.BedId.Value != booking.BedId)
            {
                return CheckInResult.Fail(StatusCodes.Status400BadRequest,
                    "Provided BedId does not match the bed reserved by this booking.");
            }

            if (booking.BookingStatus == BookingStatus.CheckedIn)
            {
                return CheckInResult.Fail(StatusCodes.Status409Conflict,
                    "This advance booking has already been checked in.");
            }

            if (booking.BookingStatus == BookingStatus.Cancelled)
            {
                return CheckInResult.Fail(StatusCodes.Status400BadRequest,
                    "Cancelled advance bookings cannot be checked in.");
            }

            bed = booking.Bed;

            if (bed.Status is not (BedStatus.Reserved or BedStatus.Vacant))
            {
                return CheckInResult.Fail(StatusCodes.Status409Conflict,
                    $"Booked bed '{bed.BedLabel}' cannot be checked in because its status is {bed.Status}.");
            }
        }
        else
        {
            if (_db.Database.ProviderName?.Contains("Npgsql", StringComparison.OrdinalIgnoreCase) == true)
            {
                await _db.Database.ExecuteSqlInterpolatedAsync(
                    $"SELECT 1 FROM \"Beds\" WHERE \"Id\" = {request.BedId!.Value} FOR UPDATE");
            }

            bed = await _db.Beds
                .Include(b => b.Property)
                .Include(b => b.Unit)
                .FirstOrDefaultAsync(b => b.Id == request.BedId!.Value);

            if (bed is null)
            {
                return CheckInResult.Fail(StatusCodes.Status404NotFound,
                    "Bed not found in your scope.");
            }

            if (requestedAdminOwnerId.HasValue && bed.PgOwnerId != requestedAdminOwnerId.Value)
            {
                return CheckInResult.Fail(StatusCodes.Status403Forbidden,
                    "Bed does not belong to the selected owner.");
            }

            if (bed.Status != BedStatus.Vacant)
            {
                return CheckInResult.Fail(StatusCodes.Status409Conflict,
                    $"Bed '{bed.BedLabel}' is not available for walk-in check-in (current status: {bed.Status}).");
            }

            var hasOpenBooking = await _db.AdvanceBookings.AnyAsync(ab =>
                ab.BedId == bed.Id &&
                (ab.BookingStatus == BookingStatus.Pending || ab.BookingStatus == BookingStatus.Confirmed));

            if (hasOpenBooking)
            {
                return CheckInResult.Fail(StatusCodes.Status409Conflict,
                    $"Bed '{bed.BedLabel}' has an active advance booking.");
            }
        }

        var (guestUser, guestErrorStatus, guestErrorMessage) =
            await ResolveOrCreateGuestUserAsync(request, booking, bed.PgOwnerId, bed.PropertyId);

        if (guestUser is null)
        {
            return CheckInResult.Fail(guestErrorStatus, guestErrorMessage!);
        }

        var phoneDigits = new string((guestUser.Phone ?? string.Empty).Where(char.IsDigit).ToArray());
        var last10 = phoneDigits.Length > 10 ? phoneDigits[^10..] : phoneDigits;

        var activeStaysInProp = await _db.GuestStays
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(s =>
                s.PropertyId == bed.PropertyId &&
                s.IsActive &&
                s.StayStatus == GuestStayStatus.Active &&
                s.CheckOutDate == null)
            .Select(s => new { s.Id, GuestPhone = s.GuestUser.Phone })
            .ToListAsync();

        var hasActiveStay = !string.IsNullOrEmpty(last10) && activeStaysInProp.Any(s =>
        {
            var d = new string((s.GuestPhone ?? string.Empty).Where(char.IsDigit).ToArray());
            var sLast10 = d.Length > 10 ? d[^10..] : d;
            return string.Equals(sLast10, last10, StringComparison.Ordinal);
        });

        if (hasActiveStay)
        {
            return CheckInResult.Fail(StatusCodes.Status409Conflict,
                "Guest already has an active stay in this PG property.");
        }

        var stay = new GuestStay
        {
            PgOwnerId = bed.PgOwnerId,
            PropertyId = bed.PropertyId,
            GuestUserId = guestUser.Id,
            BedId = bed.Id,
            CheckInDate = request.CheckInDate ?? DateOnly.FromDateTime(DateTime.UtcNow),
            CheckOutDate = null,
            AgreedMonthlyRent = request.AgreedMonthlyRent ?? bed.MonthlyRent,
            DepositPaid = request.DepositPaid ?? (booking is not null ? booking.TokenAmount : (bed.Unit.SecurityDeposit ?? 0m)),
            IdProofNumber = request.IdProofNumber?.Trim(),
            IdProofUrl = request.IdProofUrl?.Trim(),
            StayStatus = GuestStayStatus.Active,
            IsActive = true
        };

        bed.Status = BedStatus.Occupied;

        if (booking is not null)
        {
            booking.BookingStatus = BookingStatus.CheckedIn;
            if (request.MarkBookingPaymentPaid)
            {
                booking.PaymentStatus = AdvancePaymentStatus.Paid;
            }
        }

        _db.GuestStays.Add(stay);
        await _db.SaveChangesAsync();

        OnboardingPayment? createdOrLinkedPayment = null;

        if (booking is not null)
        {
            createdOrLinkedPayment = await _db.OnboardingPayments
                .Include(op => op.Property)
                .FirstOrDefaultAsync(op => op.AdvanceBookingId == booking.Id);

            if (createdOrLinkedPayment is not null)
            {
                createdOrLinkedPayment.GuestUserId = guestUser.Id;
                createdOrLinkedPayment.GuestStayId = stay.Id;
                createdOrLinkedPayment.GuestEmail ??= guestUser.Email;
                if (request.MarkBookingPaymentPaid &&
                    createdOrLinkedPayment.PaymentMode == OnboardingPaymentMode.Cash &&
                    createdOrLinkedPayment.PaymentStatus == OnboardingPaymentStatus.Pending)
                {
                    createdOrLinkedPayment.PaymentStatus = OnboardingPaymentStatus.Paid;
                    createdOrLinkedPayment.PaidDate ??= DateTime.UtcNow;
                }
                createdOrLinkedPayment.UpdatedAt = DateTime.UtcNow;
                await _db.SaveChangesAsync();
            }
        }
        else
        {
            var paymentAmount = request.RegistrationPaymentAmount ?? stay.DepositPaid;
            if (request.PaymentMode == OnboardingPaymentMode.Online && paymentAmount <= 0m)
            {
                return CheckInResult.Fail(StatusCodes.Status400BadRequest,
                    "Registration payment amount must be greater than zero for Online (Cashfree) payment.");
            }

            if (request.PaymentMode == OnboardingPaymentMode.Online ||
                paymentAmount > 0m ||
                request.CashReceived ||
                request.RegistrationPaymentAmount.HasValue)
            {
                try
                {
                    createdOrLinkedPayment = await _paymentService.CreatePaymentAsync(
                        bed.Property,
                        OnboardingPaymentType.Registration,
                        advanceBookingId: null,
                        guestStayId: stay.Id,
                        guestUserId: guestUser.Id,
                        guestUser.FullName,
                        guestUser.Phone,
                        guestUser.Email,
                        bed.Unit.Name,
                        bed.BedLabel,
                        paymentAmount,
                        request.PaymentMode,
                        request.CashReceived,
                        request.ReturnUrl);
                }
                catch (InvalidOperationException ex)
                {
                    return CheckInResult.Fail(StatusCodes.Status400BadRequest, ex.Message);
                }
            }
        }

        await transaction.CommitAsync();

        if (booking is null &&
            createdOrLinkedPayment is { PaymentMode: OnboardingPaymentMode.Online } regPay &&
            !string.IsNullOrWhiteSpace(regPay.PaymentLink))
        {
            await _paymentService.TrySendPaymentLinkWhatsAppAsync(regPay);
        }

        stay.Property = bed.Property;
        stay.Bed = bed;
        stay.GuestUser = guestUser;

        WhatsAppDispatchResponseDto? welcomeDispatch = null;
        var whatsAppWarning = false;
        string? whatsAppWarningMessage = null;

        if (booking is null)
        {
            (welcomeDispatch, whatsAppWarning, whatsAppWarningMessage) =
                await TrySendWalkInWelcomeWhatsAppAsync(stay, bed, guestUser);
        }

        var stayDto = DomainMappers.ToGuestStayDto(stay, createdOrLinkedPayment) with
        {
            WhatsAppDispatch = welcomeDispatch,
            WhatsAppNotificationWarning = whatsAppWarning,
            WhatsAppWarningMessage = whatsAppWarningMessage
        };

        return CheckInResult.Ok(stayDto);
    }

    private async Task<(WhatsAppDispatchResponseDto Dispatch, bool Warning, string? WarningMessage)> TrySendWalkInWelcomeWhatsAppAsync(
        GuestStay stay,
        Bed bed,
        User guestUser)
    {
        var roomPart = bed.Unit?.Name?.Trim();
        var bedPart = bed.BedLabel?.Trim();
        var roomOrBed = !string.IsNullOrWhiteSpace(roomPart) && !string.IsNullOrWhiteSpace(bedPart)
            ? $"Room {roomPart} - Bed {bedPart}"
            : !string.IsNullOrWhiteSpace(roomPart)
                ? $"Room {roomPart}"
                : !string.IsNullOrWhiteSpace(bedPart)
                    ? $"Bed {bedPart}"
                    : null;

        try
        {
            var result = await _whatsAppNotificationService.SendGuestWelcomeAsync(
                guestUser.Phone,
                guestUser.FullName,
                bed.Property.Name,
                roomOrBed,
                $"stay-{stay.Id}");

            try
            {
                _db.CommunicationLogs.Add(new CommunicationLog
                {
                    PgOwnerId = stay.PgOwnerId,
                    PropertyId = stay.PropertyId,
                    GuestId = guestUser.Id,
                    GuestName = guestUser.FullName,
                    RecipientPhone = result.NormalizedPhone ?? WhatsAppNotificationService.NormalizePhoneNumber(guestUser.Phone),
                    TemplateName = "pg_guest_welcome_onboarding",
                    ExternalMessageId = result.ExternalId,
                    ErrorMessage = result.Success ? null : result.ErrorMessage,
                    Type = CommunicationType.Welcome,
                    Channel = CommunicationChannel.WhatsApp,
                    MessageBody = $"Welcome {guestUser.FullName} to {bed.Property.Name} ({roomOrBed ?? "Assigned Room"})",
                    Status = result.Success ? CommunicationStatus.Sent : CommunicationStatus.Failed,
                    SentAt = DateTime.UtcNow
                });
                await _db.SaveChangesAsync();
            }
            catch (Exception logEx)
            {
                _logger.LogWarning(logEx, "Failed to persist Welcome WhatsApp CommunicationLog for Stay #{StayId}.", stay.Id);
            }

            if (!result.Success)
            {
                _logger.LogWarning(
                    "Walk-in check-in succeeded for Stay #{StayId}, but WhatsApp welcome notification failed. Error={Error} MetaResponse={MetaResponse}",
                    stay.Id,
                    result.ErrorMessage,
                    result.ResponseBody ?? "(none)");
            }

            var dispatch = new WhatsAppDispatchResponseDto(
                result.Success,
                result.Simulated,
                result.NormalizedPhone,
                result.HttpStatusCode,
                result.ExternalId,
                result.UsedTemplateFallback,
                result.MetaErrorCode,
                result.ErrorMessage,
                string.Empty,
                result.WhatsAppShareUrl,
                result.Provider);

            return (dispatch, !result.Success, result.Success ? null : result.ErrorMessage);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Unexpected error sending WhatsApp welcome notification for Stay #{StayId}; check-in kept intact.",
                stay.Id);
            var dispatch = new WhatsAppDispatchResponseDto(
                Success: false,
                Simulated: false,
                NormalizedPhone: guestUser.Phone,
                HttpStatusCode: null,
                ExternalId: null,
                UsedTemplateFallback: false,
                MetaErrorCode: null,
                ErrorMessage: ex.Message,
                MessageBody: string.Empty,
                WhatsappShareUrl: null,
                Provider: "MetaCloudApi");
            return (dispatch, true, ex.Message);
        }
    }

    private async Task<(User? User, int ErrorStatus, string? ErrorMessage)> ResolveOrCreateGuestUserAsync(
        GuestCheckInRequest request,
        AdvanceBooking? booking,
        int ownerId,
        int propertyId)
    {
        if (request.GuestUserId.HasValue)
        {
            var existing = await _db.Users
                .FirstOrDefaultAsync(u => u.Id == request.GuestUserId.Value);

            if (existing is null)
            {
                return (null, StatusCodes.Status404NotFound, "Specified GuestUserId was not found.");
            }

            if (existing.Role != UserRole.Guest)
            {
                return (null, StatusCodes.Status400BadRequest, "Specified user does not have the Guest role.");
            }

            if (existing.ParentOwnerId != ownerId)
            {
                return (null, StatusCodes.Status403Forbidden, "Guest user belongs to a different PG owner.");
            }

            if (!existing.IsActive)
            {
                return (null, StatusCodes.Status400BadRequest, "Guest user account is inactive.");
            }

            if (!existing.PropertyId.HasValue)
            {
                existing.PropertyId = propertyId;
            }

            return (existing, 0, null);
        }

        var fullName = (request.FullName ?? booking?.GuestName)?.Trim();
        var phone = (request.Phone ?? booking?.GuestPhone)?.Trim();
        var email = request.Email?.Trim().ToLowerInvariant();

        if (string.IsNullOrWhiteSpace(fullName) || string.IsNullOrWhiteSpace(phone) || string.IsNullOrWhiteSpace(email))
        {
            return (null, StatusCodes.Status400BadRequest,
                "FullName, Email, and Phone are required when registering a new guest at check-in.");
        }

        var emailInUse = await _db.Users.AnyAsync(u => u.Email != null && u.Email.ToLower() == email);
        if (emailInUse)
        {
            return (null, StatusCodes.Status409Conflict,
                "A user with this email already exists. Pass GuestUserId to check in an existing guest.");
        }

        var rawPassword = string.IsNullOrWhiteSpace(request.Password)
            ? $"Pg@{new string(phone.Where(char.IsDigit).TakeLast(6).ToArray()).PadLeft(6, '0')}"
            : request.Password;

        var newGuest = new User
        {
            FullName = fullName,
            Email = email,
            Phone = phone,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(rawPassword),
            Role = UserRole.Guest,
            ParentOwnerId = ownerId,
            PropertyId = propertyId,
            DateOfBirth = request.DateOfBirth,
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };

        _db.Users.Add(newGuest);
        await _db.SaveChangesAsync();

        return (newGuest, 0, null);
    }
}
