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
    DateTime? UpdatedAt,
    string PaymentMethod = "Cash",
    string VerificationStatus = "Pending",
    string? ScreenshotImageUrl = null,
    DateTimeOffset? ScreenshotReceivedAt = null,
    string? UtrReference = null,
    string? ApprovedByUserName = null);

public record SyncCashfreeReturnRequest(
    [Required] string LinkId);

public record MarkOnboardingCashPaidRequest(
    [MaxLength(150)] string? TransactionId = null);

public record OnboardingPaymentVerifyResultDto(
    string ResultStatus,
    string CashfreeLinkStatus,
    OnboardingPaymentDto Payment);

public record SendOnboardingPaymentReminderRequest(
    bool? AllowTemplateFallback = null,
    string? TemplateName = null,
    string? LanguageCode = null,
    [MaxLength(500)] string? ReturnUrl = null);

public record SyncPendingOnboardingPaymentsResultDto(
    int CheckedCount,
    int NewlyPaidCount,
    int RemainingPendingCount,
    List<OnboardingPaymentDto> NewlyPaidPayments);

public record SendDueOnboardingRemindersRequest(
    int? PropertyId = null,
    OnboardingPaymentMode? Mode = null,
    OnboardingPaymentType? Type = null,
    bool? AllowTemplateFallback = null);

public record WhatsAppDispatchResponseDto(
    bool Success,
    bool Simulated,
    string? NormalizedPhone,
    int? HttpStatusCode,
    string? ExternalId,
    bool UsedTemplateFallback,
    int? MetaErrorCode,
    string? ErrorMessage,
    string MessageBody,
    string? WhatsappShareUrl = null,
    string Provider = "WaLink",
    DateTime? LastReminderSentAt = null);

public record PendingPaymentRemindersBatchResultDto(
    int TotalPending,
    int SentCount,
    int FailedCount,
    int TemplateFallbackCount);
