using PgManagement.Api.Domain.Entities;
using PgManagement.Api.Domain.Enums;
using PgManagement.Api.DTOs;

namespace PgManagement.Api.Services;

public static class DomainMappers
{
    public static BedMatrixDto ToBedMatrixDto(Bed bed) => ToBedMatrixDto(bed, null);

    public static BedMatrixDto ToBedMatrixDto(Bed bed, GuestOnboardingInvite? activeInvite)
    {
        var activeStay = bed.GuestStays.FirstOrDefault(s => s.IsActive);
        var activeBooking = bed.AdvanceBookings
            .Where(ab => ab.BookingStatus is BookingStatus.Pending or BookingStatus.Confirmed)
            .OrderByDescending(ab => ab.CreatedAt)
            .FirstOrDefault();

        return new BedMatrixDto(
            bed.Id,
            bed.PgOwnerId,
            bed.PropertyId,
            bed.UnitId,
            bed.BedLabel,
            bed.Status,
            activeStay is null
                ? null
                : new BedOccupantSummaryDto(
                    activeStay.Id,
                    activeStay.GuestUserId,
                    activeStay.GuestUser.FullName,
                    activeStay.GuestUser.Phone,
                    activeStay.CheckInDate,
                    activeStay.AgreedMonthlyRent),
            activeBooking is null
                ? null
                : new BedBookingSummaryDto(
                    activeBooking.Id,
                    activeBooking.GuestName,
                    activeBooking.GuestPhone,
                    activeBooking.ExpectedCheckInDate,
                    activeBooking.TokenAmount,
                    activeBooking.PaymentStatus,
                    activeBooking.BookingStatus),
            activeInvite is null
                ? null
                : new BedOnboardingSummaryDto(
                    activeInvite.Id,
                    activeInvite.GuestName,
                    activeInvite.WhatsAppNumber,
                    activeInvite.CheckInDate,
                    activeInvite.OnboardingToken),
            bed.MonthlyRent);
    }

    public static readonly System.Linq.Expressions.Expression<Func<OnboardingPayment, OnboardingPaymentDto>> OnboardingPaymentProjection =
        payment => new OnboardingPaymentDto(
            payment.Id,
            payment.PgOwnerId,
            payment.PropertyId,
            payment.Property != null ? payment.Property.Name : string.Empty,
            payment.PaymentType,
            payment.AdvanceBookingId,
            payment.GuestStayId,
            payment.GuestUserId,
            payment.GuestName,
            payment.GuestPhone,
            payment.GuestEmail,
            payment.RoomNumber,
            payment.BedLabel,
            payment.Amount,
            payment.PaymentMode,
            payment.PaymentStatus,
            payment.CashfreeLinkId,
            payment.CashfreeCfLinkId,
            payment.PaymentLink,
            payment.TransactionId,
            payment.PaidDate,
            payment.CreatedAt,
            payment.UpdatedAt,
            payment.PaymentMethod,
            payment.VerificationStatus,
            payment.ScreenshotImageUrl,
            payment.ScreenshotReceivedAt,
            payment.UtrReference,
            payment.ApprovedByUserName);

    public static OnboardingPaymentDto ToOnboardingPaymentDto(OnboardingPayment payment) =>
        new(
            payment.Id,
            payment.PgOwnerId,
            payment.PropertyId,
            payment.Property?.Name ?? string.Empty,
            payment.PaymentType,
            payment.AdvanceBookingId,
            payment.GuestStayId,
            payment.GuestUserId,
            payment.GuestName,
            payment.GuestPhone,
            payment.GuestEmail,
            payment.RoomNumber,
            payment.BedLabel,
            payment.Amount,
            payment.PaymentMode,
            payment.PaymentStatus,
            payment.CashfreeLinkId,
            payment.CashfreeCfLinkId,
            payment.PaymentLink,
            payment.TransactionId,
            payment.PaidDate,
            payment.CreatedAt,
            payment.UpdatedAt,
            payment.PaymentMethod,
            payment.VerificationStatus,
            payment.ScreenshotImageUrl,
            payment.ScreenshotReceivedAt,
            payment.UtrReference,
            payment.ApprovedByUserName);

    public static AdvanceBookingDto ToAdvanceBookingDto(AdvanceBooking booking) =>
        new(
            booking.Id,
            booking.PgOwnerId,
            booking.PropertyId,
            booking.Property.Name,
            booking.Bed.UnitId,
            booking.Bed.Unit.Name,
            booking.BedId,
            booking.Bed.BedLabel,
            booking.Bed.Status,
            booking.GuestName,
            booking.GuestPhone,
            booking.ExpectedCheckInDate,
            booking.TokenAmount,
            booking.PaymentStatus,
            booking.BookingStatus,
            booking.CreatedAt,
            booking.PaymentMode,
            booking.OnboardingPayment is null ? null : ToOnboardingPaymentDto(booking.OnboardingPayment),
            booking.PaymentMethod,
            booking.VerificationStatus,
            booking.Notes);

    public static GuestStayDto ToGuestStayDto(GuestStay stay) =>
        ToGuestStayDto(stay, null);

    public static GuestStayDto ToGuestStayDto(GuestStay stay, OnboardingPayment? payment) =>
        new(
            stay.Id,
            stay.PgOwnerId,
            stay.PropertyId,
            stay.Property?.Name ?? string.Empty,
            stay.Bed?.UnitId,
            stay.Bed?.Unit?.Name ?? "-",
            stay.BedId,
            stay.Bed?.BedLabel ?? "Unassigned",
            stay.Bed?.Status,
            stay.GuestUserId,
            stay.GuestUser?.FullName ?? string.Empty,
            stay.GuestUser?.Email ?? string.Empty,
            stay.GuestUser?.Phone ?? string.Empty,
            stay.CheckInDate,
            stay.CheckOutDate,
            stay.AgreedMonthlyRent,
            stay.DepositPaid,
            stay.IdProofNumber,
            stay.IdProofUrl,
            stay.IsActive,
            stay.StayStatus,
            stay.NoticeGivenDate,
            stay.ExpectedCheckoutDate,
            stay.DepositRefundedAmount,
            stay.DamageDeductionAmount,
            stay.CheckoutNotes,
            payment is null ? null : ToOnboardingPaymentDto(payment),
            stay.Bed?.Unit?.IsAc ?? false,
            stay.Bed?.Unit?.HasAttachedBathroom ?? false,
            stay.IdProofType,
            stay.EmergencyContactName,
            stay.EmergencyContactPhone,
            stay.PermanentAddress,
            stay.OccupationOrCollege,
            stay.IdProofLast4,
            stay.IdProofFileKey,
            Gender: stay.Gender,
            HasAadhaarFront: stay.AadhaarFrontImageData is { Length: > 0 },
            HasAadhaarBack: stay.AadhaarBackImageData is { Length: > 0 },
            NextDueDate: (stay.IsActive && stay.StayStatus != GuestStayStatus.CheckedOut && !stay.CheckOutDate.HasValue)
                ? stay.NextDueDate
                : null,
            DepositRefundPolicy: stay.Property?.PaymentSettings?.DepositRefundPolicy,
            DepositPolicyNote: stay.Property?.PaymentSettings?.DepositPolicyNote);

    public static readonly System.Linq.Expressions.Expression<Func<PaymentTransaction, PaymentTransactionDto>> PaymentTransactionProjection =
        tx => new PaymentTransactionDto(
            tx.Id,
            tx.PgOwnerId,
            tx.PropertyId,
            tx.InvoiceId,
            tx.GatewayOrderId,
            tx.GatewayPaymentId,
            tx.Amount,
            tx.PaymentMode,
            tx.PaidAt,
            tx.ProofScreenshotUrl,
            tx.ApprovalStatus,
            tx.RejectionReason,
            tx.ReviewedAt,
            tx.PaymentMethod,
            tx.VerificationStatus,
            tx.ScreenshotImageUrl,
            tx.ScreenshotReceivedAt,
            tx.UtrReference,
            tx.ApprovedByUserName);

    public static PaymentTransactionDto ToPaymentTransactionDto(PaymentTransaction tx) =>
        new(
            tx.Id,
            tx.PgOwnerId,
            tx.PropertyId,
            tx.InvoiceId,
            tx.GatewayOrderId,
            tx.GatewayPaymentId,
            tx.Amount,
            tx.PaymentMode,
            tx.PaidAt,
            tx.ProofScreenshotUrl,
            tx.ApprovalStatus,
            tx.RejectionReason,
            tx.ReviewedAt,
            tx.PaymentMethod,
            tx.VerificationStatus,
            tx.ScreenshotImageUrl,
            tx.ScreenshotReceivedAt,
            tx.UtrReference,
            tx.ApprovedByUserName);

    public static RentInvoiceDto ToRentInvoiceDto(RentInvoice invoice, IReadOnlyList<PaymentTransactionDto>? paymentsOverride = null)
    {
        var balanceDue = Math.Max(0m, invoice.TotalAmount - invoice.AmountPaid);
        var payments = paymentsOverride is not null
            ? paymentsOverride.OrderByDescending(p => p.PaidAt).ToList()
            : invoice.PaymentTransactions
                .OrderByDescending(p => p.PaidAt)
                .Select(ToPaymentTransactionDto)
                .ToList();

        return new RentInvoiceDto(
            invoice.Id,
            invoice.PgOwnerId,
            invoice.PropertyId,
            invoice.Property.Name,
            invoice.StayId,
            invoice.Stay.GuestUserId,
            invoice.Stay.GuestUser.FullName,
            invoice.Stay.GuestUser.Phone,
            invoice.Stay.Bed?.Unit.Name ?? "-",
            invoice.Stay.Bed?.BedLabel ?? "Unassigned",
            invoice.BillingMonth,
            invoice.BaseRent,
            invoice.ElectricityCharges,
            invoice.OtherCharges,
            invoice.LateFee,
            invoice.Discount,
            invoice.TotalAmount,
            invoice.AmountPaid,
            balanceDue,
            invoice.DueDate,
            invoice.Status,
            invoice.GatewayOrderId,
            payments,
            invoice.CashfreePaymentSessionId,
            invoice.LastReminderSentAt,
            invoice.DueDate.AddDays(-2),
            invoice.Stay?.CheckInDate,
            invoice.AcBillBreakdown);
    }

    public static CommunicationLogDto ToCommunicationLogDto(
        CommunicationLog log,
        string propertyName,
        string guestName,
        string guestPhone,
        string guestEmail) =>
        new(
            log.Id,
            log.PgOwnerId,
            log.PropertyId,
            propertyName,
            log.GuestId,
            guestName,
            guestPhone,
            guestEmail,
            log.Type,
            log.Channel,
            log.MessageBody,
            log.Status,
            log.SentAt,
            log.RecipientPhone ?? guestPhone,
            log.TemplateName,
            log.ErrorMessage);

    public static StaffDto ToStaffDto(Staff staff) =>
        new(
            staff.Id,
            staff.PgOwnerId,
            staff.PropertyId,
            staff.Property.Name,
            staff.FullName,
            staff.Phone,
            staff.Email,
            staff.Role,
            staff.ShiftTimings,
            staff.MonthlySalary,
            staff.JoiningDate,
            staff.IdProofType,
            staff.IdProofNumber,
            staff.IsActive,
            staff.IsActive ? "Active" : "Inactive",
            staff.CreatedAt,
            staff.UpdatedAt);
}
