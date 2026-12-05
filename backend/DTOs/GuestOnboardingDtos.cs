using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using PgManagement.Api.Domain.Enums;

namespace PgManagement.Api.DTOs;

public record ManualGuestOnboardingRequest(
    [Required] int BedId,
    [Required, MaxLength(150)] string FullName,
    [Required, MaxLength(20)] string WhatsAppNumber,
    [Required, EmailAddress, MaxLength(200)] string Email,
    [MinLength(6)] string? Password = null,
    [Required] DateOnly CheckInDate = default,
    [Range(0, 1000000)] decimal AgreedMonthlyRent = 0m,
    [Range(0, 5000000)] decimal SecurityDepositAmount = 0m,
    [Required] InitialPaymentOption InitialPaymentOption = InitialPaymentOption.RentAndDeposit,
    DateOnly? DateOfBirth = null,
    [MaxLength(30)] string? Gender = null,
    [MaxLength(500)] string? PermanentAddress = null,
    [MaxLength(150)] string? OccupationOrCollege = null,
    [MaxLength(150)] string? EmergencyContactName = null,
    [MaxLength(20)] string? EmergencyContactPhone = null,
    [MaxLength(50)] string? IdProofType = null,
    [MaxLength(100)] string? IdProofNumber = null,
    [MaxLength(500)] string? IdProofUrl = null,
    string? FrontendBaseUrl = null);

public record CreateGuestOnboardingInviteRequest(
    [Required] int BedId,
    [Required, MaxLength(150)] string GuestName,
    [Required, MaxLength(20)] string WhatsAppNumber,
    [Required] DateOnly CheckInDate,
    [Range(0, 1000000)] decimal AgreedMonthlyRent,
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
    string OnboardingToken,
    string OnboardingUrl,
    GuestOnboardingStatus OnboardingStatus,
    int? GuestStayId,
    int? InitialInvoiceId,
    string? CheckoutPaymentUrl,
    DateTime CreatedAt,
    DateTime? CompletedAt,
    WhatsAppDispatchResponseDto? WhatsAppDispatch = null,
    [property: JsonPropertyName("whatsappShareUrl")] string? WhatsappShareUrl = null);

public record ManualOnboardingResultDto(
    GuestStayDto Stay,
    RentInvoiceDto InitialInvoice,
    string? CheckoutPaymentUrl,
    WhatsAppDispatchResponseDto? WhatsAppDispatch,
    string? DirectPayPageUrl = null,
    [property: JsonPropertyName("whatsappShareUrl")] string? WhatsappShareUrl = null);

public record PublicOnboardingInviteDetailDto(
    string OnboardingToken,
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
    [property: JsonPropertyName("whatsappShareUrl")] string? WhatsappShareUrl = null);

public record CompleteSelfOnboardingRequest(
    [Required, MaxLength(150)] string FullName,
    [Required, EmailAddress, MaxLength(200)] string Email,
    [Required, MaxLength(20)] string Phone,
    [MinLength(6)] string? Password = null,
    [Required] DateOnly DateOfBirth = default,
    [Required, MaxLength(30)] string Gender = "",
    [Required, MaxLength(500)] string PermanentAddress = "",
    [Required, MaxLength(150)] string OccupationOrCollege = "",
    [Required, MaxLength(150)] string EmergencyContactName = "",
    [Required, MaxLength(20)] string EmergencyContactPhone = "",
    [Required, MaxLength(50)] string IdProofType = "",
    [Required, MaxLength(100)] string IdProofNumber = "",
    [MaxLength(500)] string? IdProofUrl = null,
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
    [property: JsonPropertyName("whatsappShareUrl")] string? WhatsappShareUrl = null);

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
    string? CashfreePaymentLink);
