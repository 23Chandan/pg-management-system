using Microsoft.EntityFrameworkCore;
using PgManagement.Api.Data;
using PgManagement.Api.Domain.Entities;
using PgManagement.Api.Domain.Enums;
using PgManagement.Api.DTOs;

namespace PgManagement.Api.Services;

public interface IGuestOnboardingService
{
    Task<ManualOnboardingResultDto> OnboardManualAsync(
        ManualGuestOnboardingRequest request,
        string frontendBaseUrl,
        CancellationToken cancellationToken = default);

    Task<GuestOnboardingInviteDto> CreateSelfOnboardingInviteAsync(
        CreateGuestOnboardingInviteRequest request,
        string frontendBaseUrl,
        int? createdByUserId,
        CancellationToken cancellationToken = default);

    Task<GuestOnboardingInviteDto> CancelInviteAsync(
        int inviteId,
        CancellationToken cancellationToken = default);

    Task<GuestOnboardingInviteDto> ResendInviteWhatsAppAsync(
        int inviteId,
        string frontendBaseUrl,
        CancellationToken cancellationToken = default);

    Task<PublicOnboardingInviteDetailDto?> GetPublicInviteByTokenAsync(
        string token,
        string frontendBaseUrl,
        CancellationToken cancellationToken = default);

    Task<CompleteSelfOnboardingResponseDto> CompleteSelfOnboardingAsync(
        string token,
        CompleteSelfOnboardingRequest request,
        string frontendBaseUrl,
        CancellationToken cancellationToken = default);
}

public class GuestOnboardingService : IGuestOnboardingService
{
    private readonly AppDbContext _db;
    private readonly IRentCalculationService _rentService;
    private readonly ICashfreeService _cashfreeService;
    private readonly IWhatsAppService _whatsAppService;
    private readonly IConfiguration _configuration;
    private readonly ILogger<GuestOnboardingService> _logger;

    public GuestOnboardingService(
        AppDbContext db,
        IRentCalculationService rentService,
        ICashfreeService cashfreeService,
        IWhatsAppService whatsAppService,
        IConfiguration configuration,
        ILogger<GuestOnboardingService> logger)
    {
        _db = db;
        _rentService = rentService;
        _cashfreeService = cashfreeService;
        _whatsAppService = whatsAppService;
        _configuration = configuration;
        _logger = logger;
    }

    public async Task<ManualOnboardingResultDto> OnboardManualAsync(
        ManualGuestOnboardingRequest request,
        string frontendBaseUrl,
        CancellationToken cancellationToken = default)
    {
        var bed = await _db.Beds
            .Include(b => b.Property)
            .Include(b => b.Room)
            .FirstOrDefaultAsync(b => b.Id == request.BedId, cancellationToken)
            ?? throw new KeyNotFoundException("Selected bed was not found in your scope.");

        if (bed.Status != BedStatus.Available)
        {
            throw new InvalidOperationException($"Bed '{bed.BedLabel}' is not available (current status: {bed.Status}).");
        }

        var checkInDate = request.CheckInDate == default
            ? DateOnly.FromDateTime(DateTime.UtcNow)
            : request.CheckInDate;

        var agreedRent = request.AgreedMonthlyRent > 0m ? request.AgreedMonthlyRent : bed.Room.BaseRent;
        var baseUrl = ResolveFrontendBaseUrl(frontendBaseUrl);

        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);

        var (stay, invoice, checkoutUrl, _) = await ActivateStayAndCreateInitialInvoiceAsync(
            bed.Property,
            bed,
            request.FullName,
            request.Email,
            request.WhatsAppNumber,
            request.Password,
            request.DateOfBirth,
            checkInDate,
            agreedRent,
            request.SecurityDepositAmount,
            request.InitialPaymentOption,
            request.Gender,
            request.PermanentAddress,
            request.OccupationOrCollege,
            request.EmergencyContactName,
            request.EmergencyContactPhone,
            request.IdProofType,
            request.IdProofNumber,
            request.IdProofUrl,
            baseUrl,
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        var waResult = await TrySendRegistrationAndPaymentWhatsAppAsync(
            stay,
            invoice,
            checkoutUrl ?? $"{baseUrl}/pay/{invoice.Id}",
            cancellationToken);

        return new ManualOnboardingResultDto(
            DomainMappers.ToGuestStayDto(stay),
            DomainMappers.ToRentInvoiceDto(invoice),
            checkoutUrl,
            waResult);
    }

    public async Task<GuestOnboardingInviteDto> CreateSelfOnboardingInviteAsync(
        CreateGuestOnboardingInviteRequest request,
        string frontendBaseUrl,
        int? createdByUserId,
        CancellationToken cancellationToken = default)
    {
        var bed = await _db.Beds
            .Include(b => b.Property)
            .Include(b => b.Room)
            .FirstOrDefaultAsync(b => b.Id == request.BedId, cancellationToken)
            ?? throw new KeyNotFoundException("Selected bed was not found in your scope.");

        if (bed.Status != BedStatus.Available)
        {
            throw new InvalidOperationException($"Bed '{bed.BedLabel}' is currently {bed.Status} and cannot be reserved for onboarding.");
        }

        var hasPendingBooking = await _db.AdvanceBookings.AnyAsync(ab =>
            ab.BedId == bed.Id &&
            (ab.BookingStatus == BookingStatus.Pending || ab.BookingStatus == BookingStatus.Confirmed),
            cancellationToken);

        if (hasPendingBooking)
        {
            throw new InvalidOperationException($"Bed '{bed.BedLabel}' already has an active advance booking.");
        }

        var hasPendingInvite = await _db.GuestOnboardingInvites.AnyAsync(i =>
            i.BedId == bed.Id &&
            i.OnboardingStatus == GuestOnboardingStatus.PendingSelfRegistration,
            cancellationToken);

        if (hasPendingInvite)
        {
            throw new InvalidOperationException($"Bed '{bed.BedLabel}' already has a pending self-onboarding invite.");
        }

        var token = Guid.NewGuid().ToString("N")[..16];
        var agreedRent = request.AgreedMonthlyRent > 0m ? request.AgreedMonthlyRent : bed.Room.BaseRent;
        var deposit = Math.Round(request.SecurityDepositAmount, 2, MidpointRounding.AwayFromZero);

        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);

        var invite = new GuestOnboardingInvite
        {
            PgOwnerId = bed.PgOwnerId,
            PropertyId = bed.PropertyId,
            RoomId = bed.RoomId,
            BedId = bed.Id,
            GuestName = request.GuestName.Trim(),
            WhatsAppNumber = request.WhatsAppNumber.Trim(),
            AgreedMonthlyRent = Math.Round(agreedRent, 2, MidpointRounding.AwayFromZero),
            SecurityDepositAmount = deposit,
            InitialPaymentOption = request.InitialPaymentOption,
            OnboardingToken = token,
            OnboardingStatus = GuestOnboardingStatus.PendingSelfRegistration,
            CheckInDate = request.CheckInDate == default ? DateOnly.FromDateTime(DateTime.UtcNow) : request.CheckInDate,
            CreatedByUserId = createdByUserId,
            CreatedAt = DateTime.UtcNow
        };

        bed.Status = BedStatus.Reserved;

        _db.GuestOnboardingInvites.Add(invite);
        await _db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        invite.Property = bed.Property;
        invite.Room = bed.Room;
        invite.Bed = bed;

        var baseUrl = ResolveFrontendBaseUrl(frontendBaseUrl);
        var waResult = await SendInviteWelcomeWhatsAppAsync(invite, baseUrl, cancellationToken);

        return ToInviteDto(invite, baseUrl, waResult);
    }

    public async Task<GuestOnboardingInviteDto> CancelInviteAsync(
        int inviteId,
        CancellationToken cancellationToken = default)
    {
        var invite = await _db.GuestOnboardingInvites
            .Include(i => i.Property)
            .Include(i => i.Room)
            .Include(i => i.Bed)
            .FirstOrDefaultAsync(i => i.Id == inviteId, cancellationToken)
            ?? throw new KeyNotFoundException("Onboarding invite not found in your scope.");

        if (invite.OnboardingStatus != GuestOnboardingStatus.PendingSelfRegistration)
        {
            throw new InvalidOperationException($"Invite is already {invite.OnboardingStatus}.");
        }

        invite.OnboardingStatus = GuestOnboardingStatus.Cancelled;
        if (invite.Bed.Status == BedStatus.Reserved)
        {
            invite.Bed.Status = BedStatus.Available;
        }

        await _db.SaveChangesAsync(cancellationToken);
        return ToInviteDto(invite, ResolveFrontendBaseUrl(null));
    }

    public async Task<GuestOnboardingInviteDto> ResendInviteWhatsAppAsync(
        int inviteId,
        string frontendBaseUrl,
        CancellationToken cancellationToken = default)
    {
        var invite = await _db.GuestOnboardingInvites
            .Include(i => i.Property)
            .Include(i => i.Room)
            .Include(i => i.Bed)
            .FirstOrDefaultAsync(i => i.Id == inviteId, cancellationToken)
            ?? throw new KeyNotFoundException("Onboarding invite not found in your scope.");

        if (invite.OnboardingStatus != GuestOnboardingStatus.PendingSelfRegistration)
        {
            throw new InvalidOperationException("WhatsApp invite can only be resent while status is PendingSelfRegistration.");
        }

        var baseUrl = ResolveFrontendBaseUrl(frontendBaseUrl);
        var waResult = await SendInviteWelcomeWhatsAppAsync(invite, baseUrl, cancellationToken);
        return ToInviteDto(invite, baseUrl, waResult);
    }

    public async Task<PublicOnboardingInviteDetailDto?> GetPublicInviteByTokenAsync(
        string token,
        string frontendBaseUrl,
        CancellationToken cancellationToken = default)
    {
        var normalized = token.Trim();
        var invite = await _db.GuestOnboardingInvites
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Include(i => i.Property)
            .Include(i => i.Room)
            .Include(i => i.Bed)
            .FirstOrDefaultAsync(i => i.OnboardingToken == normalized, cancellationToken);

        if (invite is null)
        {
            return null;
        }

        var payable = ComputeInitialPayable(invite.AgreedMonthlyRent, invite.SecurityDepositAmount, invite.InitialPaymentOption);

        return new PublicOnboardingInviteDetailDto(
            invite.OnboardingToken,
            invite.Property.Name,
            invite.Property.Address,
            invite.Property.City,
            invite.Room.RoomNumber,
            invite.Room.SharingType,
            invite.Room.IsAc,
            invite.Room.HasAttachedBathroom,
            invite.Bed.BedLabel,
            invite.GuestName,
            invite.WhatsAppNumber,
            invite.CheckInDate,
            invite.AgreedMonthlyRent,
            invite.SecurityDepositAmount,
            invite.InitialPaymentOption,
            payable,
            invite.OnboardingStatus.ToString(),
            invite.InitialInvoiceId,
            invite.CheckoutPaymentUrl);
    }

    public async Task<CompleteSelfOnboardingResponseDto> CompleteSelfOnboardingAsync(
        string token,
        CompleteSelfOnboardingRequest request,
        string frontendBaseUrl,
        CancellationToken cancellationToken = default)
    {
        var normalized = token.Trim();
        var invite = await _db.GuestOnboardingInvites
            .IgnoreQueryFilters()
            .Include(i => i.Property)
            .Include(i => i.Room)
            .Include(i => i.Bed)
            .FirstOrDefaultAsync(i => i.OnboardingToken == normalized, cancellationToken)
            ?? throw new KeyNotFoundException("Onboarding invite link is invalid or expired.");

        if (invite.OnboardingStatus == GuestOnboardingStatus.Completed)
        {
            throw new InvalidOperationException("This onboarding invite has already been completed.");
        }

        if (invite.OnboardingStatus == GuestOnboardingStatus.Cancelled)
        {
            throw new InvalidOperationException("This onboarding invite was cancelled by PG management.");
        }

        if (invite.Bed.Status is not (BedStatus.Reserved or BedStatus.Available))
        {
            throw new InvalidOperationException($"Assigned bed '{invite.Bed.BedLabel}' is no longer available (status: {invite.Bed.Status}).");
        }

        var baseUrl = ResolveFrontendBaseUrl(frontendBaseUrl);

        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);

        var (stay, invoice, checkoutUrl, directPayUrl) = await ActivateStayAndCreateInitialInvoiceAsync(
            invite.Property,
            invite.Bed,
            request.FullName,
            request.Email,
            request.Phone,
            request.Password,
            request.DateOfBirth,
            invite.CheckInDate,
            invite.AgreedMonthlyRent,
            invite.SecurityDepositAmount,
            invite.InitialPaymentOption,
            request.Gender,
            request.PermanentAddress,
            request.OccupationOrCollege,
            request.EmergencyContactName,
            request.EmergencyContactPhone,
            request.IdProofType,
            request.IdProofNumber,
            request.IdProofUrl,
            baseUrl,
            cancellationToken);

        invite.OnboardingStatus = GuestOnboardingStatus.Completed;
        invite.GuestStayId = stay.Id;
        invite.InitialInvoiceId = invoice.Id;
        invite.CheckoutPaymentUrl = checkoutUrl;
        invite.CompletedAt = DateTime.UtcNow;

        await _db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        var waResult = await TrySendRegistrationAndPaymentWhatsAppAsync(
            stay,
            invoice,
            checkoutUrl ?? directPayUrl,
            cancellationToken);

        var optionLabel = invite.InitialPaymentOption == InitialPaymentOption.RentAndDeposit
            ? "First Month Rent + Security Deposit"
            : "First Month Rent Only";

        return new CompleteSelfOnboardingResponseDto(
            stay.Id,
            invoice.Id,
            invoice.BillingMonth,
            invoice.TotalAmount,
            optionLabel,
            checkoutUrl ?? directPayUrl,
            directPayUrl,
            waResult,
            "Registration complete! Your bed is now active and your online payment link has been sent to WhatsApp.");
    }

    private async Task<(GuestStay Stay, RentInvoice Invoice, string? CheckoutUrl, string DirectPayUrl)> ActivateStayAndCreateInitialInvoiceAsync(
        PgProperty property,
        Bed bed,
        string fullName,
        string email,
        string phone,
        string? password,
        DateOnly? dateOfBirth,
        DateOnly checkInDate,
        decimal agreedMonthlyRent,
        decimal securityDepositAmount,
        InitialPaymentOption paymentOption,
        string? gender,
        string? permanentAddress,
        string? occupationOrCollege,
        string? emergencyContactName,
        string? emergencyContactPhone,
        string? idProofType,
        string? idProofNumber,
        string? idProofUrl,
        string frontendBaseUrl,
        CancellationToken cancellationToken)
    {
        var normalizedEmail = email.Trim().ToLowerInvariant();
        var trimmedPhone = phone.Trim();
        var trimmedName = fullName.Trim();

        var existingUser = await _db.Users
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(u => u.Email.ToLower() == normalizedEmail, cancellationToken);

        User guestUser;
        if (existingUser is not null)
        {
            if (existingUser.Role != UserRole.Guest || existingUser.ParentOwnerId != property.OwnerId)
            {
                throw new InvalidOperationException("A user with this email already exists under another account/role.");
            }

            var hasActiveStay = await _db.GuestStays
                .IgnoreQueryFilters()
                .AnyAsync(s => s.GuestUserId == existingUser.Id && s.IsActive, cancellationToken);

            if (hasActiveStay)
            {
                throw new InvalidOperationException("This guest already has an active stay.");
            }

            guestUser = existingUser;
            guestUser.FullName = trimmedName;
            guestUser.Phone = trimmedPhone;
            guestUser.DateOfBirth ??= dateOfBirth;
            guestUser.PropertyId = property.Id;
            guestUser.IsActive = true;
        }
        else
        {
            var rawPassword = string.IsNullOrWhiteSpace(password)
                ? $"Pg@{new string(trimmedPhone.Where(char.IsDigit).TakeLast(6).ToArray()).PadLeft(6, '0')}"
                : password.Trim();

            guestUser = new User
            {
                FullName = trimmedName,
                Email = normalizedEmail,
                Phone = trimmedPhone,
                PasswordHash = BCrypt.Net.BCrypt.HashPassword(rawPassword),
                Role = UserRole.Guest,
                ParentOwnerId = property.OwnerId,
                PropertyId = property.Id,
                DateOfBirth = dateOfBirth,
                IsActive = true,
                CreatedAt = DateTime.UtcNow
            };
            _db.Users.Add(guestUser);
            await _db.SaveChangesAsync(cancellationToken);
        }

        var roundedRent = Math.Round(agreedMonthlyRent, 2, MidpointRounding.AwayFromZero);
        var roundedDeposit = Math.Round(securityDepositAmount, 2, MidpointRounding.AwayFromZero);

        var stay = new GuestStay
        {
            PgOwnerId = property.OwnerId,
            PropertyId = property.Id,
            GuestUserId = guestUser.Id,
            BedId = bed.Id,
            CheckInDate = checkInDate,
            AgreedMonthlyRent = roundedRent,
            DepositPaid = paymentOption == InitialPaymentOption.RentAndDeposit ? roundedDeposit : 0m,
            IdProofType = TrimToNull(idProofType),
            IdProofNumber = TrimToNull(idProofNumber),
            IdProofUrl = TrimToNull(idProofUrl),
            Gender = TrimToNull(gender),
            PermanentAddress = TrimToNull(permanentAddress),
            OccupationOrCollege = TrimToNull(occupationOrCollege),
            EmergencyContactName = TrimToNull(emergencyContactName),
            EmergencyContactPhone = TrimToNull(emergencyContactPhone),
            InitialPaymentOption = paymentOption,
            StayStatus = GuestStayStatus.Active,
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };

        bed.Status = BedStatus.Occupied;
        _db.GuestStays.Add(stay);
        await _db.SaveChangesAsync(cancellationToken);

        var billingMonth = _rentService.FormatBillingMonth(checkInDate.Year, checkInDate.Month);
        var otherCharges = paymentOption == InitialPaymentOption.RentAndDeposit ? roundedDeposit : 0m;
        var totalAmount = _rentService.CalculateInvoiceTotal(roundedRent, 0m, otherCharges, 0m, 0m);
        var today = _rentService.GetBillingToday();
        var dueDate = checkInDate.AddDays(3);

        var invoice = new RentInvoice
        {
            PgOwnerId = property.OwnerId,
            PropertyId = property.Id,
            StayId = stay.Id,
            BillingMonth = billingMonth,
            BaseRent = roundedRent,
            ElectricityCharges = 0m,
            OtherCharges = otherCharges,
            LateFee = 0m,
            Discount = 0m,
            TotalAmount = totalAmount,
            AmountPaid = 0m,
            DueDate = dueDate,
            Status = _rentService.ComputeInvoiceStatus(totalAmount, 0m, dueDate, today),
            Property = property,
            Stay = stay
        };

        _db.RentInvoices.Add(invoice);
        await _db.SaveChangesAsync(cancellationToken);

        var directPayUrl = $"{frontendBaseUrl}/pay/{invoice.Id}";
        string? checkoutUrl = directPayUrl;

        if (totalAmount > 0m && _cashfreeService.IsConfigured)
        {
            try
            {
                var linkId = $"pgms_inv_{invoice.Id}_{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}_{Guid.NewGuid():N}"[..36];
                var purpose = paymentOption == InitialPaymentOption.RentAndDeposit
                    ? $"Initial Rent + Security Deposit ({property.Name}, Bed {bed.BedLabel})"
                    : $"Initial Monthly Rent ({property.Name}, Bed {bed.BedLabel})";

                var returnUrl = $"{directPayUrl}?link_id={{link_id}}";
                var createdLink = await _cashfreeService.CreatePaymentLinkAsync(
                    property,
                    linkId,
                    totalAmount,
                    purpose,
                    guestUser.FullName,
                    guestUser.Phone,
                    guestUser.Email,
                    returnUrl,
                    cancellationToken);

                invoice.GatewayOrderId = createdLink.LinkId;
                checkoutUrl = createdLink.LinkUrl;
                await _db.SaveChangesAsync(cancellationToken);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Cashfree payment link creation failed for Invoice #{InvoiceId}; falling back to direct checkout URL.", invoice.Id);
            }
        }

        stay.Property = property;
        stay.Bed = bed;
        stay.GuestUser = guestUser;
        invoice.Property = property;
        invoice.Stay = stay;

        return (stay, invoice, checkoutUrl, directPayUrl);
    }

    private async Task<WhatsAppDispatchResponseDto> SendInviteWelcomeWhatsAppAsync(
        GuestOnboardingInvite invite,
        string frontendBaseUrl,
        CancellationToken cancellationToken)
    {
        var onboardUrl = $"{frontendBaseUrl}/onboard/{invite.OnboardingToken}";
        var payable = ComputeInitialPayable(invite.AgreedMonthlyRent, invite.SecurityDepositAmount, invite.InitialPaymentOption);
        var optionText = invite.InitialPaymentOption == InitialPaymentOption.RentAndDeposit
            ? $"Rent ₹{invite.AgreedMonthlyRent:F0} + Deposit ₹{invite.SecurityDepositAmount:F0}"
            : $"Rent ₹{invite.AgreedMonthlyRent:F0} Only";

        var message =
            $"Welcome to {invite.Property.Name}, {invite.GuestName}!\n" +
            $"Your Bed {invite.Bed.BedLabel} (Room {invite.Room.RoomNumber}) has been reserved for Check-In on {invite.CheckInDate:yyyy-MM-dd}.\n" +
            $"Initial Payable: ₹{payable:F2} ({optionText}).\n" +
            $"Please complete your self-onboarding form here:\n{onboardUrl}";

        try
        {
            var result = await _whatsAppService.SendTextMessageAsync(
                invite.WhatsAppNumber,
                message,
                allowTemplateFallback: true,
                cancellationToken: cancellationToken);

            return new WhatsAppDispatchResponseDto(
                result.Success,
                result.Simulated,
                result.NormalizedPhone,
                result.HttpStatusCode,
                result.ExternalId,
                result.UsedTemplateFallback,
                result.MetaErrorCode,
                result.ErrorMessage,
                message);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to dispatch WhatsApp onboarding invite #{InviteId}.", invite.Id);
            return new WhatsAppDispatchResponseDto(false, false, invite.WhatsAppNumber, null, null, false, null, ex.Message, message);
        }
    }

    private async Task<WhatsAppDispatchResponseDto> TrySendRegistrationAndPaymentWhatsAppAsync(
        GuestStay stay,
        RentInvoice invoice,
        string paymentUrl,
        CancellationToken cancellationToken)
    {
        var guest = stay.GuestUser;
        var message =
            $"Hello {guest.FullName}, your registration at {stay.Property.Name} (Room {stay.Bed?.Room.RoomNumber ?? "-"}, Bed {stay.Bed?.BedLabel ?? "-"}) is confirmed!\n" +
            $"Total Amount Payable: ₹{invoice.TotalAmount:F2}\n" +
            $"Complete your initial payment online here:\n{paymentUrl}";

        try
        {
            var result = await _whatsAppService.SendTextMessageAsync(
                guest.Phone,
                message,
                allowTemplateFallback: true,
                cancellationToken: cancellationToken);

            _db.CommunicationLogs.Add(new CommunicationLog
            {
                PgOwnerId = stay.PgOwnerId,
                PropertyId = stay.PropertyId,
                GuestId = guest.Id,
                Type = CommunicationType.Welcome,
                Channel = CommunicationChannel.WhatsApp,
                MessageBody = message.Length > 2000 ? message[..2000] : message,
                Status = result.Success ? CommunicationStatus.Sent : CommunicationStatus.Failed,
                SentAt = DateTime.UtcNow
            });
            await _db.SaveChangesAsync(cancellationToken);

            return new WhatsAppDispatchResponseDto(
                result.Success,
                result.Simulated,
                result.NormalizedPhone,
                result.HttpStatusCode,
                result.ExternalId,
                result.UsedTemplateFallback,
                result.MetaErrorCode,
                result.ErrorMessage,
                message);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to send post-onboarding WhatsApp payment link for Stay #{StayId}.", stay.Id);
            return new WhatsAppDispatchResponseDto(false, false, guest.Phone, null, null, false, null, ex.Message, message);
        }
    }

    public static GuestOnboardingInviteDto ToInviteDto(
        GuestOnboardingInvite invite,
        string frontendBaseUrl,
        WhatsAppDispatchResponseDto? dispatch = null)
    {
        var payable = ComputeInitialPayable(invite.AgreedMonthlyRent, invite.SecurityDepositAmount, invite.InitialPaymentOption);
        return new GuestOnboardingInviteDto(
            invite.Id,
            invite.PropertyId,
            invite.Property.Name,
            invite.RoomId,
            invite.Room.RoomNumber,
            invite.Room.IsAc,
            invite.Room.HasAttachedBathroom,
            invite.BedId,
            invite.Bed.BedLabel,
            invite.GuestName,
            invite.WhatsAppNumber,
            invite.CheckInDate,
            invite.AgreedMonthlyRent,
            invite.SecurityDepositAmount,
            invite.InitialPaymentOption,
            payable,
            invite.OnboardingToken,
            $"{frontendBaseUrl.TrimEnd('/')}/onboard/{invite.OnboardingToken}",
            invite.OnboardingStatus,
            invite.GuestStayId,
            invite.InitialInvoiceId,
            invite.CheckoutPaymentUrl,
            invite.CreatedAt,
            invite.CompletedAt,
            dispatch);
    }

    private static decimal ComputeInitialPayable(
        decimal monthlyRent,
        decimal securityDeposit,
        InitialPaymentOption option) =>
        option == InitialPaymentOption.RentAndDeposit
            ? Math.Round(monthlyRent + securityDeposit, 2, MidpointRounding.AwayFromZero)
            : Math.Round(monthlyRent, 2, MidpointRounding.AwayFromZero);

    private string ResolveFrontendBaseUrl(string? candidate)
    {
        if (!string.IsNullOrWhiteSpace(candidate))
        {
            return candidate.Trim().TrimEnd('/');
        }

        var configured = (_configuration["FRONTEND_URL"] ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .FirstOrDefault();

        return !string.IsNullOrWhiteSpace(configured)
            ? configured.TrimEnd('/')
            : "http://localhost:3000";
    }

    private static string? TrimToNull(string? val) =>
        string.IsNullOrWhiteSpace(val) ? null : val.Trim();
}
