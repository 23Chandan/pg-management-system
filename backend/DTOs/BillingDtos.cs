using System.ComponentModel.DataAnnotations;
using PgManagement.Api.Domain.Enums;

namespace PgManagement.Api.DTOs;

public record ProRataPreviewRequest(
    int? StayId = null,
    [Range(0, 1000000)] decimal? AgreedMonthlyRent = null,
    DateOnly? CheckInDate = null,
    DateOnly? CheckOutDate = null,
    [RegularExpression(@"^\d{4}-(0[1-9]|1[0-2])$")] string? BillingMonth = null);

public record RentCalculationBreakdownDto(
    string BillingMonth,
    decimal AgreedMonthlyRent,
    int DaysInMonth,
    int BillableDays,
    bool IsProRata,
    DateOnly PeriodStart,
    DateOnly PeriodEnd,
    decimal CalculatedBaseRent);

public record GenerateMonthlyInvoicesRequest(
    [RegularExpression(@"^\d{4}-(0[1-9]|1[0-2])$")] string? BillingMonth = null,
    int? PropertyId = null,
    int? OwnerId = null);

public record GenerateStayInvoiceRequest(
    [Required] int StayId,
    [RegularExpression(@"^\d{4}-(0[1-9]|1[0-2])$")] string? BillingMonth = null,
    [Range(0, 500000)] decimal ElectricityCharges = 0m,
    [Range(0, 500000)] decimal OtherCharges = 0m,
    [Range(0, 500000)] decimal Discount = 0m);

public record UpdateInvoiceChargesRequest(
    [Range(0, 500000)] decimal ElectricityCharges,
    [Range(0, 500000)] decimal OtherCharges,
    [Range(0, 500000)] decimal LateFee,
    [Range(0, 500000)] decimal Discount);

public record ApplyLateFeesRequest(
    DateOnly? AsOfDate = null,
    int? PropertyId = null,
    int? OwnerId = null);

public record RecordManualPaymentRequest(
    [Range(0.01, 5000000)] decimal Amount,
    [Required] PaymentMode PaymentMode,
    string? ReferenceNumber = null,
    DateTime? PaidAt = null);

public record PaymentTransactionDto(
    int Id,
    int PgOwnerId,
    int PropertyId,
    int InvoiceId,
    string? GatewayOrderId,
    string? GatewayPaymentId,
    decimal Amount,
    PaymentMode PaymentMode,
    DateTime PaidAt,
    string? ProofScreenshotUrl,
    PaymentApprovalStatus ApprovalStatus,
    string? RejectionReason,
    DateTime? ReviewedAt,
    string PaymentMethod = "Cash",
    string VerificationStatus = "Paid",
    string? ScreenshotImageUrl = null,
    DateTimeOffset? ScreenshotReceivedAt = null,
    string? UtrReference = null,
    string? ApprovedByUserName = null);

public record SubmitUpiProofRequest(
    [Range(0.01, 5000000)] decimal Amount,
    [Required, MaxLength(150)] string UtrReference,
    [MaxLength(1000)] string? ProofScreenshotUrl = null,
    [MaxLength(260)] string? ProofFileKey = null,
    string? ProofImageBase64 = null);

public record RejectUpiProofRequest(
    [MaxLength(300)] string? RejectionReason = null);

public record PendingPaymentApprovalDto(
    int Id,
    int PropertyId,
    string PropertyName,
    int InvoiceId,
    string BillingMonth,
    int GuestUserId,
    string GuestName,
    string GuestPhone,
    string RoomNumber,
    string BedLabel,
    decimal Amount,
    string? GatewayPaymentId,
    string? ProofScreenshotUrl,
    PaymentApprovalStatus ApprovalStatus,
    DateTime PaidAt,
    string SourceType = "PaymentTransaction",
    string VerificationStatus = "PendingApproval",
    string? ScreenshotImageUrl = null,
    bool HasDbScreenshot = false,
    string PaymentMethod = "DirectUpi");

public record RentInvoiceDto(
    int Id,
    int PgOwnerId,
    int PropertyId,
    string PropertyName,
    int StayId,
    int GuestUserId,
    string GuestName,
    string GuestPhone,
    string RoomNumber,
    string BedLabel,
    string BillingMonth,
    decimal BaseRent,
    decimal ElectricityCharges,
    decimal OtherCharges,
    decimal LateFee,
    decimal Discount,
    decimal TotalAmount,
    decimal AmountPaid,
    decimal BalanceDue,
    DateOnly DueDate,
    InvoiceStatus Status,
    string? GatewayOrderId,
    List<PaymentTransactionDto> Payments,
    string? CashfreePaymentSessionId = null,
    DateTime? LastReminderSentAt = null,
    DateOnly? ReminderDate = null,
    DateOnly? CheckInDate = null,
    string? AcBillBreakdown = null);

public record MonthlyBillingBatchResultDto(
    string BillingMonth,
    int CreatedCount,
    int SkippedExistingCount,
    List<RentInvoiceDto> CreatedInvoices);

public record LateFeeRunResultDto(
    DateOnly AsOfDate,
    int UpdatedInvoicesCount,
    decimal TotalLateFeesAdded);

public record RazorpayOrderResponseDto(
    int InvoiceId,
    string OrderId,
    long AmountInPaise,
    decimal Amount,
    string Currency,
    string KeyId,
    string Receipt,
    bool IsSimulated);

public record CreateCashfreeOrderRequest(
    string? ReturnUrl = null);

public record CashfreeOrderResponseDto(
    int InvoiceId,
    string OrderId,
    string PaymentSessionId,
    decimal Amount,
    string Currency,
    string Environment,
    bool IsSimulated);

public record VerifyCashfreeOrderRequest(
    [Required] string OrderId);

public record CashfreePaymentVerificationDto(
    string Status,
    int InvoiceId,
    string OrderId,
    string OrderStatus,
    string? PaymentId,
    decimal Amount,
    InvoiceStatus InvoiceStatus,
    bool AlreadyProcessed,
    int? GuestUserId = null,
    string? GuestName = null,
    string? PropertyName = null,
    string? RoomNumber = null,
    string? BedLabel = null,
    string? BillingMonth = null,
    DateTime? PaidAt = null);

public record BulkRentRemindersRequest(
    int? PropertyId = null,
    bool OverdueOnly = false,
    bool ApplyLateFee = false,
    List<int>? InvoiceIds = null);

public record BulkRentReminderItemDto(
    int InvoiceId,
    string GuestName,
    string Phone,
    decimal Amount,
    bool Success,
    string? ErrorMessage = null,
    DateTime? LastReminderSentAt = null,
    string? WhatsappShareUrl = null);

public record BulkRentReminderResultDto(
    int TotalUnpaid,
    int SentCount,
    int FailedCount,
    int SkippedCount,
    List<BulkRentReminderItemDto> Results);
