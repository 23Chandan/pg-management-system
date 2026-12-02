using Microsoft.EntityFrameworkCore;
using PgManagement.Api.Data;
using PgManagement.Api.Domain.Entities;
using PgManagement.Api.Domain.Enums;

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
}

public record OnboardingPaymentVerifyOutcome(
    string ResultStatus,
    string CashfreeLinkStatus,
    OnboardingPayment Payment);

public class OnboardingPaymentService : IOnboardingPaymentService
{
    private readonly AppDbContext _db;
    private readonly ICashfreeService _cashfreeService;

    public OnboardingPaymentService(AppDbContext db, ICashfreeService cashfreeService)
    {
        _db = db;
        _cashfreeService = cashfreeService;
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

        var verification = await _cashfreeService.VerifyPaymentLinkAsync(payment.CashfreeLinkId, cancellationToken);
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

        return payment;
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
