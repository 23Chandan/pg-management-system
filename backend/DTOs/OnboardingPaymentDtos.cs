using System.ComponentModel.DataAnnotations;
using PgManagement.Api.Domain.Enums;

namespace PgManagement.Api.DTOs;

public record OnboardingPaymentDto(
    int Id,
    int PgOwnerId,
    int PropertyId,
    string PropertyName,
    OnboardingPaymentType PaymentType,
    int? AdvanceBookingId,
    int? GuestStayId,
    int? GuestUserId,
    string GuestName,
    string GuestPhone,
    string? GuestEmail,
    string? RoomNumber,
    string? BedLabel,
    decimal Amount,
    OnboardingPaymentMode PaymentMode,
    OnboardingPaymentStatus PaymentStatus,
    string? CashfreeLinkId,
    string? CashfreeCfLinkId,
    string? PaymentLink,
    string? TransactionId,
    DateTime? PaidDate,
    DateTime CreatedAt,
    DateTime? UpdatedAt);

public record SyncCashfreeReturnRequest(
    [Required] string LinkId);

public record MarkOnboardingCashPaidRequest(
    [MaxLength(150)] string? TransactionId = null);

public record OnboardingPaymentVerifyResultDto(
    string ResultStatus,
    string CashfreeLinkStatus,
    OnboardingPaymentDto Payment);
