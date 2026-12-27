using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PgManagement.Api.Data;
using PgManagement.Api.Domain.Entities;
using PgManagement.Api.Domain.Enums;
using PgManagement.Api.DTOs;

namespace PgManagement.Api.Services;

public record WebhookActivationResult(
    bool Success,
    int StatusCode,
    string Status,
    string? ErrorMessage,
    int InvoiceId,
    string PaymentId,
    decimal Amount,
    InvoiceStatus InvoiceStatus,
    bool RefundFlagged = false);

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

    Task<OnboardingPaymentVerificationDto> VerifyOnboardingPaymentAsync(
        string token,
        string? orderIdOverride = null,
        CancellationToken cancellationToken = default);

    Task<PublicOtpResponseDto> RequestPublicOtpAsync(
        string token,
        CancellationToken cancellationToken = default);

    Task<PublicOtpResponseDto> VerifyPublicOtpAsync(
        string token,
        string otp,
        CancellationToken cancellationToken = default);

    Task<CompleteSelfOnboardingResponseDto> CompleteSelfOnboardingAsync(
        string token,
        CompleteSelfOnboardingRequest request,
        string frontendBaseUrl,
        CancellationToken cancellationToken = default);

    Task<WebhookActivationResult> ActivateFromCashfreeWebhookAsync(
        RentInvoice invoice,
        string? orderId,
        string paymentId,
        decimal amountInr,
        PaymentMode paymentMode,
        CancellationToken cancellationToken = default);

    Task<int> ExpireOverdueHoldsAsync(CancellationToken cancellationToken = default);
}

public class GuestOnboardingService : IGuestOnboardingService
{
    private readonly AppDbContext _db;
    private readonly IRentCalculationService _rentService;
    private readonly ICashfreeService _cashfreeService;
    private readonly IWhatsAppService _whatsAppService;
    private readonly IWhatsAppNotificationService _whatsAppNotificationService;
    private readonly IPrivateFileStorageService _fileStorage;
    private readonly IPublicPaymentTokenService _publicPaymentTokenService;
    private readonly IInvoiceReceiptService _invoiceReceiptService;
    private readonly IOnlinePaymentRecorder _paymentRecorder;
    private readonly IOptionsMonitor<WhatsAppOptions> _whatsAppOptions;
    private readonly IOptionsMonitor<OnboardingOptions> _onboardingOptions;
    private readonly IWebHostEnvironment _env;
    private readonly IConfiguration _configuration;
    private readonly ILogger<GuestOnboardingService> _logger;

    public GuestOnboardingService(
        AppDbContext db,
        IRentCalculationService rentService,
        ICashfreeService cashfreeService,
        IWhatsAppService whatsAppService,
        IWhatsAppNotificationService whatsAppNotificationService,
        IPrivateFileStorageService fileStorage,
        IPublicPaymentTokenService publicPaymentTokenService,
        IInvoiceReceiptService invoiceReceiptService,
        IOnlinePaymentRecorder paymentRecorder,
        IOptionsMonitor<WhatsAppOptions> whatsAppOptions,
        IOptionsMonitor<OnboardingOptions> onboardingOptions,
        IWebHostEnvironment env,
        IConfiguration configuration,
        ILogger<GuestOnboardingService> logger)
    {
        _db = db;
        _rentService = rentService;
        _cashfreeService = cashfreeService;
        _whatsAppService = whatsAppService;
        _whatsAppNotificationService = whatsAppNotificationService;
        _fileStorage = fileStorage;
        _publicPaymentTokenService = publicPaymentTokenService;
        _invoiceReceiptService = invoiceReceiptService;
        _paymentRecorder = paymentRecorder;
        _whatsAppOptions = whatsAppOptions;
        _onboardingOptions = onboardingOptions;
        _env = env;
        _configuration = configuration;
        _logger = logger;
    }

    public async Task<ManualOnboardingResultDto> OnboardManualAsync(
        ManualGuestOnboardingRequest request,
        string frontendBaseUrl,
        CancellationToken cancellationToken = default)
    {
        if (!OnboardingSecurityHelper.TryNormalizeIndianMobile(request.WhatsAppNumber, out var normalizedMobile))
        {
            throw new InvalidOperationException("Enter a valid 10-digit Indian mobile number (starting with 6-9).");
        }

        string? normalizedEmail = null;
        if (!string.IsNullOrWhiteSpace(request.Email))
        {
            normalizedEmail = request.Email.Trim().ToLowerInvariant();
        }

        var rawLast4 = !string.IsNullOrWhiteSpace(request.IdProofLast4) ? request.IdProofLast4 : request.IdProofNumber;
        string? validatedLast4 = null;
        if (!string.IsNullOrWhiteSpace(rawLast4))
        {
            if (!OnboardingSecurityHelper.TryValidateIdLast4(rawLast4, out var last4, out var last4Error))
            {
                throw new InvalidOperationException(last4Error!);
            }
            validatedLast4 = last4;
        }

        if (request.AgreedMonthlyRent <= 0m)
        {
            throw new InvalidOperationException("Monthly rent must be greater than 0.");
        }

        if (request.SecurityDepositAmount < 0m)
        {
            throw new InvalidOperationException("Security deposit cannot be negative.");
        }

        var checkInDate = request.CheckInDate == default
            ? DateOnly.FromDateTime(DateTime.UtcNow)
            : request.CheckInDate;

        var baseUrl = ResolveFrontendBaseUrl(frontendBaseUrl);

        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);

        await LockBedRowAsync(request.BedId, cancellationToken);

        var bed = await _db.Beds
            .Include(b => b.Property)
            .Include(b => b.Unit)
                .ThenInclude(u => u.Floor)
            .FirstOrDefaultAsync(b => b.Id == request.BedId, cancellationToken)
            ?? throw new KeyNotFoundException("Selected bed was not found in your scope.");

        await ReleaseExpiredHoldOnBedIfAnyAsync(bed, cancellationToken);

        AdvanceBooking? convertingBooking = null;
        if (request.BookingId.HasValue)
        {
            convertingBooking = await _db.AdvanceBookings
                .Include(ab => ab.OnboardingPayment)
                .FirstOrDefaultAsync(ab => ab.Id == request.BookingId.Value && ab.BedId == bed.Id, cancellationToken)
                ?? throw new KeyNotFoundException("Selected advance booking was not found for this bed.");

            if (convertingBooking.BookingStatus is BookingStatus.Cancelled or BookingStatus.CheckedIn)
            {
                throw new InvalidOperationException($"Booking #{convertingBooking.Id} is already {convertingBooking.BookingStatus}.");
            }
        }

        if (convertingBooking is not null)
        {
            if (bed.Status is not (BedStatus.Reserved or BedStatus.Vacant))
            {
                throw new InvalidOperationException($"Bed '{bed.BedLabel}' is not available for booking check-in (current status: {bed.Status}).");
            }
        }
        else
        {
            if (bed.Status != BedStatus.Vacant)
            {
                throw new InvalidOperationException($"Bed '{bed.BedLabel}' is not vacant (current status: {bed.Status}).");
            }

            await EnsureNoActiveBookingOrInviteAsync(bed, cancellationToken);
        }

        string? fileKey = TrimToNull(request.IdProofFileKey);
        if (!string.IsNullOrWhiteSpace(request.IdProofBase64))
        {
            fileKey = await _fileStorage.SaveIdProofFromDataUrlAsync(bed.PgOwnerId, request.IdProofBase64, cancellationToken);
        }

        var agreedRent = Math.Round(request.AgreedMonthlyRent, 2, MidpointRounding.AwayFromZero);
        var deposit = Math.Round(request.SecurityDepositAmount, 2, MidpointRounding.AwayFromZero);
        var cycleTerms = RentCalculationService.ComputeBillingCycleTerms(checkInDate, agreedRent, request.BillingCycleType);

        var guestUser = await ResolveOrCreateGuestUserAsync(
            bed.Property,
            request.FullName,
            normalizedEmail,
            normalizedMobile,
            request.DateOfBirth,
            cancellationToken);

        var stay = new GuestStay
        {
            PgOwnerId = bed.PgOwnerId,
            PropertyId = bed.PropertyId,
            GuestUserId = guestUser.Id,
            BedId = bed.Id,
            CheckInDate = checkInDate,
            AgreedMonthlyRent = agreedRent,
            DepositPaid = request.InitialPaymentOption == InitialPaymentOption.RentAndDeposit ? deposit : 0m,
            IdProofType = TrimToNull(request.IdProofType),
            IdProofLast4 = validatedLast4,
            IdProofNumber = validatedLast4 is null ? null : $"XXXX-{validatedLast4}",
            IdProofFileKey = fileKey,
            Gender = TrimToNull(request.Gender),
            PermanentAddress = TrimToNull(request.PermanentAddress),
            OccupationOrCollege = TrimToNull(request.OccupationOrCollege),
            EmergencyContactName = TrimToNull(request.EmergencyContactName),
            EmergencyContactPhone = TrimToNull(request.EmergencyContactPhone),
            InitialPaymentOption = request.InitialPaymentOption,
            BillingCycleType = cycleTerms.BillingCycleType,
            NextDueDate = cycleTerms.NextDueDate,
            InitialProrataDays = cycleTerms.ProrataDays,
            InitialProrataAmount = cycleTerms.ProrataAmount,
            StayStatus = GuestStayStatus.Active,
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };

        bed.Status = BedStatus.Occupied;
        _db.GuestStays.Add(stay);
        await _db.SaveChangesAsync(cancellationToken);

        var billingMonth = _rentService.FormatBillingMonth(checkInDate.Year, checkInDate.Month);
        var otherCharges = request.InitialPaymentOption == InitialPaymentOption.RentAndDeposit ? deposit : 0m;
        var initialBaseRent = cycleTerms.InitialRent;
        var totalAmount = _rentService.CalculateInvoiceTotal(initialBaseRent, 0m, otherCharges, 0m, 0m);
        var today = _rentService.GetBillingToday();
        var dueDate = cycleTerms.NextDueDate;
        if (dueDate < today)
        {
            dueDate = today.AddDays(3);
        }

        var paymentSettings = await _db.PropertyPaymentSettings
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.PropertyId == bed.PropertyId, cancellationToken);

        var allowCashfree = paymentSettings?.EnableCashfree ?? true;
        var allowDirectUpi = paymentSettings?.EnableDirectUpi ?? false;
        var allowCash = paymentSettings?.EnableCash ?? true;

        var resolvedMethod = !string.IsNullOrWhiteSpace(request.PaymentMethod)
            ? request.PaymentMethod.Trim()
            : request.ManualPaymentMode switch
            {
                OnboardingManualPaymentMode.Cash => "Cash",
                OnboardingManualPaymentMode.Upi => "DirectUpi",
                _ => allowCashfree ? "Cashfree" : (allowDirectUpi ? "DirectUpi" : "Cash")
            };

        if (string.Equals(resolvedMethod, "Cashfree", StringComparison.OrdinalIgnoreCase) && !allowCashfree)
        {
            throw new InvalidOperationException("Cashfree gateway is disabled for this property in Rules & Payment Settings.");
        }
        if (string.Equals(resolvedMethod, "DirectUpi", StringComparison.OrdinalIgnoreCase) && !allowDirectUpi)
        {
            throw new InvalidOperationException("Direct UPI is disabled for this property in Rules & Payment Settings.");
        }
        if (string.Equals(resolvedMethod, "Cash", StringComparison.OrdinalIgnoreCase) && !allowCash)
        {
            throw new InvalidOperationException("Cash payment is disabled for this property in Rules & Payment Settings.");
        }

        var isPaid = request.ManualPaymentMode != OnboardingManualPaymentMode.NotPaid;
        var isAwaitingScreenshot = !isPaid && request.AwaitingScreenshot &&
            string.Equals(resolvedMethod, "DirectUpi", StringComparison.OrdinalIgnoreCase);
        var creditedBookingAmount = convertingBooking is not null && convertingBooking.PaymentStatus == AdvancePaymentStatus.Paid
            ? Math.Min(totalAmount, Math.Round(convertingBooking.TokenAmount, 2, MidpointRounding.AwayFromZero))
            : 0m;
        var amountPaid = isPaid ? totalAmount : creditedBookingAmount;

        if (convertingBooking is not null)
        {
            convertingBooking.BookingStatus = BookingStatus.CheckedIn;
            stay.DepositPaid = Math.Max(stay.DepositPaid, creditedBookingAmount);
        }

        var invoice = new RentInvoice
        {
            PgOwnerId = bed.PgOwnerId,
            PropertyId = bed.PropertyId,
            StayId = stay.Id,
            BillingMonth = billingMonth,
            BaseRent = initialBaseRent,
            ElectricityCharges = 0m,
            OtherCharges = otherCharges,
            LateFee = 0m,
            Discount = 0m,
            TotalAmount = totalAmount,
            AmountPaid = amountPaid,
            DueDate = dueDate,
            Status = _rentService.ComputeInvoiceStatus(totalAmount, amountPaid, dueDate, today),
            PaymentMethod = resolvedMethod,
            VerificationStatus = isPaid ? "Paid" : (isAwaitingScreenshot ? "AwaitingScreenshot" : "Pending"),
            Property = bed.Property,
            Stay = stay
        };

        _db.RentInvoices.Add(invoice);
        await _db.SaveChangesAsync(cancellationToken);

        if (creditedBookingAmount > 0m)
        {
            _db.PaymentTransactions.Add(new PaymentTransaction
            {
                PgOwnerId = bed.PgOwnerId,
                PropertyId = bed.PropertyId,
                InvoiceId = invoice.Id,
                GatewayOrderId = convertingBooking!.OnboardingPayment?.CashfreeLinkId,
                GatewayPaymentId = convertingBooking.OnboardingPayment?.TransactionId ?? $"BOOK-{convertingBooking.Id}",
                Amount = creditedBookingAmount,
                PaymentMode = convertingBooking.PaymentMode == OnboardingPaymentMode.Online ? PaymentMode.Cashfree : PaymentMode.Cash,
                ApprovalStatus = PaymentApprovalStatus.Approved,
                PaidAt = DateTime.UtcNow
            });
            await _db.SaveChangesAsync(cancellationToken);
        }

        var remainingToCollect = Math.Max(0m, Math.Round(totalAmount - creditedBookingAmount, 2, MidpointRounding.AwayFromZero));
        if (isPaid && remainingToCollect > 0m)
        {
            var mappedMode = request.ManualPaymentMode switch
            {
                OnboardingManualPaymentMode.Cash => PaymentMode.Cash,
                OnboardingManualPaymentMode.Upi => PaymentMode.Upi,
                OnboardingManualPaymentMode.BankTransfer => PaymentMode.BankTransfer,
                _ => PaymentMode.Cash
            };

            _db.PaymentTransactions.Add(new PaymentTransaction
            {
                PgOwnerId = bed.PgOwnerId,
                PropertyId = bed.PropertyId,
                InvoiceId = invoice.Id,
                GatewayPaymentId = TrimToNull(request.PaymentReference),
                UtrReference = TrimToNull(request.PaymentReference),
                Amount = remainingToCollect,
                PaymentMode = mappedMode,
                PaymentMethod = resolvedMethod,
                VerificationStatus = "Paid",
                ApprovalStatus = PaymentApprovalStatus.Approved,
                VerifiedAt = DateTimeOffset.UtcNow,
                PaidAt = DateTime.UtcNow
            });
            await _db.SaveChangesAsync(cancellationToken);
        }
        else if (isAwaitingScreenshot && remainingToCollect > 0m)
        {
            _db.OnboardingPayments.Add(new OnboardingPayment
            {
                PgOwnerId = bed.PgOwnerId,
                PropertyId = bed.PropertyId,
                PaymentType = OnboardingPaymentType.Registration,
                GuestStayId = stay.Id,
                GuestUserId = guestUser.Id,
                GuestName = guestUser.FullName,
                GuestPhone = guestUser.Phone,
                GuestPhoneNormalized = guestUser.Phone.Length > 10 ? guestUser.Phone[^10..] : guestUser.Phone,
                GuestEmail = guestUser.Email,
                RoomNumber = bed.Unit.Name,
                BedLabel = bed.BedLabel,
                Amount = remainingToCollect,
                PaymentMode = OnboardingPaymentMode.Cash,
                PaymentMethod = "DirectUpi",
                VerificationStatus = "AwaitingScreenshot",
                PaymentStatus = OnboardingPaymentStatus.Pending,
                CreatedAt = DateTime.UtcNow
            });
            await _db.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);

        stay.Property = bed.Property;
        stay.Bed = bed;
        stay.GuestUser = guestUser;
        invoice.Property = bed.Property;
        invoice.Stay = stay;

        if (invoice.Status == InvoiceStatus.Paid)
        {
            try
            {
                await _invoiceReceiptService.TrySendPaymentReceiptAsync(invoice, baseUrl, cancellationToken);
            }
            catch (Exception pdfEx)
            {
                _logger.LogWarning(pdfEx, "Non-blocking receipt PDF dispatch failed for Manual Onboarding Invoice #{InvoiceId}.", invoice.Id);
            }
        }

        var payToken = _publicPaymentTokenService.CreateInvoiceToken(invoice.Id, invoice.PgOwnerId);
        var directPayUrl = $"{baseUrl}/pay/{invoice.Id}";
        var signedPayUrl = $"{baseUrl}/pay/{payToken}";

        ManualOnboardingCashfreeDto? cashfreeDto = null;
        if (!isPaid && !isAwaitingScreenshot && allowCashfree && invoice.TotalAmount > 0m && _cashfreeService.IsConfiguredForProperty(bed.Property))
        {
            try
            {
                var returnUrl = $"{baseUrl}/payment-status?order_id={{order_id}}&invoice_id={invoice.Id}";
                var cfOrder = await _cashfreeService.CreateOrderAsync(
                    bed.Property,
                    invoice,
                    invoice.TotalAmount,
                    returnUrl,
                    cancellationToken);

                invoice.GatewayOrderId = cfOrder.OrderId;
                invoice.CashfreePaymentSessionId = cfOrder.PaymentSessionId;
                await _db.SaveChangesAsync(cancellationToken);

                cashfreeDto = new ManualOnboardingCashfreeDto(
                    cfOrder.OrderId,
                    cfOrder.PaymentSessionId,
                    directPayUrl,
                    cfOrder.Environment,
                    cfOrder.IsSimulated);
            }
            catch (Exception cfEx)
            {
                _logger.LogWarning(
                    cfEx,
                    "Cashfree order creation failed during manual onboarding for Invoice #{InvoiceId}; registration kept intact.",
                    invoice.Id);
            }
        }

        WhatsAppDispatchResponseDto waResult;
        if (!isPaid && (isAwaitingScreenshot || !allowCashfree || cashfreeDto is not null))
        {
            var roomBedLabel = FormatRoomBedLabel(bed.Unit.Name, bed.BedLabel) ?? $"Bed {bed.BedLabel}";
            var amountDue = Math.Max(0m, invoice.TotalAmount - invoice.AmountPaid);
            var exclResult = await _whatsAppNotificationService.SendExclusivePaymentRequestAsync(
                bed.Property,
                paymentSettings,
                guestUser.Phone,
                guestUser.FullName,
                roomBedLabel,
                amountDue,
                directPayUrl,
                baseUrl,
                cancellationToken);

            try
            {
                _db.CommunicationLogs.Add(new CommunicationLog
                {
                    PgOwnerId = stay.PgOwnerId,
                    PropertyId = stay.PropertyId,
                    GuestId = guestUser.Id,
                    GuestName = guestUser.FullName,
                    RecipientPhone = exclResult.NormalizedPhone ?? WhatsAppNotificationService.NormalizePhoneNumber(guestUser.Phone),
                    TemplateName = exclResult.UsedTemplateFallback ? "exclusive_payment_request" : null,
                    ExternalMessageId = exclResult.ExternalId,
                    ErrorMessage = exclResult.Success ? null : exclResult.ErrorMessage,
                    Type = CommunicationType.RentReminder,
                    Channel = CommunicationChannel.WhatsApp,
                    MessageBody = $"Payment request (INR {amountDue:0.##}) for {bed.Property.Name} ({roomBedLabel})",
                    Status = exclResult.Success ? CommunicationStatus.Sent : CommunicationStatus.Failed,
                    SentAt = DateTime.UtcNow
                });
                await _db.SaveChangesAsync(cancellationToken);
            }
            catch (Exception logEx)
            {
                _logger.LogWarning(logEx, "Failed to persist ExclusivePaymentRequest CommunicationLog for Stay #{StayId}.", stay.Id);
            }

            waResult = new WhatsAppDispatchResponseDto(
                exclResult.Success,
                exclResult.Simulated,
                exclResult.NormalizedPhone,
                exclResult.HttpStatusCode,
                exclResult.ExternalId,
                exclResult.UsedTemplateFallback,
                exclResult.MetaErrorCode,
                exclResult.ErrorMessage,
                string.Empty,
                exclResult.WhatsAppShareUrl,
                exclResult.Provider);
        }
        else
        {
            waResult = await TrySendManualGuestWelcomeWhatsAppAsync(
                stay,
                invoice,
                directPayUrl,
                payToken,
                cancellationToken);
        }
        var waWarning = !waResult.Success;
        var waWarningMessage = waWarning
            ? (waResult.ErrorMessage ?? "Guest was registered, but the WhatsApp welcome notification could not be delivered.")
            : null;
        var waStatus = new ManualOnboardingWhatsAppStatusDto(
            Sent: waResult.Success,
            Simulated: waResult.Simulated,
            Error: waWarningMessage,
            TemplateName: _whatsAppOptions.CurrentValue.WelcomeTemplateName,
            NormalizedPhone: waResult.NormalizedPhone);

        return new ManualOnboardingResultDto(
            DomainMappers.ToGuestStayDto(stay),
            DomainMappers.ToRentInvoiceDto(invoice),
            signedPayUrl,
            waResult,
            directPayUrl,
            waResult.WhatsappShareUrl,
            waWarning,
            waWarningMessage,
            cashfreeDto,
            waStatus);
    }

    public async Task<GuestOnboardingInviteDto> CreateSelfOnboardingInviteAsync(
        CreateGuestOnboardingInviteRequest request,
        string frontendBaseUrl,
        int? createdByUserId,
        CancellationToken cancellationToken = default)
    {
        if (!OnboardingSecurityHelper.TryNormalizeIndianMobile(request.WhatsAppNumber, out var normalizedMobile))
        {
            throw new InvalidOperationException("Enter a valid 10-digit Indian mobile number (starting with 6-9).");
        }

        if (request.AgreedMonthlyRent <= 0m)
        {
            throw new InvalidOperationException("Monthly rent must be greater than 0.");
        }

        if (request.SecurityDepositAmount < 0m)
        {
            throw new InvalidOperationException("Security deposit cannot be negative.");
        }

        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);

        await LockBedRowAsync(request.BedId, cancellationToken);

        var bed = await _db.Beds
            .Include(b => b.Property)
            .Include(b => b.Unit)
                .ThenInclude(u => u.Floor)
            .Include(b => b.Unit)
                .ThenInclude(u => u.Beds)
            .FirstOrDefaultAsync(b => b.Id == request.BedId, cancellationToken)
            ?? throw new KeyNotFoundException("Selected bed was not found in your scope.");

        await ReleaseExpiredHoldOnBedIfAnyAsync(bed, cancellationToken);

        if (bed.Status != BedStatus.Vacant)
        {
            throw new InvalidOperationException($"Bed '{bed.BedLabel}' is currently {bed.Status} and cannot be held for onboarding.");
        }

        await EnsureNoActiveBookingOrInviteAsync(bed, cancellationToken);

        var rawToken = OnboardingSecurityHelper.GenerateSecureToken();
        var tokenHash = OnboardingSecurityHelper.HashToken(rawToken);
        var holdHours = Math.Max(1, _onboardingOptions.CurrentValue.InviteHoldHours);
        var now = DateTime.UtcNow;

        var agreedRent = Math.Round(request.AgreedMonthlyRent, 2, MidpointRounding.AwayFromZero);
        var deposit = Math.Round(request.SecurityDepositAmount, 2, MidpointRounding.AwayFromZero);
        var effectiveCheckIn = request.CheckInDate == default ? DateOnly.FromDateTime(now) : request.CheckInDate;
        var cycleTerms = RentCalculationService.ComputeBillingCycleTerms(effectiveCheckIn, agreedRent, request.BillingCycleType);

        var invite = new GuestOnboardingInvite
        {
            PgOwnerId = bed.PgOwnerId,
            PropertyId = bed.PropertyId,
            UnitId = bed.UnitId,
            BedId = bed.Id,
            GuestName = request.GuestName.Trim(),
            WhatsAppNumber = normalizedMobile,
            AgreedMonthlyRent = agreedRent,
            SecurityDepositAmount = deposit,
            InitialPaymentOption = request.InitialPaymentOption,
            BillingCycleType = cycleTerms.BillingCycleType,
            NextDueDate = cycleTerms.NextDueDate,
            InitialProrataDays = cycleTerms.ProrataDays,
            InitialProrataAmount = cycleTerms.ProrataAmount,
            OnboardingToken = null,
            TokenHash = tokenHash,
            OnboardingStatus = GuestOnboardingStatus.LinkSent,
            CheckInDate = effectiveCheckIn,
            ExpiresAtUtc = now.AddHours(holdHours),
            CreatedByUserId = createdByUserId,
            CreatedAt = now
        };

        bed.Status = BedStatus.Reserved;

        _db.GuestOnboardingInvites.Add(invite);
        await _db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        invite.Property = bed.Property;
        invite.Unit = bed.Unit;
        invite.Bed = bed;

        var baseUrl = ResolveFrontendBaseUrl(frontendBaseUrl);
        var waResult = await SendInviteWelcomeWhatsAppAsync(invite, rawToken, baseUrl, cancellationToken);

        return ToInviteDto(invite, baseUrl, waResult, rawToken);
    }

    public async Task<GuestOnboardingInviteDto> CancelInviteAsync(
        int inviteId,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);

        var invite = await _db.GuestOnboardingInvites
            .Include(i => i.Property)
            .Include(i => i.Unit)
                .ThenInclude(u => u.Floor)
            .Include(i => i.Unit)
                .ThenInclude(u => u.Beds)
            .Include(i => i.Bed)
            .FirstOrDefaultAsync(i => i.Id == inviteId, cancellationToken)
            ?? throw new KeyNotFoundException("Onboarding invite not found in your scope.");

        if (invite.OnboardingStatus is GuestOnboardingStatus.Active or GuestOnboardingStatus.Cancelled)
        {
            throw new InvalidOperationException($"Invite cannot be cancelled from status {invite.OnboardingStatus}.");
        }

        await LockBedRowAsync(invite.BedId, cancellationToken);

        var now = DateTime.UtcNow;
        invite.OnboardingStatus = GuestOnboardingStatus.Cancelled;
        invite.CancelledAtUtc = now;

        if (invite.PaymentReceivedAmount > 0m || invite.PaidAtUtc.HasValue)
        {
            invite.RefundRequired = true;
            invite.RefundReason ??= $"Invite cancelled after payment of INR {invite.PaymentReceivedAmount:F2} was received. Refund required.";
        }

        if (invite.Bed.Status == BedStatus.Reserved)
        {
            invite.Bed.Status = BedStatus.Vacant;
        }

        await _db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return ToInviteDto(invite, ResolveFrontendBaseUrl(null));
    }

    public async Task<GuestOnboardingInviteDto> ResendInviteWhatsAppAsync(
        int inviteId,
        string frontendBaseUrl,
        CancellationToken cancellationToken = default)
    {
        var invite = await _db.GuestOnboardingInvites
            .Include(i => i.Property)
            .Include(i => i.Unit)
                .ThenInclude(u => u.Floor)
            .Include(i => i.Unit)
                .ThenInclude(u => u.Beds)
            .Include(i => i.Bed)
            .FirstOrDefaultAsync(i => i.Id == inviteId, cancellationToken)
            ?? throw new KeyNotFoundException("Onboarding invite not found in your scope.");

        if (invite.OnboardingStatus is not (GuestOnboardingStatus.LinkSent or GuestOnboardingStatus.Opened or GuestOnboardingStatus.DetailsSubmitted))
        {
            throw new InvalidOperationException($"Invite cannot be resent while status is {invite.OnboardingStatus}.");
        }

        var rawToken = OnboardingSecurityHelper.GenerateSecureToken();
        invite.TokenHash = OnboardingSecurityHelper.HashToken(rawToken);
        invite.OnboardingToken = null;
        invite.ExpiresAtUtc = DateTime.UtcNow.AddHours(Math.Max(1, _onboardingOptions.CurrentValue.InviteHoldHours));
        await _db.SaveChangesAsync(cancellationToken);

        var baseUrl = ResolveFrontendBaseUrl(frontendBaseUrl);
        var waResult = await SendInviteWelcomeWhatsAppAsync(invite, rawToken, baseUrl, cancellationToken);
        return ToInviteDto(invite, baseUrl, waResult, rawToken);
    }

    public async Task<PublicOnboardingInviteDetailDto?> GetPublicInviteByTokenAsync(
        string token,
        string frontendBaseUrl,
        CancellationToken cancellationToken = default)
    {
        var invite = await FindPublicInviteByTokenAsync(token, asNoTracking: false, cancellationToken);
        if (invite is null)
        {
            return null;
        }

        await ExpireInviteIfPastDueAsync(invite, cancellationToken);

        if (invite.OnboardingStatus == GuestOnboardingStatus.LinkSent)
        {
            invite.OnboardingStatus = GuestOnboardingStatus.Opened;
            invite.OpenedAtUtc ??= DateTime.UtcNow;
            await _db.SaveChangesAsync(cancellationToken);
        }

        var resolvedBaseUrl = ResolveFrontendBaseUrl(frontendBaseUrl);
        string? directPayPageUrl = null;
        string? receiptPdfUrl = null;
        string? receiptToken = null;
        string? whatsappReceiptUrl = null;

        if (invite.InitialInvoiceId.HasValue)
        {
            receiptToken = _publicPaymentTokenService.CreateInvoiceToken(invite.InitialInvoiceId.Value, invite.PgOwnerId);
            directPayPageUrl = $"{resolvedBaseUrl}/pay/{receiptToken}";
            receiptPdfUrl = $"{resolvedBaseUrl}/invoices/{invite.InitialInvoiceId.Value}/pdf?token={Uri.EscapeDataString(receiptToken)}";
            var amtText = ComputeInitialPayable(invite.AgreedMonthlyRent, invite.SecurityDepositAmount, invite.InitialPaymentOption).ToString("N2", System.Globalization.CultureInfo.InvariantCulture);
            var waMsg =
                $"Hello {invite.GuestName},\n\n" +
                $"Thank you! Your payment of INR {amtText} for {invite.Property.Name} ({FormatRoomBedLabel(invite.Unit.Name, invite.Bed.BedLabel)}) is confirmed (Invoice INV-{invite.InitialInvoiceId.Value:000}).\n\n" +
                $"Download your Payment Receipt PDF here:\n{receiptPdfUrl}";
            whatsappReceiptUrl = WhatsAppLinkHelper.BuildWhatsAppLink(invite.WhatsAppNumber, waMsg);
        }

        return BuildPublicInviteDetailDto(invite, resolvedBaseUrl, directPayPageUrl, receiptPdfUrl, receiptToken, whatsappReceiptUrl);
    }

    public async Task<OnboardingPaymentVerificationDto> VerifyOnboardingPaymentAsync(
        string token,
        string? orderIdOverride = null,
        CancellationToken cancellationToken = default)
    {
        var invite = await FindPublicInviteByTokenAsync(token, asNoTracking: false, cancellationToken)
            ?? throw new KeyNotFoundException("Onboarding invite link is invalid.");

        await ExpireInviteIfPastDueAsync(invite, cancellationToken);

        if (invite.OnboardingStatus == GuestOnboardingStatus.Active)
        {
            return new OnboardingPaymentVerificationDto(
                Status: "PAID",
                OnboardingStatus: invite.OnboardingStatus.ToString(),
                GatewayOrderId: invite.GatewayOrderId,
                GatewayStatus: "PAID",
                PaymentId: null,
                AmountPaid: invite.PaymentReceivedAmount,
                InvoiceStatus: "Paid",
                Message: "Payment verified and stay is active.");
        }

        if (invite.OnboardingStatus is GuestOnboardingStatus.Expired or GuestOnboardingStatus.Cancelled)
        {
            return new OnboardingPaymentVerificationDto(
                Status: invite.OnboardingStatus.ToString().ToUpperInvariant(),
                OnboardingStatus: invite.OnboardingStatus.ToString(),
                GatewayOrderId: invite.GatewayOrderId,
                GatewayStatus: invite.OnboardingStatus.ToString().ToUpperInvariant(),
                PaymentId: null,
                AmountPaid: invite.PaymentReceivedAmount,
                InvoiceStatus: null,
                Message: $"Onboarding invite is {invite.OnboardingStatus.ToString().ToLowerInvariant()}.");
        }

        RentInvoice? invoice = null;
        if (invite.InitialInvoiceId.HasValue)
        {
            invoice = await _db.RentInvoices
                .IgnoreQueryFilters()
                .Include(i => i.Property)
                .Include(i => i.Stay)
                    .ThenInclude(s => s.GuestUser)
                .FirstOrDefaultAsync(i => i.Id == invite.InitialInvoiceId.Value, cancellationToken);
        }

        var referenceId = !string.IsNullOrWhiteSpace(orderIdOverride)
            ? orderIdOverride.Trim()
            : !string.IsNullOrWhiteSpace(invite.GatewayOrderId)
                ? invite.GatewayOrderId.Trim()
                : invoice?.GatewayOrderId?.Trim();

        if (invoice is null && !string.IsNullOrWhiteSpace(referenceId))
        {
            invoice = await _db.RentInvoices
                .IgnoreQueryFilters()
                .Include(i => i.Property)
                .Include(i => i.Stay)
                    .ThenInclude(s => s.GuestUser)
                .FirstOrDefaultAsync(i => i.GatewayOrderId == referenceId, cancellationToken);
        }

        if (invoice is null)
        {
            return new OnboardingPaymentVerificationDto(
                Status: "PENDING",
                OnboardingStatus: invite.OnboardingStatus.ToString(),
                GatewayOrderId: referenceId,
                GatewayStatus: null,
                PaymentId: null,
                AmountPaid: 0m,
                InvoiceStatus: null,
                Message: "Initial invoice has not been generated yet. Please complete the registration form.");
        }

        if (invoice.Status == InvoiceStatus.Paid)
        {
            // Idempotently ensure invite, stay, and bed are active if invoice was already paid via another path
            if (invite.GuestStay is not null)
            {
                invite.GuestStay.StayStatus = GuestStayStatus.Active;
                invite.GuestStay.IsActive = true;
            }
            invite.Bed.Status = BedStatus.Occupied;
            invite.OnboardingStatus = GuestOnboardingStatus.Active;
            invite.PaidAtUtc ??= DateTime.UtcNow;
            invite.CompletedAt ??= DateTime.UtcNow;
            if (invite.PaymentReceivedAmount <= 0m)
            {
                invite.PaymentReceivedAmount = invoice.AmountPaid;
            }
            await _db.SaveChangesAsync(cancellationToken);

            return new OnboardingPaymentVerificationDto(
                Status: "PAID",
                OnboardingStatus: invite.OnboardingStatus.ToString(),
                GatewayOrderId: referenceId,
                GatewayStatus: "PAID",
                PaymentId: null,
                AmountPaid: invoice.AmountPaid,
                InvoiceStatus: invoice.Status.ToString(),
                Message: "Payment confirmed and stay activated.");
        }

        if (string.IsNullOrWhiteSpace(referenceId))
        {
            return new OnboardingPaymentVerificationDto(
                Status: "PENDING",
                OnboardingStatus: invite.OnboardingStatus.ToString(),
                GatewayOrderId: null,
                GatewayStatus: "NOT_CREATED",
                PaymentId: null,
                AmountPaid: invoice.AmountPaid,
                InvoiceStatus: invoice.Status.ToString(),
                Message: "No Cashfree order or payment link reference is attached to this onboarding invite yet.");
        }

        if (!_cashfreeService.IsConfiguredForProperty(invite.Property))
        {
            return new OnboardingPaymentVerificationDto(
                Status: "PENDING",
                OnboardingStatus: invite.OnboardingStatus.ToString(),
                GatewayOrderId: referenceId,
                GatewayStatus: "UNCONFIGURED",
                PaymentId: null,
                AmountPaid: invoice.AmountPaid,
                InvoiceStatus: invoice.Status.ToString(),
                Message: "Cashfree credentials are not configured for this property.",
                Error: "Cashfree AppId / SecretKey missing.");
        }

        _logger.LogInformation(
            "Actively verifying Cashfree payment for Invite #{InviteId}, Invoice #{InvoiceId}, ref={ReferenceId}",
            invite.Id, invoice.Id, referenceId);

        try
        {
            bool isPaid;
            string gatewayStatus;
            string? paymentId;
            decimal amountPaid;
            var paymentMode = PaymentMode.Cashfree;

            var looksLikeOrderId = referenceId.StartsWith("INV_", StringComparison.OrdinalIgnoreCase) ||
                                   referenceId.StartsWith("cf_", StringComparison.OrdinalIgnoreCase);

            if (looksLikeOrderId)
            {
                var orderRes = await _cashfreeService.VerifyOrderAsync(referenceId, invite.Property, cancellationToken);
                isPaid = orderRes.IsPaid;
                gatewayStatus = orderRes.OrderStatus;
                paymentId = orderRes.PaymentId;
                amountPaid = orderRes.AmountPaid;
                paymentMode = CashfreeService.MapPaymentMode(orderRes.PaymentGroup);
            }
            else
            {
                try
                {
                    var linkRes = await _cashfreeService.VerifyPaymentLinkAsync(referenceId, invite.Property, cancellationToken);
                    isPaid = linkRes.IsPaid;
                    gatewayStatus = linkRes.LinkStatus;
                    paymentId = linkRes.TransactionId;
                    amountPaid = linkRes.AmountPaid;
                }
                catch (InvalidOperationException linkEx) when (linkEx.Message.Contains("(404)", StringComparison.Ordinal))
                {
                    _logger.LogInformation(
                        "Cashfree link lookup returned 404 for {ReferenceId}; retrying as order ID.", referenceId);
                    var orderRes = await _cashfreeService.VerifyOrderAsync(referenceId, invite.Property, cancellationToken);
                    isPaid = orderRes.IsPaid;
                    gatewayStatus = orderRes.OrderStatus;
                    paymentId = orderRes.PaymentId;
                    amountPaid = orderRes.AmountPaid;
                    paymentMode = CashfreeService.MapPaymentMode(orderRes.PaymentGroup);
                }
            }

            if (!isPaid)
            {
                var normalized = (gatewayStatus ?? "PENDING").Trim().ToUpperInvariant();
                var isTerminalFailure = normalized is "EXPIRED" or "CANCELLED" or "TERMINATED" or "FAILED";
                return new OnboardingPaymentVerificationDto(
                    Status: isTerminalFailure ? "FAILED" : "PENDING",
                    OnboardingStatus: invite.OnboardingStatus.ToString(),
                    GatewayOrderId: referenceId,
                    GatewayStatus: normalized,
                    PaymentId: null,
                    AmountPaid: amountPaid,
                    InvoiceStatus: invoice.Status.ToString(),
                    Message: isTerminalFailure
                        ? $"Cashfree status: {normalized}. Please try paying again."
                        : $"Order status: {normalized} — waiting for bank confirmation.");
            }

            var expectedBalance = Math.Max(0m, invoice.TotalAmount - invoice.AmountPaid);
            var amountToRecord = amountPaid > 0m ? amountPaid : expectedBalance;
            var resolvedPaymentId = !string.IsNullOrWhiteSpace(paymentId) ? paymentId : $"cf_verify_{referenceId}";

            var activation = await ActivateFromCashfreeWebhookAsync(
                invoice,
                referenceId,
                resolvedPaymentId,
                amountToRecord,
                paymentMode,
                cancellationToken);

            if (!activation.Success)
            {
                var isAmountMismatch = string.Equals(activation.Status, "amount_mismatch", StringComparison.OrdinalIgnoreCase);
                var mismatchMsg = isAmountMismatch
                    ? $"Paid ₹{amountToRecord:N2}, but invoice expects ₹{expectedBalance:N2}. Please review invoice charges."
                    : (activation.ErrorMessage ?? "Payment received but could not activate stay.");

                if (isAmountMismatch)
                {
                    _logger.LogWarning(
                        "Cashfree amount mismatch on Invite #{InviteId} (Invoice #{InvoiceId}, ref={ReferenceId}): Cashfree paid={Paid}, Invite payable={InvitePayable}, Invoice balance={InvoiceBalance}.",
                        invite.Id, invoice.Id, referenceId, amountToRecord,
                        ComputeInitialPayable(invite.AgreedMonthlyRent, invite.SecurityDepositAmount, invite.InitialPaymentOption),
                        expectedBalance);
                }

                return new OnboardingPaymentVerificationDto(
                    Status: isAmountMismatch ? "AMOUNT_MISMATCH" : "PENDING",
                    OnboardingStatus: invite.OnboardingStatus.ToString(),
                    GatewayOrderId: referenceId,
                    GatewayStatus: isAmountMismatch ? "AMOUNT_MISMATCH" : gatewayStatus,
                    PaymentId: resolvedPaymentId,
                    AmountPaid: amountToRecord,
                    InvoiceStatus: activation.InvoiceStatus.ToString(),
                    Message: mismatchMsg,
                    Error: activation.ErrorMessage);
            }

            return new OnboardingPaymentVerificationDto(
                Status: "PAID",
                OnboardingStatus: GuestOnboardingStatus.Active.ToString(),
                GatewayOrderId: referenceId,
                GatewayStatus: "PAID",
                PaymentId: activation.PaymentId,
                AmountPaid: activation.Amount,
                InvoiceStatus: activation.InvoiceStatus.ToString(),
                Message: activation.RefundFlagged
                    ? "Payment received after invite expiry; flagged for owner refund."
                    : "Payment verified and stay activated!");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex,
                "Cashfree active verification failed for Invite #{InviteId}, ref={ReferenceId}",
                invite.Id, referenceId);

            return new OnboardingPaymentVerificationDto(
                Status: "PENDING",
                OnboardingStatus: invite.OnboardingStatus.ToString(),
                GatewayOrderId: referenceId,
                GatewayStatus: "ERROR",
                PaymentId: null,
                AmountPaid: invoice.AmountPaid,
                InvoiceStatus: invoice.Status.ToString(),
                Message: "Unable to verify payment status with Cashfree right now.",
                Error: ex.Message);
        }
    }

    public async Task<PublicOtpResponseDto> RequestPublicOtpAsync(
        string token,
        CancellationToken cancellationToken = default)
    {
        var invite = await FindPublicInviteByTokenAsync(token, asNoTracking: false, cancellationToken)
            ?? throw new KeyNotFoundException("Onboarding invite link is invalid.");

        await ExpireInviteIfPastDueAsync(invite, cancellationToken);

        if (invite.OnboardingStatus is GuestOnboardingStatus.Expired or GuestOnboardingStatus.Cancelled)
        {
            throw new InvalidOperationException($"This onboarding invite is {invite.OnboardingStatus.ToString().ToLowerInvariant()}.");
        }

        if (invite.OnboardingStatus is GuestOnboardingStatus.Active or GuestOnboardingStatus.Paid)
        {
            throw new InvalidOperationException("This onboarding invite has already been completed.");
        }

        var otp = OnboardingSecurityHelper.GenerateOtpCode();
        var ttlMins = Math.Max(1, _onboardingOptions.CurrentValue.OtpExpiryMinutes);
        invite.OtpCodeHash = OnboardingSecurityHelper.HashOtp(otp, invite.TokenHash);
        invite.OtpExpiresAtUtc = DateTime.UtcNow.AddMinutes(ttlMins);
        invite.OtpAttempts = 0;

        if (invite.OnboardingStatus == GuestOnboardingStatus.LinkSent)
        {
            invite.OnboardingStatus = GuestOnboardingStatus.Opened;
            invite.OpenedAtUtc ??= DateTime.UtcNow;
        }

        await _db.SaveChangesAsync(cancellationToken);

        var msg = $"Your PGMS verification OTP for {invite.Property.Name} is {otp}. Valid for {ttlMins} minutes.";
        await _whatsAppService.SendTextMessageAsync(invite.WhatsAppNumber, msg, allowTemplateFallback: true, cancellationToken: cancellationToken);

        var masked = invite.WhatsAppNumber.Length >= 4
            ? $"******{invite.WhatsAppNumber[^4..]}"
            : "****";

        return new PublicOtpResponseDto(
            Success: true,
            Message: $"Verification OTP sent to WhatsApp {masked}.",
            Verified: false,
            MaskedPhone: masked,
            DevOtpPreview: _env.IsDevelopment() ? otp : null);
    }

    public async Task<PublicOtpResponseDto> VerifyPublicOtpAsync(
        string token,
        string otp,
        CancellationToken cancellationToken = default)
    {
        var invite = await FindPublicInviteByTokenAsync(token, asNoTracking: false, cancellationToken)
            ?? throw new KeyNotFoundException("Onboarding invite link is invalid.");

        await ExpireInviteIfPastDueAsync(invite, cancellationToken);

        if (invite.OnboardingStatus is GuestOnboardingStatus.Expired or GuestOnboardingStatus.Cancelled)
        {
            throw new InvalidOperationException($"This onboarding invite is {invite.OnboardingStatus.ToString().ToLowerInvariant()}.");
        }

        if (invite.OnboardingStatus is GuestOnboardingStatus.Active or GuestOnboardingStatus.Paid)
        {
            throw new InvalidOperationException("This onboarding invite has already been completed.");
        }

        if (string.IsNullOrWhiteSpace(invite.OtpCodeHash) || !invite.OtpExpiresAtUtc.HasValue)
        {
            return new PublicOtpResponseDto(false, "Please request an OTP first.", Verified: false);
        }

        if (invite.OtpExpiresAtUtc.Value < DateTime.UtcNow)
        {
            return new PublicOtpResponseDto(false, "OTP has expired. Please request a new OTP.", Verified: false);
        }

        var maxAttempts = Math.Max(1, _onboardingOptions.CurrentValue.MaxOtpAttempts);
        if (invite.OtpAttempts >= maxAttempts)
        {
            return new PublicOtpResponseDto(false, "Too many invalid OTP attempts. Please request a new OTP.", Verified: false);
        }

        if (!OnboardingSecurityHelper.VerifyOtpHash(otp, invite.TokenHash, invite.OtpCodeHash))
        {
            invite.OtpAttempts += 1;
            await _db.SaveChangesAsync(cancellationToken);
            return new PublicOtpResponseDto(false, "Invalid OTP code.", Verified: false);
        }

        invite.OtpVerifiedAtUtc = DateTime.UtcNow;
        invite.OtpCodeHash = null;
        await _db.SaveChangesAsync(cancellationToken);

        return new PublicOtpResponseDto(true, "Mobile number verified.", Verified: true);
    }

    public async Task<CompleteSelfOnboardingResponseDto> CompleteSelfOnboardingAsync(
        string token,
        CompleteSelfOnboardingRequest request,
        string frontendBaseUrl,
        CancellationToken cancellationToken = default)
    {
        if (!request.AcceptedHouseRules)
        {
            throw new InvalidOperationException("You must accept the PG house rules before continuing.");
        }

        var rawLast4 = !string.IsNullOrWhiteSpace(request.IdProofLast4) ? request.IdProofLast4 : request.IdProofNumber;
        string? validatedLast4 = null;
        if (!string.IsNullOrWhiteSpace(rawLast4))
        {
            if (!OnboardingSecurityHelper.TryValidateIdLast4(rawLast4, out validatedLast4, out var last4Error))
            {
                throw new InvalidOperationException(last4Error!);
            }
        }

        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);

        var invite = await FindPublicInviteByTokenAsync(token, asNoTracking: false, cancellationToken)
            ?? throw new KeyNotFoundException("Onboarding invite link is invalid or expired.");

        await LockBedRowAsync(invite.BedId, cancellationToken);

        if (await ExpireInviteIfPastDueAsync(invite, cancellationToken))
        {
            await transaction.CommitAsync(cancellationToken);
            throw new InvalidOperationException("This onboarding invite has expired. Please ask the PG manager for a new link.");
        }

        if (invite.OnboardingStatus is GuestOnboardingStatus.Active or GuestOnboardingStatus.Paid)
        {
            throw new InvalidOperationException("This onboarding invite has already been completed.");
        }

        if (invite.OnboardingStatus == GuestOnboardingStatus.Cancelled)
        {
            throw new InvalidOperationException("This onboarding invite was cancelled by PG management.");
        }

        var normalizedMobile = invite.WhatsAppNumber;
        if (!string.IsNullOrWhiteSpace(request.Phone) && !request.Phone.Contains('*'))
        {
            if (!OnboardingSecurityHelper.TryNormalizeIndianMobile(request.Phone, out var submittedMobile))
            {
                throw new InvalidOperationException("Enter a valid 10-digit Indian mobile number (starting with 6-9).");
            }

            if (!string.Equals(submittedMobile, invite.WhatsAppNumber, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("Mobile number must match the WhatsApp number on this onboarding invite.");
            }

            normalizedMobile = submittedMobile;
        }

        if (invite.Bed.Status is not (BedStatus.Reserved or BedStatus.Vacant))
        {
            throw new InvalidOperationException($"Assigned bed '{invite.Bed.BedLabel}' is no longer available (status: {invite.Bed.Status}).");
        }

        string? fileKey = TrimToNull(request.IdProofFileKey);
        if (!string.IsNullOrWhiteSpace(request.IdProofBase64))
        {
            fileKey = await _fileStorage.SaveIdProofFromDataUrlAsync(invite.PgOwnerId, request.IdProofBase64, cancellationToken);
        }

        var (frontBytes, frontContentType) = DecodeOptionalImageDataUrl(request.AadhaarFrontBase64, "Aadhaar Front");
        var (backBytes, backContentType) = DecodeOptionalImageDataUrl(request.AadhaarBackBase64, "Aadhaar Back");

        if (string.IsNullOrWhiteSpace(fileKey) && (frontBytes is null || backBytes is null))
        {
            throw new InvalidOperationException("Please upload both Aadhaar Card Front and Back images.");
        }

        var normalizedEmail = string.IsNullOrWhiteSpace(request.Email)
            ? $"guest.{invite.PgOwnerId}.{normalizedMobile}@pgms.local"
            : request.Email.Trim().ToLowerInvariant();
        var guestUser = await ResolveOrCreateGuestUserAsync(
            invite.Property,
            request.FullName,
            normalizedEmail,
            normalizedMobile,
            request.DateOfBirth,
            cancellationToken);

        var agreedRent = Math.Round(invite.AgreedMonthlyRent, 2, MidpointRounding.AwayFromZero);
        var deposit = Math.Round(invite.SecurityDepositAmount, 2, MidpointRounding.AwayFromZero);
        var cycleTerms = RentCalculationService.ComputeBillingCycleTerms(invite.CheckInDate, agreedRent, invite.BillingCycleType);
        var effectiveInitialRent = cycleTerms.InitialRent;
        var effectiveNextDue = invite.NextDueDate ?? cycleTerms.NextDueDate;

        GuestStay stay;
        if (invite.GuestStayId.HasValue)
        {
            stay = await _db.GuestStays
                .IgnoreQueryFilters()
                .FirstAsync(s => s.Id == invite.GuestStayId.Value, cancellationToken);
        }
        else
        {
            stay = new GuestStay
            {
                PgOwnerId = invite.PgOwnerId,
                PropertyId = invite.PropertyId,
                GuestUserId = guestUser.Id,
                BedId = invite.BedId,
                CheckInDate = invite.CheckInDate,
                AgreedMonthlyRent = agreedRent,
                DepositPaid = invite.InitialPaymentOption == InitialPaymentOption.RentAndDeposit ? deposit : 0m,
                InitialPaymentOption = invite.InitialPaymentOption,
                BillingCycleType = cycleTerms.BillingCycleType,
                NextDueDate = effectiveNextDue,
                InitialProrataDays = invite.InitialProrataDays ?? cycleTerms.ProrataDays,
                InitialProrataAmount = invite.InitialProrataAmount ?? cycleTerms.ProrataAmount,
                StayStatus = GuestStayStatus.PendingVerification,
                IsActive = false,
                CreatedAt = DateTime.UtcNow
            };
            _db.GuestStays.Add(stay);
        }

        stay.GuestUserId = guestUser.Id;
        stay.IdProofType = TrimToNull(request.IdProofType) ?? "Aadhaar";
        stay.IdProofLast4 = validatedLast4;
        stay.IdProofNumber = !string.IsNullOrWhiteSpace(validatedLast4) ? $"XXXX-{validatedLast4}" : "Aadhaar-Front-Back";
        stay.IdProofFileKey = fileKey;
        if (frontBytes is { Length: > 0 })
        {
            stay.AadhaarFrontImageData = frontBytes;
            stay.AadhaarFrontContentType = frontContentType;
        }
        if (backBytes is { Length: > 0 })
        {
            stay.AadhaarBackImageData = backBytes;
            stay.AadhaarBackContentType = backContentType;
        }
        stay.Gender = TrimToNull(request.Gender);
        stay.PermanentAddress = TrimToNull(request.PermanentAddress);
        stay.OccupationOrCollege = TrimToNull(request.OccupationOrCollege);
        stay.EmergencyContactName = TrimToNull(request.EmergencyContactName);
        stay.EmergencyContactPhone = TrimToNull(request.EmergencyContactPhone);

        invite.Bed.Status = BedStatus.Reserved; // Held until Cashfree webhook confirms payment
        await _db.SaveChangesAsync(cancellationToken);

        var billingMonth = _rentService.FormatBillingMonth(invite.CheckInDate.Year, invite.CheckInDate.Month);
        var otherCharges = invite.InitialPaymentOption == InitialPaymentOption.RentAndDeposit ? deposit : 0m;
        var totalAmount = ComputeInitialPayable(effectiveInitialRent, deposit, invite.InitialPaymentOption);
        var computedCheck = _rentService.CalculateInvoiceTotal(effectiveInitialRent, 0m, otherCharges, 0m, 0m);
        if (Math.Abs(totalAmount - computedCheck) > 0.01m)
        {
            throw new InvalidOperationException(
                $"Onboarding billing mismatch: expected INR {totalAmount:F2} from invite, computed INR {computedCheck:F2}.");
        }
        var today = _rentService.GetBillingToday();
        var dueDate = effectiveNextDue;
        if (dueDate < today)
        {
            // Prevent backdated onboarding check-in dates from accruing late fees before activation
            dueDate = today.AddDays(3);
        }

        RentInvoice invoice;
        if (invite.InitialInvoiceId.HasValue)
        {
            invoice = await _db.RentInvoices
                .IgnoreQueryFilters()
                .FirstAsync(i => i.Id == invite.InitialInvoiceId.Value, cancellationToken);
        }
        else
        {
            invoice = new RentInvoice
            {
                PgOwnerId = invite.PgOwnerId,
                PropertyId = invite.PropertyId,
                StayId = stay.Id,
                BillingMonth = billingMonth,
                BaseRent = effectiveInitialRent,
                ElectricityCharges = 0m,
                OtherCharges = otherCharges,
                LateFee = 0m,
                Discount = 0m,
                TotalAmount = totalAmount,
                AmountPaid = 0m,
                DueDate = dueDate,
                Status = _rentService.ComputeInvoiceStatus(totalAmount, 0m, dueDate, today),
                Property = invite.Property,
                Stay = stay
            };
            _db.RentInvoices.Add(invoice);
            await _db.SaveChangesAsync(cancellationToken);
        }

        var baseUrl = ResolveFrontendBaseUrl(frontendBaseUrl);
        var payToken = _publicPaymentTokenService.CreateInvoiceToken(invoice.Id, invoice.PgOwnerId);
        var directPayUrl = $"{baseUrl}/pay/{payToken}";
        string checkoutUrl = invite.CheckoutPaymentUrl ?? directPayUrl;

        var isCashMode = string.Equals(request.PaymentMode?.Trim(), "Cash", StringComparison.OrdinalIgnoreCase);
        var allowCashfreeSelf = !isCashMode && (invite.Property.PaymentSettings?.EnableCashfree ?? true);
        if (allowCashfreeSelf &&
            string.IsNullOrWhiteSpace(invite.GatewayOrderId) &&
            totalAmount > 0m &&
            _cashfreeService.IsConfiguredForProperty(invite.Property))
        {
            try
            {
                var linkId = $"pgms_inv_{invoice.Id}_{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}_{Guid.NewGuid():N}"[..36];
                var purpose = invite.InitialPaymentOption == InitialPaymentOption.RentAndDeposit
                    ? $"Initial Rent + Deposit ({invite.Property.Name}, Bed {invite.Bed.BedLabel})"
                    : $"Initial Rent ({invite.Property.Name}, Bed {invite.Bed.BedLabel})";

                var returnUrl = $"{baseUrl}/onboard/{Uri.EscapeDataString(token)}?payment=returned&order_id={Uri.EscapeDataString(linkId)}";
                var createdLink = await _cashfreeService.CreatePaymentLinkAsync(
                    invite.Property,
                    linkId,
                    totalAmount,
                    purpose,
                    guestUser.FullName,
                    guestUser.Phone,
                    guestUser.Email,
                    returnUrl,
                    cancellationToken);

                invoice.GatewayOrderId = createdLink.LinkId;
                invite.GatewayOrderId = createdLink.LinkId;
                checkoutUrl = createdLink.LinkUrl;
                await _db.SaveChangesAsync(cancellationToken);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Cashfree payment link creation failed for Invite #{InviteId}; falling back to direct pay page.", invite.Id);
            }
        }

        if ((isCashMode || !allowCashfreeSelf) && totalAmount > 0m)
        {
            var normDigits = new string((guestUser.Phone ?? string.Empty).Where(char.IsDigit).ToArray());
            var last10 = normDigits.Length > 10 ? normDigits[^10..] : normDigits;
            var stalePending = await _db.OnboardingPayments
                .IgnoreQueryFilters()
                .Where(op =>
                    op.PropertyId == invite.PropertyId &&
                    op.PaymentStatus == OnboardingPaymentStatus.Pending &&
                    (op.GuestStayId == stay.Id ||
                     ((op.GuestPhoneNormalized == last10 || op.GuestPhone.EndsWith(last10)) &&
                      op.BedLabel == invite.Bed.BedLabel)))
                .ToListAsync(cancellationToken);

            foreach (var stale in stalePending)
            {
                stale.VerificationStatus = "Superseded";
                stale.UpdatedAt = DateTime.UtcNow;
            }
        }

        if (isCashMode && totalAmount > 0m)
        {
            invoice.PaymentMethod = "Cash";
            invoice.VerificationStatus = "AwaitingCashApproval";
            _db.OnboardingPayments.Add(new OnboardingPayment
            {
                PgOwnerId = invite.PgOwnerId,
                PropertyId = invite.PropertyId,
                PaymentType = OnboardingPaymentType.Registration,
                GuestStayId = stay.Id,
                GuestUserId = guestUser.Id,
                GuestName = guestUser.FullName,
                GuestPhone = guestUser.Phone,
                GuestPhoneNormalized = guestUser.Phone.Length > 10 ? guestUser.Phone[^10..] : guestUser.Phone,
                GuestEmail = guestUser.Email,
                RoomNumber = invite.Unit.Name,
                BedLabel = invite.Bed.BedLabel,
                Amount = totalAmount,
                PaymentMode = OnboardingPaymentMode.Cash,
                PaymentMethod = "Cash",
                VerificationStatus = "AwaitingCashApproval",
                PaymentStatus = OnboardingPaymentStatus.Pending,
                CreatedAt = DateTime.UtcNow
            });
            checkoutUrl = null;
        }
        else if (!allowCashfreeSelf && totalAmount > 0m)
        {
            invoice.PaymentMethod = "DirectUpi";
            invoice.VerificationStatus = "AwaitingScreenshot";
            _db.OnboardingPayments.Add(new OnboardingPayment
            {
                PgOwnerId = invite.PgOwnerId,
                PropertyId = invite.PropertyId,
                PaymentType = OnboardingPaymentType.Registration,
                GuestStayId = stay.Id,
                GuestUserId = guestUser.Id,
                GuestName = guestUser.FullName,
                GuestPhone = guestUser.Phone,
                GuestPhoneNormalized = guestUser.Phone.Length > 10 ? guestUser.Phone[^10..] : guestUser.Phone,
                GuestEmail = guestUser.Email,
                RoomNumber = invite.Unit.Name,
                BedLabel = invite.Bed.BedLabel,
                Amount = totalAmount,
                PaymentMode = OnboardingPaymentMode.Cash,
                PaymentMethod = "DirectUpi",
                VerificationStatus = "AwaitingScreenshot",
                PaymentStatus = OnboardingPaymentStatus.Pending,
                CreatedAt = DateTime.UtcNow
            });
            checkoutUrl = null;
        }

        invite.GuestEmail = normalizedEmail;
        invite.AcceptedHouseRules = true;
        invite.AcceptedHouseRulesAtUtc ??= DateTime.UtcNow;
        invite.GuestStayId = stay.Id;
        invite.InitialInvoiceId = invoice.Id;
        invite.CheckoutPaymentUrl = checkoutUrl;
        invite.OnboardingStatus = GuestOnboardingStatus.DetailsSubmitted;
        invite.DetailsSubmittedAtUtc ??= DateTime.UtcNow;

        await _db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        string? waShareUrl = null;
        var ps = invite.Property.PaymentSettings;
        var hasUpiDetails = ps is not null && (ps.UpiQrImageData is { Length: > 0 } || !string.IsNullOrWhiteSpace(ps.UpiId) || !string.IsNullOrWhiteSpace(ps.UpiMobileNumber));
        if (totalAmount > 0m && ((isCashMode && hasUpiDetails) || (!isCashMode && !allowCashfreeSelf)))
        {
            try
            {
                var floorLabel = invite.Unit.Floor?.Label ?? $"Floor {invite.Unit.Floor?.Level ?? 0}";
                var roomBedText = FormatRoomBedLabel(invite.Unit.Name, invite.Bed.BedLabel) ?? $"Bed {invite.Bed.BedLabel}";
                var excl = await _whatsAppNotificationService.SendExclusivePaymentRequestAsync(
                    invite.Property,
                    invite.Property.PaymentSettings,
                    guestUser.Phone,
                    guestUser.FullName,
                    $"{floorLabel} · {roomBedText}",
                    totalAmount,
                    cashfreePaymentLink: null,
                    publicBaseUrl: baseUrl,
                    forceDirectUpi: true,
                    cancellationToken: cancellationToken);
                waShareUrl = excl.WhatsAppShareUrl;
            }
            catch (Exception waEx)
            {
                _logger.LogWarning(waEx, "Non-blocking WhatsApp payment request failed for Invite #{InviteId}.", invite.Id);
            }
        }

        var optionLabel = invite.InitialPaymentOption == InitialPaymentOption.RentAndDeposit
            ? "First Month Rent + Security Deposit"
            : "First Month Rent Only";

        return new CompleteSelfOnboardingResponseDto(
            stay.Id,
            invoice.Id,
            invoice.BillingMonth,
            invoice.TotalAmount,
            optionLabel,
            isCashMode ? string.Empty : (checkoutUrl ?? string.Empty),
            isCashMode ? string.Empty : directPayUrl,
            null,
            isCashMode
                ? $"Registration submitted! Please pay INR {totalAmount:F2} in cash at the PG desk. Your bed will activate once approved by the PG Owner/Manager."
                : (allowCashfreeSelf
                    ? "Details saved! Complete payment via Cashfree to activate your stay."
                    : "Details saved! Please pay via Direct UPI and reply with your payment screenshot on WhatsApp."),
            waShareUrl,
            invite.OnboardingStatus.ToString(),
            isCashMode ? "Cash" : "Online");
    }

    public async Task<WebhookActivationResult> ActivateFromCashfreeWebhookAsync(
        RentInvoice invoice,
        string? orderId,
        string paymentId,
        decimal amountInr,
        PaymentMode paymentMode,
        CancellationToken cancellationToken = default)
    {
        var roundedAmount = Math.Round(amountInr, 2, MidpointRounding.AwayFromZero);

        var invite = await _db.GuestOnboardingInvites
            .IgnoreQueryFilters()
            .Include(i => i.Bed)
            .Include(i => i.GuestStay)
            .FirstOrDefaultAsync(i => i.InitialInvoiceId == invoice.Id ||
                (!string.IsNullOrWhiteSpace(orderId) && i.GatewayOrderId == orderId), cancellationToken);

        // If this invoice is NOT tied to a self-onboarding invite, use standard payment recording
        if (invite is null)
        {
            var standardResult = await _paymentRecorder.RecordCapturedPaymentAsync(
                invoice, orderId, paymentId, roundedAmount, paymentMode, "Cashfree", cancellationToken);

            return new WebhookActivationResult(
                true,
                StatusCodes.Status200OK,
                standardResult.AlreadyProcessed ? "already_processed" : "captured",
                null,
                standardResult.InvoiceId,
                standardResult.PaymentId,
                standardResult.Amount,
                standardResult.InvoiceStatus);
        }

        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);

        var alreadyCaptured = await _db.PaymentTransactions
            .IgnoreQueryFilters()
            .AnyAsync(pt => pt.GatewayPaymentId == paymentId, cancellationToken);

        if (alreadyCaptured)
        {
            return new WebhookActivationResult(
                true,
                StatusCodes.Status200OK,
                "already_processed",
                null,
                invoice.Id,
                paymentId,
                roundedAmount,
                invoice.Status);
        }

        var expectedBalance = Math.Max(0m, Math.Round(invoice.TotalAmount - invoice.AmountPaid, 2, MidpointRounding.AwayFromZero));
        if (Math.Abs(roundedAmount - expectedBalance) > 0.01m)
        {
            _logger.LogWarning(
                "Rejected Cashfree webhook for Invoice #{InvoiceId}: paid amount {Paid} does not match expected {Expected}.",
                invoice.Id, roundedAmount, expectedBalance);
            return new WebhookActivationResult(
                false,
                StatusCodes.Status400BadRequest,
                "amount_mismatch",
                $"Payment amount INR {roundedAmount:F2} does not match expected invoice amount INR {expectedBalance:F2}.",
                invoice.Id,
                paymentId,
                roundedAmount,
                invoice.Status);
        }

        await LockBedRowAsync(invite.BedId, cancellationToken);

        _db.PaymentTransactions.Add(new PaymentTransaction
        {
            PgOwnerId = invoice.PgOwnerId,
            PropertyId = invoice.PropertyId,
            InvoiceId = invoice.Id,
            GatewayOrderId = string.IsNullOrWhiteSpace(orderId) ? invoice.GatewayOrderId : orderId.Trim(),
            GatewayPaymentId = paymentId.Trim(),
            Amount = roundedAmount,
            PaymentMode = paymentMode,
            ApprovalStatus = PaymentApprovalStatus.Approved,
            PaidAt = DateTime.UtcNow
        });

        invoice.AmountPaid = Math.Round(invoice.AmountPaid + roundedAmount, 2, MidpointRounding.AwayFromZero);
        invoice.Status = _rentService.ComputeInvoiceStatus(
            invoice.TotalAmount,
            invoice.AmountPaid,
            invoice.DueDate,
            _rentService.GetBillingToday());

        invite.PaymentReceivedAmount = Math.Round(invite.PaymentReceivedAmount + roundedAmount, 2, MidpointRounding.AwayFromZero);
        invite.PaidAtUtc ??= DateTime.UtcNow;

        bool refundFlagged = false;
        if (invite.OnboardingStatus is GuestOnboardingStatus.Cancelled or GuestOnboardingStatus.Expired)
        {
            invite.RefundRequired = true;
            invite.RefundReason = $"Payment {paymentId} (INR {roundedAmount:F2}) arrived after invite was {invite.OnboardingStatus}. Manual refund required.";
            refundFlagged = true;
        }
        else
        {
            if (invite.GuestStay is not null)
            {
                invite.GuestStay.StayStatus = GuestStayStatus.Active;
                invite.GuestStay.IsActive = true;
            }
            invite.Bed.Status = BedStatus.Occupied;
            invite.OnboardingStatus = GuestOnboardingStatus.Active;
            invite.CompletedAt ??= DateTime.UtcNow;
        }

        await _db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        if (!refundFlagged && invoice.Status == InvoiceStatus.Paid)
        {
            try
            {
                await _invoiceReceiptService.TrySendPaymentReceiptAsync(invoice, cancellationToken: cancellationToken);
            }
            catch (Exception pdfEx)
            {
                _logger.LogWarning(pdfEx, "Non-blocking receipt PDF dispatch failed for Invoice #{InvoiceId}.", invoice.Id);
            }
        }

        return new WebhookActivationResult(
            true,
            StatusCodes.Status200OK,
            refundFlagged ? "refund_flagged" : "captured",
            null,
            invoice.Id,
            paymentId,
            roundedAmount,
            invoice.Status,
            refundFlagged);
    }

    public async Task<int> ExpireOverdueHoldsAsync(CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        var overdue = await _db.GuestOnboardingInvites
            .IgnoreQueryFilters()
            .Include(i => i.Bed)
            .Where(i =>
                i.ExpiresAtUtc <= now &&
                (i.OnboardingStatus == GuestOnboardingStatus.LinkSent ||
                 i.OnboardingStatus == GuestOnboardingStatus.Opened ||
                 i.OnboardingStatus == GuestOnboardingStatus.DetailsSubmitted))
            .ToListAsync(cancellationToken);

        if (overdue.Count == 0)
        {
            return 0;
        }

        foreach (var invite in overdue)
        {
            ExpireInviteCore(invite, now);
        }

        await _db.SaveChangesAsync(cancellationToken);
        return overdue.Count;
    }

    private async Task<bool> ExpireInviteIfPastDueAsync(GuestOnboardingInvite invite, CancellationToken cancellationToken)
    {
        if (invite.OnboardingStatus is not (GuestOnboardingStatus.LinkSent or GuestOnboardingStatus.Opened or GuestOnboardingStatus.DetailsSubmitted))
        {
            return invite.OnboardingStatus == GuestOnboardingStatus.Expired;
        }

        if (invite.ExpiresAtUtc > DateTime.UtcNow)
        {
            return false;
        }

        ExpireInviteCore(invite, DateTime.UtcNow);
        await _db.SaveChangesAsync(cancellationToken);
        return true;
    }

    private static void ExpireInviteCore(GuestOnboardingInvite invite, DateTime now)
    {
        invite.OnboardingStatus = GuestOnboardingStatus.Expired;
        invite.ExpiredAtUtc ??= now;

        if (invite.PaymentReceivedAmount > 0m || invite.PaidAtUtc.HasValue)
        {
            invite.RefundRequired = true;
            invite.RefundReason ??= $"Hold expired after payment of INR {invite.PaymentReceivedAmount:F2} was received. Refund required.";
        }

        if (invite.Bed.Status == BedStatus.Reserved)
        {
            invite.Bed.Status = BedStatus.Vacant;
        }
    }

    private async Task ReleaseExpiredHoldOnBedIfAnyAsync(Bed bed, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var expiredActive = await _db.GuestOnboardingInvites
            .IgnoreQueryFilters()
            .Include(i => i.Bed)
            .Where(i => i.BedId == bed.Id &&
                i.ExpiresAtUtc <= now &&
                (i.OnboardingStatus == GuestOnboardingStatus.LinkSent ||
                 i.OnboardingStatus == GuestOnboardingStatus.Opened ||
                 i.OnboardingStatus == GuestOnboardingStatus.DetailsSubmitted))
            .ToListAsync(cancellationToken);

        if (expiredActive.Count == 0)
        {
            return;
        }

        foreach (var inv in expiredActive)
        {
            ExpireInviteCore(inv, now);
        }
        await _db.SaveChangesAsync(cancellationToken);
    }

    private async Task EnsureNoActiveBookingOrInviteAsync(Bed bed, CancellationToken cancellationToken)
    {
        var hasPendingBooking = await _db.AdvanceBookings.AnyAsync(ab =>
            ab.BedId == bed.Id &&
            (ab.BookingStatus == BookingStatus.Pending || ab.BookingStatus == BookingStatus.Confirmed),
            cancellationToken);

        if (hasPendingBooking)
        {
            throw new InvalidOperationException($"Bed '{bed.BedLabel}' already has an active advance booking.");
        }

        var hasActiveInvite = await _db.GuestOnboardingInvites.AnyAsync(i =>
            i.BedId == bed.Id &&
            (i.OnboardingStatus == GuestOnboardingStatus.LinkSent ||
             i.OnboardingStatus == GuestOnboardingStatus.Opened ||
             i.OnboardingStatus == GuestOnboardingStatus.DetailsSubmitted ||
             i.OnboardingStatus == GuestOnboardingStatus.Paid),
            cancellationToken);

        if (hasActiveInvite)
        {
            throw new InvalidOperationException($"Bed '{bed.BedLabel}' is already held by an active onboarding invite.");
        }
    }

    private async Task LockBedRowAsync(int bedId, CancellationToken cancellationToken)
    {
        if (_db.Database.ProviderName?.Contains("Npgsql", StringComparison.OrdinalIgnoreCase) == true)
        {
            await _db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT 1 FROM \"Beds\" WHERE \"Id\" = {bedId} FOR UPDATE",
                cancellationToken);
        }
    }

    private async Task<GuestOnboardingInvite?> FindPublicInviteByTokenAsync(
        string token,
        bool asNoTracking,
        CancellationToken cancellationToken)
    {
        var trimmed = (token ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            return null;
        }

        var tokenHash = OnboardingSecurityHelper.HashToken(trimmed);
        IQueryable<GuestOnboardingInvite> query = _db.GuestOnboardingInvites
            .IgnoreQueryFilters()
            .Include(i => i.Property)
                .ThenInclude(p => p.PaymentSettings)
            .Include(i => i.Unit)
                .ThenInclude(u => u.Floor)
            .Include(i => i.Unit)
                .ThenInclude(u => u.Beds)
            .Include(i => i.Bed)
            .Include(i => i.GuestStay)
                .ThenInclude(s => s!.GuestUser);

        if (asNoTracking)
        {
            query = query.AsNoTracking();
        }

        return await query.FirstOrDefaultAsync(
            i => i.TokenHash == tokenHash || i.OnboardingToken == trimmed,
            cancellationToken);
    }

    private async Task<User> ResolveOrCreateGuestUserAsync(
        PgProperty property,
        string fullName,
        string? normalizedEmail,
        string normalizedPhone,
        DateOnly? dateOfBirth,
        CancellationToken cancellationToken)
    {
        var phoneDigits = new string((normalizedPhone ?? string.Empty).Where(char.IsDigit).ToArray());
        var last10 = phoneDigits.Length > 10 ? phoneDigits[^10..] : phoneDigits;

        var activeStaysInProp = await _db.GuestStays
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(s =>
                s.PropertyId == property.Id &&
                s.IsActive &&
                s.StayStatus == GuestStayStatus.Active &&
                s.CheckOutDate == null)
            .Select(s => new { s.Id, GuestPhone = s.GuestUser.Phone })
            .ToListAsync(cancellationToken);

        var hasActiveStayAtSamePg = !string.IsNullOrEmpty(last10) && activeStaysInProp.Any(s =>
        {
            var d = new string((s.GuestPhone ?? string.Empty).Where(char.IsDigit).ToArray());
            var sLast10 = d.Length > 10 ? d[^10..] : d;
            return string.Equals(sLast10, last10, StringComparison.Ordinal);
        });

        if (hasActiveStayAtSamePg)
        {
            throw new InvalidOperationException("This guest already has an active stay in this PG property.");
        }

        User? existingUser = null;
        if (!string.IsNullOrEmpty(last10))
        {
            var candidateGuests = await _db.Users
                .IgnoreQueryFilters()
                .Where(u => u.Role == UserRole.Guest && u.ParentOwnerId == property.OwnerId)
                .ToListAsync(cancellationToken);

            existingUser = candidateGuests.FirstOrDefault(u =>
            {
                var d = new string((u.Phone ?? string.Empty).Where(char.IsDigit).ToArray());
                var uLast10 = d.Length > 10 ? d[^10..] : d;
                return string.Equals(uLast10, last10, StringComparison.Ordinal);
            });
        }

        if (existingUser is not null)
        {
            existingUser.FullName = fullName.Trim();
            existingUser.Phone = normalizedPhone;
            existingUser.DateOfBirth ??= dateOfBirth;
            existingUser.PropertyId = property.Id;
            existingUser.IsActive = true;
            return existingUser;
        }

        var guestUser = new User
        {
            FullName = fullName.Trim(),
            Email = normalizedEmail,
            Phone = normalizedPhone,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(Guid.NewGuid().ToString("N")),
            Role = UserRole.Guest,
            ParentOwnerId = property.OwnerId,
            PropertyId = property.Id,
            DateOfBirth = dateOfBirth,
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };
        _db.Users.Add(guestUser);
        await _db.SaveChangesAsync(cancellationToken);
        return guestUser;
    }

    private async Task<WhatsAppDispatchResponseDto> SendInviteWelcomeWhatsAppAsync(
        GuestOnboardingInvite invite,
        string rawToken,
        string frontendBaseUrl,
        CancellationToken cancellationToken)
    {
        var onboardUrl = $"{frontendBaseUrl.TrimEnd('/')}/onboard/{rawToken}";
        var message = BuildOnboardingInviteMessage(invite, onboardUrl);
        var shareUrl = WhatsAppLinkHelper.BuildWhatsAppLink(invite.WhatsAppNumber, message);
        var waOpts = _whatsAppOptions.CurrentValue;

        try
        {
            NotificationDeliveryResult result;
            if (!waOpts.IsWaLinkProvider &&
                waOpts.Enabled &&
                !string.IsNullOrWhiteSpace(waOpts.PhoneNumberId) &&
                !string.IsNullOrWhiteSpace(waOpts.AccessToken))
            {
                var roomOrBed = FormatRoomBedLabel(invite.Unit?.Name, invite.Bed?.BedLabel);
                var portalSlug = waOpts.WelcomeTemplateIncludePortalButton ? rawToken : null;

                result = await _whatsAppNotificationService.SendGuestWelcomeAsync(
                    invite.WhatsAppNumber,
                    invite.GuestName,
                    invite.Property.Name,
                    roomOrBed,
                    portalSlug,
                    cancellationToken);

                try
                {
                    _db.CommunicationLogs.Add(new CommunicationLog
                    {
                        PgOwnerId = invite.PgOwnerId,
                        PropertyId = invite.PropertyId,
                        GuestId = invite.GuestStay?.GuestUserId,
                        GuestName = invite.GuestName,
                        RecipientPhone = result.NormalizedPhone ?? WhatsAppNotificationService.NormalizePhoneNumber(invite.WhatsAppNumber),
                        TemplateName = waOpts.WelcomeTemplateName,
                        ExternalMessageId = result.ExternalId,
                        ErrorMessage = result.Success ? null : result.ErrorMessage,
                        Type = CommunicationType.Welcome,
                        Channel = CommunicationChannel.WhatsApp,
                        MessageBody = $"[Template:{waOpts.WelcomeTemplateName}] Welcome {invite.GuestName} to {invite.Property.Name} ({roomOrBed ?? "Assigned Room"}) - {onboardUrl}",
                        Status = result.Success ? CommunicationStatus.Sent : CommunicationStatus.Failed,
                        SentAt = DateTime.UtcNow
                    });
                    await _db.SaveChangesAsync(cancellationToken);
                }
                catch (Exception logEx)
                {
                    _logger.LogWarning(logEx, "Failed to persist Self-Onboarding WhatsApp CommunicationLog for Invite #{InviteId}.", invite.Id);
                }
            }
            else
            {
                result = await _whatsAppService.SendTextMessageAsync(
                    invite.WhatsAppNumber,
                    message,
                    allowTemplateFallback: true,
                    cancellationToken: cancellationToken);

                try
                {
                    _db.CommunicationLogs.Add(new CommunicationLog
                    {
                        PgOwnerId = invite.PgOwnerId,
                        PropertyId = invite.PropertyId,
                        GuestId = invite.GuestStay?.GuestUserId,
                        GuestName = invite.GuestName,
                        RecipientPhone = result.NormalizedPhone ?? WhatsAppNotificationService.NormalizePhoneNumber(invite.WhatsAppNumber),
                        TemplateName = result.UsedTemplateFallback ? waOpts.WelcomeTemplateName : null,
                        ExternalMessageId = result.ExternalId,
                        ErrorMessage = result.Success ? null : result.ErrorMessage,
                        Type = CommunicationType.Welcome,
                        Channel = CommunicationChannel.WhatsApp,
                        MessageBody = message.Length > 1950 ? message[..1950] : message,
                        Status = result.Success ? CommunicationStatus.Sent : CommunicationStatus.Failed,
                        SentAt = DateTime.UtcNow
                    });
                    await _db.SaveChangesAsync(cancellationToken);
                }
                catch (Exception logEx)
                {
                    _logger.LogWarning(logEx, "Failed to persist Self-Onboarding WhatsApp CommunicationLog for Invite #{InviteId}.", invite.Id);
                }
            }

            return new WhatsAppDispatchResponseDto(
                result.Success,
                result.Simulated,
                result.NormalizedPhone,
                result.HttpStatusCode,
                result.ExternalId,
                result.UsedTemplateFallback,
                result.MetaErrorCode,
                result.ErrorMessage,
                message,
                result.WhatsAppShareUrl ?? shareUrl,
                result.Provider);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to dispatch WhatsApp onboarding invite #{InviteId}.", invite.Id);
            return new WhatsAppDispatchResponseDto(false, false, invite.WhatsAppNumber, null, null, false, null, ex.Message, message, shareUrl);
        }
    }

    private async Task<WhatsAppDispatchResponseDto> TrySendManualGuestWelcomeWhatsAppAsync(
        GuestStay stay,
        RentInvoice invoice,
        string paymentUrl,
        string payToken,
        CancellationToken cancellationToken)
    {
        var guest = stay.GuestUser;
        var roomNumber = stay.Bed?.Unit?.Name;
        var bedLabel = stay.Bed?.BedLabel;
        var roomOrBed = FormatRoomBedLabel(roomNumber, bedLabel);
        var shareMessage = BuildPaymentShareMessage(
            stay.Property.Name,
            roomNumber ?? "-",
            bedLabel ?? "-",
            invoice.TotalAmount,
            paymentUrl);
        var shareUrl = WhatsAppLinkHelper.BuildWhatsAppLink(guest.Phone, shareMessage);
        var portalTokenOrSlug = _whatsAppOptions.CurrentValue.WelcomeTemplateIncludePortalButton
            ? payToken
            : null;

        try
        {
            var result = await _whatsAppNotificationService.SendGuestWelcomeAsync(
                guest.Phone,
                guest.FullName,
                stay.Property.Name,
                roomOrBed,
                portalTokenOrSlug,
                cancellationToken);

            try
            {
                _db.CommunicationLogs.Add(new CommunicationLog
                {
                    PgOwnerId = stay.PgOwnerId,
                    PropertyId = stay.PropertyId,
                    GuestId = guest.Id,
                    Type = CommunicationType.Welcome,
                    Channel = CommunicationChannel.WhatsApp,
                    MessageBody = $"[Template:{_whatsAppOptions.CurrentValue.WelcomeTemplateName}] Welcome {guest.FullName} to {stay.Property.Name} ({roomOrBed ?? "Assigned Room"})",
                    Status = result.Success ? CommunicationStatus.Sent : CommunicationStatus.Failed,
                    SentAt = DateTime.UtcNow
                });
                await _db.SaveChangesAsync(cancellationToken);
            }
            catch (Exception logEx)
            {
                _logger.LogWarning(
                    logEx,
                    "Failed to persist Welcome WhatsApp CommunicationLog for Stay #{StayId}.",
                    stay.Id);
            }

            if (!result.Success)
            {
                _logger.LogWarning(
                    "Manual guest registration succeeded for Stay #{StayId}, but WhatsApp welcome notification failed. Error={Error} MetaResponse={MetaResponse}",
                    stay.Id,
                    result.ErrorMessage,
                    result.ResponseBody ?? "(none)");
            }

            return new WhatsAppDispatchResponseDto(
                result.Success,
                result.Simulated,
                result.NormalizedPhone,
                result.HttpStatusCode,
                result.ExternalId,
                result.UsedTemplateFallback,
                result.MetaErrorCode,
                result.ErrorMessage,
                shareMessage,
                result.WhatsAppShareUrl ?? shareUrl,
                result.Provider);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Unexpected error sending WhatsApp welcome notification for Stay #{StayId}; registration kept intact.",
                stay.Id);
            return new WhatsAppDispatchResponseDto(
                Success: false,
                Simulated: false,
                NormalizedPhone: guest.Phone,
                HttpStatusCode: null,
                ExternalId: null,
                UsedTemplateFallback: false,
                MetaErrorCode: null,
                ErrorMessage: ex.Message,
                MessageBody: shareMessage,
                WhatsappShareUrl: shareUrl,
                Provider: "MetaCloudApi");
        }
    }

    private static string? FormatRoomBedLabel(string? roomNumber, string? bedLabel)
    {
        var r = roomNumber?.Trim();
        var b = bedLabel?.Trim();
        var roomLabel = string.IsNullOrWhiteSpace(r)
            ? null
            : (r.StartsWith("Room ", StringComparison.OrdinalIgnoreCase) ||
               r.StartsWith("Hall ", StringComparison.OrdinalIgnoreCase) ||
               r.Equals("Room", StringComparison.OrdinalIgnoreCase) ||
               r.Equals("Hall", StringComparison.OrdinalIgnoreCase))
                ? r
                : $"Room {r}";

        if (!string.IsNullOrWhiteSpace(roomLabel) && !string.IsNullOrWhiteSpace(b))
        {
            return $"{roomLabel} - Bed {b}";
        }
        if (!string.IsNullOrWhiteSpace(roomLabel))
        {
            return roomLabel;
        }
        if (!string.IsNullOrWhiteSpace(b))
        {
            return $"Bed {b}";
        }
        return null;
    }

    private async Task<WhatsAppDispatchResponseDto> TrySendRegistrationAndPaymentWhatsAppAsync(
        GuestStay stay,
        RentInvoice invoice,
        string paymentUrl,
        CancellationToken cancellationToken)
    {
        var guest = stay.GuestUser;
        var roomNumber = stay.Bed?.Unit.Name ?? "-";
        var bedLabel = stay.Bed?.BedLabel ?? "-";
        var message = BuildPaymentShareMessage(stay.Property.Name, roomNumber, bedLabel, invoice.TotalAmount, paymentUrl);
        var shareUrl = WhatsAppLinkHelper.BuildWhatsAppLink(guest.Phone, message);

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
                MessageBody = message,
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
                message,
                result.WhatsAppShareUrl ?? shareUrl,
                result.Provider);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to send post-onboarding WhatsApp payment link for Stay #{StayId}.", stay.Id);
            return new WhatsAppDispatchResponseDto(false, false, guest.Phone, null, null, false, null, ex.Message, message, shareUrl);
        }
    }

    public static string BuildOnboardingInviteMessage(GuestOnboardingInvite invite, string onboardingUrl) =>
        $"Welcome to {invite.Property.Name}, {invite.GuestName}! Your bed ({invite.Unit.Name}-{invite.Bed.BedLabel}) is held for 48 hours. Please complete your registration here: {onboardingUrl}";

    public static string BuildPaymentShareMessage(
        string propertyName,
        string roomNumber,
        string bedLabel,
        decimal amount,
        string directPayUrl) =>
        $"PG Payment Link - {propertyName} ({FormatRoomBedLabel(roomNumber, bedLabel) ?? $"Bed {bedLabel}"}): Total Amount Payable INR {amount:F2}. Complete your payment online here: {directPayUrl}";

    public static PublicOnboardingInviteDetailDto BuildPublicInviteDetailDto(
        GuestOnboardingInvite invite,
        string resolvedBaseUrl,
        string? directPayPageUrl = null,
        string? receiptPdfUrl = null,
        string? receiptToken = null,
        string? whatsappReceiptUrl = null)
    {
        var effectiveRent = RentCalculationService.ComputeBillingCycleTerms(invite.CheckInDate, invite.AgreedMonthlyRent, invite.BillingCycleType).InitialRent;
        var payable = ComputeInitialPayable(effectiveRent, invite.SecurityDepositAmount, invite.InitialPaymentOption);
        var guestPhone = invite.GuestStay?.GuestUser?.Phone ?? invite.WhatsAppNumber;
        var maskedWhatsApp = OnboardingSecurityHelper.MaskPhone(invite.WhatsAppNumber);
        var maskedGuestPhone = OnboardingSecurityHelper.MaskPhone(guestPhone);

        var houseRules = string.IsNullOrWhiteSpace(invite.Property.HouseRules)
            ? OnboardingSecurityHelper.DefaultHouseRulesText
            : invite.Property.HouseRules;

        return new PublicOnboardingInviteDetailDto(
            invite.Property.Name,
            invite.Property.Address,
            invite.Property.City,
            invite.Unit.Name,
            PropertyLayoutHelper.GetSharingLabel(invite.Unit.HasBeds, invite.Unit.Beds.Count),
            invite.Unit.IsAc,
            invite.Unit.HasAttachedBathroom,
            invite.Bed.BedLabel,
            invite.GuestName,
            maskedWhatsApp,
            invite.CheckInDate,
            invite.AgreedMonthlyRent,
            invite.SecurityDepositAmount,
            invite.InitialPaymentOption,
            payable,
            invite.OnboardingStatus.ToString(),
            invite.InitialInvoiceId,
            invite.CheckoutPaymentUrl,
            directPayPageUrl,
            maskedGuestPhone,
            null,
            houseRules,
            invite.ExpiresAtUtc,
            invite.OtpVerifiedAtUtc.HasValue,
            invite.Unit.Floor?.Label,
            invite.Unit.HasBalcony,
            invite.RefundRequired,
            invite.RefundReason,
            invite.GatewayOrderId,
            receiptPdfUrl,
            receiptToken,
            whatsappReceiptUrl,
            invite.BillingCycleType,
            invite.NextDueDate,
            invite.InitialProrataDays,
            invite.InitialProrataAmount,
            Controllers.PropertyPaymentSettingsController.ToDto(invite.Property, invite.Property.PaymentSettings));
    }

    public static GuestOnboardingInviteDto ToInviteDto(
        GuestOnboardingInvite invite,
        string frontendBaseUrl,
        WhatsAppDispatchResponseDto? dispatch = null,
        string? rawToken = null)
    {
        var effectiveRent = RentCalculationService.ComputeBillingCycleTerms(invite.CheckInDate, invite.AgreedMonthlyRent, invite.BillingCycleType).InitialRent;
        var payable = ComputeInitialPayable(effectiveRent, invite.SecurityDepositAmount, invite.InitialPaymentOption);
        var effectiveRawToken = !string.IsNullOrWhiteSpace(rawToken) ? rawToken : invite.OnboardingToken;
        var onboardingUrl = !string.IsNullOrWhiteSpace(effectiveRawToken)
            ? $"{frontendBaseUrl.TrimEnd('/')}/onboard/{effectiveRawToken}"
            : string.Empty;
        var whatsappShareUrl = !string.IsNullOrWhiteSpace(onboardingUrl)
            ? WhatsAppLinkHelper.BuildWhatsAppLink(invite.WhatsAppNumber, BuildOnboardingInviteMessage(invite, onboardingUrl))
            : null;

        var sharingLabel = invite.Unit.Beds.Count > 0
            ? PropertyLayoutHelper.GetSharingLabel(invite.Unit.HasBeds, invite.Unit.Beds.Count)
            : null;

        return new GuestOnboardingInviteDto(
            invite.Id,
            invite.PropertyId,
            invite.Property.Name,
            invite.UnitId,
            invite.Unit.Name,
            invite.Unit.IsAc,
            invite.Unit.HasAttachedBathroom,
            invite.BedId,
            invite.Bed.BedLabel,
            invite.GuestName,
            invite.WhatsAppNumber,
            invite.CheckInDate,
            invite.AgreedMonthlyRent,
            invite.SecurityDepositAmount,
            invite.InitialPaymentOption,
            payable,
            onboardingUrl,
            invite.OnboardingStatus,
            invite.GuestStayId,
            invite.InitialInvoiceId,
            invite.CheckoutPaymentUrl,
            invite.CreatedAt,
            invite.CompletedAt,
            dispatch,
            whatsappShareUrl,
            invite.ExpiresAtUtc,
            invite.OpenedAtUtc,
            invite.DetailsSubmittedAtUtc,
            invite.PaidAtUtc,
            invite.ExpiredAtUtc,
            invite.CancelledAtUtc,
            invite.PaymentReceivedAmount,
            invite.RefundRequired,
            invite.RefundReason,
            invite.Unit.Floor?.Label,
            sharingLabel,
            invite.BillingCycleType,
            invite.NextDueDate,
            invite.InitialProrataDays,
            invite.InitialProrataAmount,
            Controllers.PropertyPaymentSettingsController.ToDto(invite.Property, invite.Property.PaymentSettings));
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

        var configured = (_configuration["App:FrontendUrl"] ?? _configuration["FRONTEND_URL"] ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .FirstOrDefault();

        return !string.IsNullOrWhiteSpace(configured)
            ? configured.TrimEnd('/')
            : "http://localhost:3000";
    }

    private static string? TrimToNull(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static (byte[]? Bytes, string? ContentType) DecodeOptionalImageDataUrl(string? raw, string label)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return (null, null);
        }

        var trimmed = raw.Trim();
        var contentType = "image/jpeg";
        var base64Part = trimmed;

        if (trimmed.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
        {
            var commaIdx = trimmed.IndexOf(',');
            if (commaIdx < 0)
            {
                throw new InvalidOperationException($"{label} image payload is invalid.");
            }
            var header = trimmed[5..commaIdx];
            var semiIdx = header.IndexOf(';');
            var mime = (semiIdx >= 0 ? header[..semiIdx] : header).Trim().ToLowerInvariant();
            if (mime is not ("image/png" or "image/jpeg" or "image/jpg" or "image/webp"))
            {
                throw new InvalidOperationException($"{label} must be a PNG, JPG, or WEBP image.");
            }
            contentType = mime == "image/jpg" ? "image/jpeg" : mime;
            base64Part = trimmed[(commaIdx + 1)..].Trim();
        }

        try
        {
            var bytes = Convert.FromBase64String(base64Part);
            if (bytes.Length == 0 || bytes.Length > 6 * 1024 * 1024)
            {
                throw new InvalidOperationException($"{label} image must be between 1 byte and 6 MB.");
            }
            return (bytes, contentType);
        }
        catch (FormatException)
        {
            throw new InvalidOperationException($"{label} contains invalid base64 image data.");
        }
    }
}
