using System.ComponentModel.DataAnnotations;
using PgManagement.Api.Domain.Enums;

namespace PgManagement.Api.DTOs;

public record GuestCheckInRequest(
    int? AdvanceBookingId = null,
    int? BedId = null,
    int? GuestUserId = null,
    [MaxLength(150)] string? FullName = null,
    [EmailAddress, MaxLength(200)] string? Email = null,
    [MaxLength(20)] string? Phone = null,
    [MinLength(6)] string? Password = null,
    DateOnly? DateOfBirth = null,
    DateOnly? CheckInDate = null,
    [Range(0, 1000000)] decimal? AgreedMonthlyRent = null,
    [Range(0, 5000000)] decimal? DepositPaid = null,
    [MaxLength(100)] string? IdProofNumber = null,
    [MaxLength(500)] string? IdProofUrl = null,
    bool MarkBookingPaymentPaid = false,
    int? OwnerId = null,
    OnboardingPaymentMode PaymentMode = OnboardingPaymentMode.Cash,
    bool CashReceived = false,
    [Range(0, 5000000)] decimal? RegistrationPaymentAmount = null,
    [MaxLength(500)] string? ReturnUrl = null);

public record ConvertBookingCheckInRequest(
    int? GuestUserId = null,
    [MaxLength(150)] string? FullName = null,
    [EmailAddress, MaxLength(200)] string? Email = null,
    [MaxLength(20)] string? Phone = null,
    [MinLength(6)] string? Password = null,
    DateOnly? DateOfBirth = null,
    DateOnly? CheckInDate = null,
    [Range(0, 1000000)] decimal? AgreedMonthlyRent = null,
    [Range(0, 5000000)] decimal? DepositPaid = null,
    [MaxLength(100)] string? IdProofNumber = null,
    [MaxLength(500)] string? IdProofUrl = null,
    bool MarkBookingPaymentPaid = false,
    int? OwnerId = null,
    OnboardingPaymentMode PaymentMode = OnboardingPaymentMode.Cash,
    bool CashReceived = false,
    [Range(0, 5000000)] decimal? RegistrationPaymentAmount = null,
    [MaxLength(500)] string? ReturnUrl = null);

public record GuestCheckOutRequest(
    DateOnly? CheckOutDate = null,
    bool MarkBedMaintenance = false,
    [Range(0, 5000000)] decimal? DepositRefundedAmount = null,
    [Range(0, 5000000)] decimal? DamageDeductionAmount = null,
    [MaxLength(1000)] string? CheckoutNotes = null,
    [MaxLength(40)] string SettlementMode = "RefundAndCheckOut",
    [Range(0, 5000000)] decimal? AppliedDepositAmount = null);

public record GiveNoticeRequest(
    [Required] DateOnly ExpectedCheckoutDate,
    DateOnly? NoticeGivenDate = null);

public record ApproveOnboardingRequest(
    [Required] int BedId,
    DateOnly? CheckInDate = null,
    [Range(0, 1000000)] decimal? AgreedMonthlyRent = null,
    [Range(0, 5000000)] decimal? DepositPaid = null);

public record UpdateGuestProfileRequest(
    [Required, MaxLength(20)] string Phone,
    [Required, EmailAddress, MaxLength(200)] string Email,
    [MaxLength(150)] string? EmergencyContactName = null,
    [MaxLength(20)] string? EmergencyContactPhone = null,
    [MaxLength(50)] string? IdProofType = null,
    [MaxLength(100)] string? IdProofNumber = null,
    [MaxLength(500)] string? IdProofUrl = null,
    [MaxLength(260)] string? IdProofFileKey = null,
    string? IdProofBase64 = null);

public record GuestStayDto(
    int Id,
    int PgOwnerId,
    int PropertyId,
    string PropertyName,
    int? RoomId,
    string RoomNumber,
    int? BedId,
    string BedLabel,
    BedStatus? BedStatus,
    int GuestUserId,
    string GuestName,
    string GuestEmail,
    string GuestPhone,
    DateOnly CheckInDate,
    DateOnly? CheckOutDate,
    decimal AgreedMonthlyRent,
    decimal DepositPaid,
    string? IdProofNumber,
    string? IdProofUrl,
    bool IsActive,
    GuestStayStatus StayStatus,
    DateOnly? NoticeGivenDate,
    DateOnly? ExpectedCheckoutDate,
    decimal? DepositRefundedAmount,
    decimal? DamageDeductionAmount,
    string? CheckoutNotes,
    OnboardingPaymentDto? Payment = null,
    bool IsAc = false,
    bool HasAttachedBathroom = false,
    string? IdProofType = null,
    string? EmergencyContactName = null,
    string? EmergencyContactPhone = null,
    string? PermanentAddress = null,
    string? OccupationOrCollege = null,
    string? IdProofLast4 = null,
    string? IdProofFileKey = null,
    WhatsAppDispatchResponseDto? WhatsAppDispatch = null,
    bool WhatsAppNotificationWarning = false,
    string? WhatsAppWarningMessage = null,
    string? Gender = null,
    bool HasAadhaarFront = false,
    bool HasAadhaarBack = false,
    DateOnly? NextDueDate = null,
    string? DepositRefundPolicy = null,
    string? DepositPolicyNote = null);

public record GuestListItemDto(
    int Id,
    string FullName,
    string Email,
    string Phone,
    int? ParentOwnerId,
    int? PropertyId,
    DateOnly? DateOfBirth,
    bool IsActive,
    DateTime CreatedAt,
    GuestStayDto? ActiveStay);

public record GuestDetailDto(
    int Id,
    string FullName,
    string Email,
    string Phone,
    int? ParentOwnerId,
    int? PropertyId,
    string? PropertyName,
    DateOnly? DateOfBirth,
    bool IsActive,
    DateTime CreatedAt,
    GuestStayDto? ActiveStay,
    List<GuestStayDto> StayHistory,
    List<RentInvoiceDto> Invoices,
    List<OnboardingPaymentDto> OnboardingPayments,
    List<CommunicationLogDto> Communications);
