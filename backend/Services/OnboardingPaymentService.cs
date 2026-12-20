using Microsoft.EntityFrameworkCore;
using PgManagement.Api.Data;
using PgManagement.Api.Domain.Entities;
using PgManagement.Api.Domain.Enums;
using PgManagement.Api.DTOs;

namespace PgManagement.Api.Services;

public interface IOnboardingPaymentService
{
    Task<OnboardingPayment> CreatePaymentAsync(
        PgProperty property,
        OnboardingPaymentType paymentType,
        int? advanceBookingId,
        int? guestStayId,
        int? guestUserId,
        string guestName,
        string guestPhone,
        string? guestEmail,
        string? roomNumber,
        string? bedLabel,
        decimal amount,
        OnboardingPaymentMode paymentMode,
        bool cashReceived,
        string? returnUrlOverride = null,
        CancellationToken cancellationToken = default);

    Task<OnboardingPaymentVerifyOutcome> VerifyCashfreeLinkAsync(
        OnboardingPayment payment,
        CancellationToken cancellationToken = default);

    Task<OnboardingPayment> MarkCashPaidAsync(
        OnboardingPayment payment,
        string? transactionId = null,
        CancellationToken cancellationToken = default);

    Task<WhatsAppDispatchResponseDto> TrySendPaymentLinkWhatsAppAsync(
        OnboardingPayment payment,
        CancellationToken cancellationToken = default);

    Task<WhatsAppDispatchResponseDto> TrySendPaymentReceiptWhatsAppAsync(
        OnboardingPayment payment,
        CancellationToken cancellationToken = default);

    Task<WhatsAppDispatchResponseDto> SendPaymentReminderAsync(
        OnboardingPayment payment,
        bool? allowTemplateFallback = null,
        string? templateName = null,
        string? languageCode = null,
        string? returnUrlOverride = null,
        CancellationToken cancellationToken = default);

    Task<PendingPaymentRemindersBatchResultDto> SendPendingDueRemindersAsync(
        int? propertyId = null,
        OnboardingPaymentMode? mode = null,
        OnboardingPaymentType? type = null,
        bool? allowTemplateFallback = null,
        string? returnUrlOverride = null,
        CancellationToken cancellationToken = default);

    Task<SyncPendingOnboardingPaymentsResultDto> SyncPendingOnlinePaymentsAsync(
        int? propertyId = null,
        int? guestUserId = null,
        string? guestPhone = null,
        string? guestEmail = null,
        CancellationToken cancellationToken = default);
}

public record OnboardingPaymentVerifyOutcome(
    string ResultStatus,
    string CashfreeLinkStatus,
    OnboardingPayment Payment);

public class OnboardingPaymentService : IOnboardingPaymentService
{
    private readonly AppDbContext _db;
    private readonly ICashfreeService _cashfreeService;
    private readonly IWhatsAppService _whatsAppService;
    private readonly IWhatsAppNotificationService _whatsAppNotificationService;
    private readonly IConfiguration _configuration;
    private readonly ILogger<OnboardingPaymentService> _logger;

    public OnboardingPaymentService(
        AppDbContext db,
        ICashfreeService cashfreeService,
        IWhatsAppService whatsAppService,
        IWhatsAppNotificationService whatsAppNotificationService,
        IConfiguration configuration,
        ILogger<OnboardingPaymentService> logger)
    {
        _db = db;
        _cashfreeService = cashfreeService;
        _whatsAppService = whatsAppService;
        _whatsAppNotificationService = whatsAppNotificationService;
        _configuration = configuration;
        _logger = logger;
    }

    public async Task<OnboardingPayment> CreatePaymentAsync(
        PgProperty property,
        OnboardingPaymentType paymentType,
        int? advanceBookingId,
        int? guestStayId,
        int? guestUserId,
        string guestName,
        string guestPhone,
        string? guestEmail,
        string? roomNumber,
        string? bedLabel,
        decimal amount,
        OnboardingPaymentMode paymentMode,
        bool cashReceived,
        string? returnUrlOverride = null,
        CancellationToken cancellationToken = default)
    {
        var roundedAmount = Math.Round(amount, 2, MidpointRounding.AwayFromZero);
        var now = DateTime.UtcNow;

        var payment = new OnboardingPayment
        {
            PgOwnerId = property.OwnerId,
            PropertyId = property.Id,
            PaymentType = paymentType,
            AdvanceBookingId = advanceBookingId,
            GuestStayId = guestStayId,
            GuestUserId = guestUserId,
            GuestName = guestName.Trim(),
            GuestPhone = guestPhone.Trim(),
            GuestEmail = string.IsNullOrWhiteSpace(guestEmail) ? null : guestEmail.Trim().ToLowerInvariant(),
            RoomNumber = string.IsNullOrWhiteSpace(roomNumber) ? null : roomNumber.Trim(),
            BedLabel = string.IsNullOrWhiteSpace(bedLabel) ? null : bedLabel.Trim(),
            Amount = roundedAmount,
            PaymentMode = paymentMode,
            PaymentStatus = OnboardingPaymentStatus.Pending,
            CreatedAt = now
        };

        if (paymentMode == OnboardingPaymentMode.Online)
        {
            if (roundedAmount <= 0m)
            {
                throw new InvalidOperationException("Payment amount must be greater than zero for Online (Cashfree) payment.");
            }

            var prefix = paymentType == OnboardingPaymentType.AdvanceBooking ? "pgms_bk" : "pgms_reg";
            var linkId = $"{prefix}_{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}_{Guid.NewGuid():N}"[..36];
            var purposeLabel = paymentType == OnboardingPaymentType.AdvanceBooking
                ? $"Advance Booking ({bedLabel ?? property.Name})"
                : $"Guest Registration ({bedLabel ?? property.Name})";

            var createdLink = await _cashfreeService.CreatePaymentLinkAsync(
                property,
                linkId,
                roundedAmount,
                purposeLabel,
                guestName,
                guestPhone,
                guestEmail,
                returnUrlOverride,
                cancellationToken);

            payment.CashfreeLinkId = createdLink.LinkId;
            payment.CashfreeCfLinkId = createdLink.CfLinkId;
            payment.PaymentLink = createdLink.LinkUrl;
            payment.PaymentStatus = OnboardingPaymentStatus.Pending;
            payment.TransactionId = null;
            payment.PaidDate = null;
        }
        else
        {
            payment.PaymentStatus = cashReceived
                ? OnboardingPaymentStatus.Paid
                : OnboardingPaymentStatus.Pending;
            payment.TransactionId = null;
            payment.PaymentLink = null;
            payment.CashfreeLinkId = null;
            payment.CashfreeCfLinkId = null;
            payment.PaidDate = cashReceived ? now : null;
        }

        _db.OnboardingPayments.Add(payment);
        await _db.SaveChangesAsync(cancellationToken);

        payment.Property = property;
        return payment;
    }

    public async Task<OnboardingPaymentVerifyOutcome> VerifyCashfreeLinkAsync(
        OnboardingPayment payment,
        CancellationToken cancellationToken = default)
    {
        if (payment.PaymentMode != OnboardingPaymentMode.Online ||
            string.IsNullOrWhiteSpace(payment.CashfreeLinkId))
        {
            throw new InvalidOperationException("This payment does not have an associated Cashfree payment link.");
        }

        var property = payment.Property ?? await _db.PgProperties
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(p => p.Id == payment.PropertyId, cancellationToken);

        var verification = await _cashfreeService.VerifyPaymentLinkAsync(payment.CashfreeLinkId, property, cancellationToken);
        var alreadyPaid = payment.PaymentStatus == OnboardingPaymentStatus.Paid;

        if (!verification.IsPaid)
        {
            return new OnboardingPaymentVerifyOutcome(
                alreadyPaid ? "already_paid" : "pending",
                verification.LinkStatus,
                payment);
        }

        var now = DateTime.UtcNow;
        payment.PaymentStatus = OnboardingPaymentStatus.Paid;
        payment.CashfreeCfLinkId ??= verification.CfLinkId;
        payment.TransactionId = !string.IsNullOrWhiteSpace(verification.TransactionId)
            ? verification.TransactionId
            : payment.TransactionId ?? verification.CfLinkId ?? payment.CashfreeLinkId;
        payment.PaidDate ??= now;
        payment.UpdatedAt = now;

        await SyncLinkedBookingPaidAsync(payment, cancellationToken);
        await _db.SaveChangesAsync(cancellationToken);

        if (!alreadyPaid)
        {
            await TrySendPaymentReceiptWhatsAppAsync(payment, cancellationToken);
        }

        return new OnboardingPaymentVerifyOutcome(
            alreadyPaid ? "already_paid" : "paid",
            verification.LinkStatus,
            payment);
    }

    public async Task<OnboardingPayment> MarkCashPaidAsync(
        OnboardingPayment payment,
        string? transactionId = null,
        CancellationToken cancellationToken = default)
    {
        if (payment.PaymentMode != OnboardingPaymentMode.Cash)
        {
            throw new InvalidOperationException("Only Cash payments can be marked paid manually.");
        }

        var wasAlreadyPaid = payment.PaymentStatus == OnboardingPaymentStatus.Paid;
        var now = DateTime.UtcNow;
        payment.PaymentStatus = OnboardingPaymentStatus.Paid;
        if (!string.IsNullOrWhiteSpace(transactionId))
        {
            payment.TransactionId = transactionId.Trim();
        }
        payment.PaidDate ??= now;
        payment.UpdatedAt = now;

        await SyncLinkedBookingPaidAsync(payment, cancellationToken);
        await _db.SaveChangesAsync(cancellationToken);

        if (!wasAlreadyPaid)
        {
            await TrySendPaymentReceiptWhatsAppAsync(payment, cancellationToken);
        }

        return payment;
    }

    public async Task<WhatsAppDispatchResponseDto> TrySendPaymentLinkWhatsAppAsync(
        OnboardingPayment payment,
        CancellationToken cancellationToken = default)
    {
        var property = await _db.PgProperties
            .IgnoreQueryFilters()
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == payment.PropertyId, cancellationToken);

        var settings = await _db.PropertyPaymentSettings
            .IgnoreQueryFilters()
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.PropertyId == payment.PropertyId, cancellationToken);

        var useCashfree = settings?.EnableCashfree ?? true;
        if (useCashfree && string.IsNullOrWhiteSpace(payment.PaymentLink))
        {
            return new WhatsAppDispatchResponseDto(
                false, false, null, null, null, false, null,
                "Payment does not have an Online Cashfree link.", string.Empty);
        }

        if (property is not null)
        {
            var roomBed = BuildUnitInfo(payment);
            var publicBaseUrl = (_configuration["App:FrontendUrl"] ?? _configuration["FRONTEND_URL"] ?? string.Empty)
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .FirstOrDefault();

            var exclusiveResult = await _whatsAppNotificationService.SendExclusivePaymentRequestAsync(
                property,
                settings,
                payment.GuestPhone,
                payment.GuestName,
                string.IsNullOrWhiteSpace(roomBed) ? "Assigned Bed" : roomBed,
                payment.Amount,
                payment.PaymentLink,
                publicBaseUrl,
                cancellationToken);

            return new WhatsAppDispatchResponseDto(
                exclusiveResult.Success,
                exclusiveResult.Simulated,
                exclusiveResult.NormalizedPhone,
                exclusiveResult.HttpStatusCode,
                exclusiveResult.ExternalId,
                exclusiveResult.UsedTemplateFallback,
                exclusiveResult.MetaErrorCode,
                exclusiveResult.ErrorMessage,
                string.Empty,
                exclusiveResult.WhatsAppShareUrl,
                exclusiveResult.Provider);
        }

        var purpose = FormatPurpose(payment.PaymentType);
        var unitInfo = BuildUnitInfo(payment);
        var message =
            $"Hello {payment.GuestName},\n" +
            $"Your {purpose} at {unitInfo} is created.\n" +
            $"Amount Payable: ₹{payment.Amount:F2}\n" +
            $"Complete your payment securely using this Cashfree Sandbox link:\n" +
            $"{payment.PaymentLink}";

        return await SafeDispatchWhatsAppAsync(
            payment,
            message,
            CommunicationType.Notice,
            allowTemplateFallback: true,
            templateName: null,
            languageCode: null,
            cancellationToken);
    }

    public async Task<WhatsAppDispatchResponseDto> TrySendPaymentReceiptWhatsAppAsync(
        OnboardingPayment payment,
        CancellationToken cancellationToken = default)
    {
        var purpose = FormatPurpose(payment.PaymentType);
        var receiptId = $"REC-{payment.Id:D5}";
        var txRef = !string.IsNullOrWhiteSpace(payment.TransactionId)
            ? payment.TransactionId
            : (payment.PaymentMode == OnboardingPaymentMode.Cash ? "Cash Payment" : (payment.CashfreeLinkId ?? receiptId));
        var paidAtStr = (payment.PaidDate ?? DateTime.UtcNow).ToString("dd MMM yyyy, HH:mm") + " UTC";
        var unitInfo = BuildUnitInfo(payment);

        var message =
            $"Hello {payment.GuestName},\n" +
            $"Payment Confirmed! Thank you for your payment at {unitInfo}.\n" +
            $"Purpose: {purpose}\n" +
            $"Receipt ID: {receiptId}\n" +
            $"Transaction Ref: {txRef}\n" +
            $"Amount Paid: ₹{payment.Amount:F2}\n" +
            $"Payment Mode: {payment.PaymentMode}\n" +
            $"Date: {paidAtStr}";

        return await SafeDispatchWhatsAppAsync(
            payment,
            message,
            CommunicationType.PaymentReceipt,
            allowTemplateFallback: true,
            templateName: null,
            languageCode: null,
            cancellationToken);
    }

    public async Task<WhatsAppDispatchResponseDto> SendPaymentReminderAsync(
        OnboardingPayment payment,
        bool? allowTemplateFallback = null,
        string? templateName = null,
        string? languageCode = null,
        string? returnUrlOverride = null,
        CancellationToken cancellationToken = default)
    {
        if (payment.PaymentStatus == OnboardingPaymentStatus.Pending &&
            string.IsNullOrWhiteSpace(payment.PaymentLink) &&
            payment.Amount > 0m)
        {
            await TryAttachCashfreeLinkForReminderAsync(payment, returnUrlOverride, cancellationToken);
        }

        var purpose = FormatPurpose(payment.PaymentType);
        var unitInfo = BuildUnitInfo(payment);
        var message = !string.IsNullOrWhiteSpace(payment.PaymentLink)
            ? $"Hello {payment.GuestName}, friendly reminder for your pending {purpose} payment of ₹{payment.Amount:F2} ({unitInfo}).\nPay online using Cashfree: {payment.PaymentLink}"
            : $"Hello {payment.GuestName}, friendly reminder: your {purpose} cash payment of ₹{payment.Amount:F2} ({unitInfo}) is pending. Please complete payment with the PG Manager.";

        return await SafeDispatchWhatsAppAsync(
            payment,
            message,
            CommunicationType.RentReminder,
            allowTemplateFallback ?? true,
            templateName,
            languageCode,
            cancellationToken);
    }

    public async Task<PendingPaymentRemindersBatchResultDto> SendPendingDueRemindersAsync(
        int? propertyId = null,
        OnboardingPaymentMode? mode = null,
        OnboardingPaymentType? type = null,
        bool? allowTemplateFallback = null,
        string? returnUrlOverride = null,
        CancellationToken cancellationToken = default)
    {
        var query = _db.OnboardingPayments
            .Include(op => op.Property)
            .Where(op => op.PaymentStatus == OnboardingPaymentStatus.Pending);

        if (propertyId.HasValue)
        {
            query = query.Where(op => op.PropertyId == propertyId.Value);
        }

        if (mode.HasValue)
        {
            query = query.Where(op => op.PaymentMode == mode.Value);
        }

        if (type.HasValue)
        {
            query = query.Where(op => op.PaymentType == type.Value);
        }

        var pendingPayments = await query
            .OrderBy(op => op.CreatedAt)
            .ToListAsync(cancellationToken);

        var sentCount = 0;
        var failedCount = 0;
        var fallbackCount = 0;

        foreach (var payment in pendingPayments)
        {
            var res = await SendPaymentReminderAsync(
                payment,
                allowTemplateFallback,
                templateName: null,
                languageCode: null,
                returnUrlOverride: returnUrlOverride,
                cancellationToken: cancellationToken);

            if (res.Success)
            {
                sentCount++;
                if (res.UsedTemplateFallback)
                {
                    fallbackCount++;
                }
            }
            else
            {
                failedCount++;
            }
        }

        return new PendingPaymentRemindersBatchResultDto(
            pendingPayments.Count,
            sentCount,
            failedCount,
            fallbackCount);
    }

    public async Task<SyncPendingOnboardingPaymentsResultDto> SyncPendingOnlinePaymentsAsync(
        int? propertyId = null,
        int? guestUserId = null,
        string? guestPhone = null,
        string? guestEmail = null,
        CancellationToken cancellationToken = default)
    {
        var query = _db.OnboardingPayments
            .Include(op => op.Property)
            .Where(op =>
                op.PaymentStatus == OnboardingPaymentStatus.Pending &&
                op.PaymentMode == OnboardingPaymentMode.Online &&
                !string.IsNullOrEmpty(op.CashfreeLinkId));

        if (propertyId.HasValue)
        {
            query = query.Where(op => op.PropertyId == propertyId.Value);
        }

        var candidates = await query
            .OrderByDescending(op => op.CreatedAt)
            .Take(20)
            .ToListAsync(cancellationToken);

        if (guestUserId.HasValue)
        {
            var guestDigits = NormalizeLastTenDigits(guestPhone);
            candidates = candidates
                .Where(op =>
                    op.GuestUserId == guestUserId.Value ||
                    (!string.IsNullOrWhiteSpace(guestEmail) && !string.IsNullOrWhiteSpace(op.GuestEmail) &&
                     string.Equals(op.GuestEmail.Trim(), guestEmail.Trim(), StringComparison.OrdinalIgnoreCase)) ||
                    (!string.IsNullOrEmpty(guestDigits) && NormalizeLastTenDigits(op.GuestPhone) == guestDigits))
                .ToList();
        }

        var newlyPaid = new List<OnboardingPaymentDto>();

        foreach (var payment in candidates)
        {
            try
            {
                var outcome = await VerifyCashfreeLinkAsync(payment, cancellationToken);
                if (outcome.ResultStatus == "paid")
                {
                    newlyPaid.Add(DomainMappers.ToOnboardingPaymentDto(outcome.Payment));
                }
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Skipped Cashfree link sync for OnboardingPayment #{PaymentId}.", payment.Id);
            }
        }

        var remaining = Math.Max(0, candidates.Count - newlyPaid.Count);
        return new SyncPendingOnboardingPaymentsResultDto(
            candidates.Count,
            newlyPaid.Count,
            remaining,
            newlyPaid);
    }

    private async Task TryAttachCashfreeLinkForReminderAsync(
        OnboardingPayment payment,
        string? returnUrlOverride,
        CancellationToken cancellationToken)
    {
        try
        {
            var property = payment.Property ?? await _db.PgProperties
                .IgnoreQueryFilters()
                .FirstOrDefaultAsync(p => p.Id == payment.PropertyId, cancellationToken);

            if (property is null)
            {
                return;
            }

            var prefix = payment.PaymentType == OnboardingPaymentType.AdvanceBooking ? "pgms_bk" : "pgms_reg";
            var linkId = $"{prefix}_{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}_{Guid.NewGuid():N}"[..36];
            var purposeLabel = payment.PaymentType == OnboardingPaymentType.AdvanceBooking
                ? $"Advance Booking ({payment.BedLabel ?? property.Name})"
                : $"Guest Registration ({payment.BedLabel ?? property.Name})";

            var createdLink = await _cashfreeService.CreatePaymentLinkAsync(
                property,
                linkId,
                payment.Amount,
                purposeLabel,
                payment.GuestName,
                payment.GuestPhone,
                payment.GuestEmail,
                returnUrlOverride,
                cancellationToken);

            payment.PaymentMode = OnboardingPaymentMode.Online;
            payment.CashfreeLinkId = createdLink.LinkId;
            payment.CashfreeCfLinkId = createdLink.CfLinkId;
            payment.PaymentLink = createdLink.LinkUrl;
            payment.UpdatedAt = DateTime.UtcNow;

            if (payment.AdvanceBookingId.HasValue)
            {
                var booking = await _db.AdvanceBookings
                    .IgnoreQueryFilters()
                    .FirstOrDefaultAsync(ab => ab.Id == payment.AdvanceBookingId.Value, cancellationToken);
                if (booking is not null)
                {
                    booking.PaymentMode = OnboardingPaymentMode.Online;
                }
            }

            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not auto-generate Cashfree link during reminder for OnboardingPayment #{PaymentId}.", payment.Id);
        }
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

    private async Task<WhatsAppDispatchResponseDto> SafeDispatchWhatsAppAsync(
        OnboardingPayment payment,
        string message,
        CommunicationType logType,
        bool allowTemplateFallback,
        string? templateName,
        string? languageCode,
        CancellationToken cancellationToken)
    {
        try
        {
            var result = await _whatsAppService.SendTextMessageAsync(
                payment.GuestPhone,
                message,
                allowTemplateFallback,
                templateName,
                languageCode,
                cancellationToken);

            if (payment.GuestUserId.HasValue)
            {
                try
                {
                    _db.CommunicationLogs.Add(new CommunicationLog
                    {
                        PgOwnerId = payment.PgOwnerId,
                        PropertyId = payment.PropertyId,
                        GuestId = payment.GuestUserId.Value,
                        Type = logType,
                        Channel = CommunicationChannel.WhatsApp,
                        MessageBody = message.Length > 2000 ? message[..2000] : message,
                        Status = result.Success ? CommunicationStatus.Sent : CommunicationStatus.Failed,
                        SentAt = DateTime.UtcNow
                    });
                    await _db.SaveChangesAsync(cancellationToken);
                }
                catch (Exception logEx)
                {
                    _logger.LogWarning(logEx, "Failed to persist WhatsApp CommunicationLog for OnboardingPayment #{PaymentId}.", payment.Id);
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
                result.WhatsAppShareUrl ?? WhatsAppLinkHelper.BuildWhatsAppLink(payment.GuestPhone, message),
                result.Provider);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error dispatching WhatsApp notification for OnboardingPayment #{PaymentId}.", payment.Id);
            return new WhatsAppDispatchResponseDto(
                false, false, null, null, null, false, null, ex.Message, message);
        }
    }

    private static string FormatPurpose(OnboardingPaymentType type) =>
        type == OnboardingPaymentType.AdvanceBooking ? "Advance Booking" : "New Guest Registration";

    private static string BuildUnitInfo(OnboardingPayment payment)
    {
        var propName = string.IsNullOrWhiteSpace(payment.Property?.Name) ? "PG" : payment.Property.Name;
        return !string.IsNullOrWhiteSpace(payment.BedLabel)
            ? $"{propName} (Room {payment.RoomNumber ?? "-"}, Bed {payment.BedLabel})"
            : propName;
    }

    private async Task SyncLinkedBookingPaidAsync(
        OnboardingPayment payment,
        CancellationToken cancellationToken)
    {
        if (!payment.AdvanceBookingId.HasValue)
        {
            return;
        }

        var booking = await _db.AdvanceBookings
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(ab => ab.Id == payment.AdvanceBookingId.Value, cancellationToken);

        if (booking is null)
        {
            return;
        }

        booking.PaymentStatus = AdvancePaymentStatus.Paid;
        if (booking.BookingStatus == BookingStatus.Pending)
        {
            booking.BookingStatus = BookingStatus.Confirmed;
        }
    }
}
