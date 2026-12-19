using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using PgManagement.Api.Domain.Enums;

namespace PgManagement.Api.DTOs;

public record ManualGuestOnboardingRequest(
    [Required] int BedId,
    [Required, MaxLength(150)] string FullName,
    [Required, MaxLength(20)] string WhatsAppNumber,
    [EmailAddress, MaxLength(200)] string? Email = null,
    [Required] DateOnly CheckInDate = default,
    [Range(0.01, 1000000)] decimal AgreedMonthlyRent = 0m,
    [Range(0, 5000000)] decimal SecurityDepositAmount = 0m,
    [Required] InitialPaymentOption InitialPaymentOption = InitialPaymentOption.RentAndDeposit,
    DateOnly? DateOfBirth = null,
    [MaxLength(30)] string? Gender = null,
    [MaxLength(500)] string? PermanentAddress = null,
    [MaxLength(150)] string? OccupationOrCollege = null,
    [MaxLength(150)] string? EmergencyContactName = null,
    [MaxLength(20)] string? EmergencyContactPhone = null,
    [MaxLength(50)] string? IdProofType = null,
    [MaxLength(30)] string? IdProofLast4 = null,
    [MaxLength(100)] string? IdProofNumber = null,
    [MaxLength(260)] string? IdProofFileKey = null,
    string? IdProofBase64 = null,
    OnboardingManualPaymentMode ManualPaymentMode = OnboardingManualPaymentMode.NotPaid,
    [MaxLength(150)] string? PaymentReference = null,
    string? FrontendBaseUrl = null);

public record CreateGuestOnboardingInviteRequest(
    [Required] int BedId,
    [Required, MaxLength(150)] string GuestName,
    [Required, MaxLength(20)] string WhatsAppNumber,
    [Required] DateOnly CheckInDate,
    [Range(0.01, 1000000)] decimal AgreedMonthlyRent,
    [Range(0, 5000000)] decimal SecurityDepositAmount,
    [Required] InitialPaymentOption InitialPaymentOption = InitialPaymentOption.RentAndDeposit,
    string? FrontendBaseUrl = null);

public record GuestOnboardingInviteDto(
    int Id,
    int PropertyId,
    string PropertyName,
    int RoomId,
    string RoomNumber,
    bool IsAc,
    bool HasAttachedBathroom,
    int BedId,
    string BedLabel,
    string GuestName,
    string WhatsAppNumber,
    DateOnly CheckInDate,
    decimal AgreedMonthlyRent,
    decimal SecurityDepositAmount,
    InitialPaymentOption InitialPaymentOption,
    decimal InitialPayableAmount,
    string OnboardingUrl,
    GuestOnboardingStatus OnboardingStatus,
    int? GuestStayId,
    int? InitialInvoiceId,
    string? CheckoutPaymentUrl,
    DateTime CreatedAt,
    DateTime? CompletedAt,
    WhatsAppDispatchResponseDto? WhatsAppDispatch = null,
    [property: JsonPropertyName("whatsappShareUrl")] string? WhatsappShareUrl = null,
    DateTime? ExpiresAtUtc = null,
    DateTime? OpenedAtUtc = null,
    DateTime? DetailsSubmittedAtUtc = null,
    DateTime? PaidAtUtc = null,
    DateTime? ExpiredAtUtc = null,
    DateTime? CancelledAtUtc = null,
    decimal PaymentReceivedAmount = 0m,
    bool RefundRequired = false,
    string? RefundReason = null,
    string? FloorLabel = null,
    string? SharingLabel = null);

public record ManualOnboardingCashfreeDto(
    string OrderId,
    string PaymentSessionId,
    string? PaymentLink,
    string Environment,
    bool IsSimulated);

public record ManualOnboardingWhatsAppStatusDto(
    bool Sent,
    bool Simulated,
    string? Error,
    string? TemplateName = null,
    string? NormalizedPhone = null);

public record ManualOnboardingResultDto(
    GuestStayDto Stay,
    RentInvoiceDto InitialInvoice,
    string? CheckoutPaymentUrl,
    WhatsAppDispatchResponseDto? WhatsAppDispatch,
    string? DirectPayPageUrl = null,
    [property: JsonPropertyName("whatsappShareUrl")] string? WhatsappShareUrl = null,
    bool WhatsAppNotificationWarning = false,
    string? WhatsAppWarningMessage = null,
    ManualOnboardingCashfreeDto? Cashfree = null,
    ManualOnboardingWhatsAppStatusDto? WhatsappStatus = null);

public record PublicOnboardingInviteDetailDto(
    string PropertyName,
    string PropertyAddress,
    string PropertyCity,
    string RoomNumber,
    string SharingType,
    bool IsAc,
    bool HasAttachedBathroom,
    string BedLabel,
    string GuestName,
    string WhatsAppNumber,
    DateOnly CheckInDate,
    decimal AgreedMonthlyRent,
    decimal SecurityDepositAmount,
    InitialPaymentOption InitialPaymentOption,
    decimal TotalPayableAmount,
    string OnboardingStatus,
    int? InitialInvoiceId,
    string? CheckoutPaymentUrl,
    string? DirectPayPageUrl = null,
    string? GuestPhone = null,
    [property: JsonPropertyName("whatsappShareUrl")] string? WhatsappShareUrl = null,
    string? HouseRules = null,
    DateTime? ExpiresAtUtc = null,
    bool OtpVerified = false,
    string? FloorLabel = null,
    bool HasBalcony = false,
    bool RefundRequired = false,
    string? RefundReason = null,
    string? GatewayOrderId = null,
    string? ReceiptPdfUrl = null,
    string? ReceiptToken = null,
    string? WhatsappReceiptUrl = null);

public record OnboardingPaymentVerificationDto(
    string Status,
    string OnboardingStatus,
    string? GatewayOrderId,
    string? GatewayStatus,
    string? PaymentId,
    decimal AmountPaid,
    string? InvoiceStatus,
    string? Message,
    string? Error = null);

public record PublicOtpVerifyRequest(
    [Required, MaxLength(10)] string Otp);

public record PublicOtpResponseDto(
    bool Success,
    string Message,
    bool Verified = false,
    string? MaskedPhone = null,
    string? DevOtpPreview = null);

public record CompleteSelfOnboardingRequest(
    [Required, MaxLength(150)] string FullName,
    [Required, EmailAddress, MaxLength(200)] string Email,
    [Required, MaxLength(20)] string Phone,
    [Required] DateOnly DateOfBirth = default,
    [Required, MaxLength(30)] string Gender = "",
    [Required, MaxLength(500)] string PermanentAddress = "",
    [Required, MaxLength(150)] string OccupationOrCollege = "",
    [Required, MaxLength(150)] string EmergencyContactName = "",
    [Required, MaxLength(20)] string EmergencyContactPhone = "",
    [Required, MaxLength(50)] string IdProofType = "",
    [MaxLength(30)] string? IdProofLast4 = null,
    [MaxLength(100)] string? IdProofNumber = null,
    [MaxLength(260)] string? IdProofFileKey = null,
    string? IdProofBase64 = null,
    bool AcceptedHouseRules = false,
    string? FrontendBaseUrl = null);

public record CompleteSelfOnboardingResponseDto(
    int StayId,
    int InvoiceId,
    string BillingMonth,
    decimal TotalPayableAmount,
    string PaymentOptionLabel,
    string CheckoutPaymentUrl,
    string DirectPayPageUrl,
    WhatsAppDispatchResponseDto? WhatsAppDispatch,
    string Message,
    [property: JsonPropertyName("whatsappShareUrl")] string? WhatsappShareUrl = null,
    string OnboardingStatus = "DetailsSubmitted");

public record PublicPayInvoiceDto(
    int InvoiceId,
    string PropertyName,
    string PropertyAddress,
    string GuestName,
    string GuestPhone,
    string RoomNumber,
    string BedLabel,
    string BillingMonth,
    decimal BaseRent,
    decimal DepositOrOtherCharges,
    decimal ElectricityCharges,
    decimal LateFee,
    decimal Discount,
    decimal TotalAmount,
    decimal AmountPaid,
    decimal BalanceDue,
    DateOnly DueDate,
    string Status,
    string? GatewayOrderId,
    string? CashfreePaymentLink,
    string? PublicPayToken = null,
    string? CashfreePaymentSessionId = null,
    string CashfreeEnvironment = "sandbox");
