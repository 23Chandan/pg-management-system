using System.ComponentModel.DataAnnotations;
using PgManagement.Api.Domain.Enums;

namespace PgManagement.Api.DTOs;

// Expenses & Profit Ledger
public record CreatePropertyExpenseRequest(
    [Required] int PropertyId,
    [Required] ExpenseCategory Category,
    [Range(0.01, 100000000)] decimal Amount,
    [Required] DateOnly ExpenseDate,
    [MaxLength(500)] string? Notes = null);

public record PropertyExpenseDto(
    int Id,
    int PgOwnerId,
    int PropertyId,
    string PropertyName,
    ExpenseCategory Category,
    decimal Amount,
    DateOnly ExpenseDate,
    string? Notes,
    int RecordedByUserId,
    string RecordedByName,
    DateTime CreatedAt);

public record ExpenseCategorySummaryDto(
    string Category,
    decimal TotalAmount);

public record PropertyProfitSummaryDto(
    int PropertyId,
    string PropertyName,
    decimal Revenue,
    decimal Expenses,
    decimal NetProfit);

public record ProfitLedgerDto(
    string? Month,
    int? PropertyId,
    decimal RentRevenue,
    decimal OnboardingRevenue,
    decimal TotalRevenue,
    decimal PropertyExpensesTotal,
    decimal StaffSalaryTotal,
    decimal TotalExpenses,
    decimal NetProfit,
    decimal ProfitMarginPercent,
    List<ExpenseCategorySummaryDto> CategoryBreakdown,
    List<PropertyProfitSummaryDto> PropertyBreakdown);

// Staff Salary Payments
public record PayStaffSalaryRequest(
    [Required, RegularExpression(@"^\d{4}-(0[1-9]|1[0-2])$")] string Month,
    [Range(0.01, 10000000)] decimal AmountPaid,
    [Required] DateOnly PaidDate,
    [Required] PaymentMode PaymentMode,
    [MaxLength(300)] string? Notes = null);

public record StaffSalaryPaymentDto(
    int Id,
    int PgOwnerId,
    int PropertyId,
    string PropertyName,
    int StaffMemberId,
    string StaffName,
    string StaffRole,
    string Month,
    decimal AmountPaid,
    DateOnly PaidDate,
    PaymentMode PaymentMode,
    string? Notes,
    DateTime CreatedAt);

// Electricity Readings
public record RecordElectricityReadingRequest(
    [Required] int RoomId,
    [Required, RegularExpression(@"^\d{4}-(0[1-9]|1[0-2])$")] string BillingMonth,
    [Range(0, 10000000)] decimal PreviousReading,
    [Range(0, 10000000)] decimal CurrentReading,
    [Range(0, 10000)] decimal RatePerUnit);

public record ElectricityReadingDto(
    int Id,
    int PgOwnerId,
    int PropertyId,
    string PropertyName,
    int RoomId,
    string RoomNumber,
    string BillingMonth,
    decimal PreviousReading,
    decimal CurrentReading,
    decimal UnitsConsumed,
    decimal RatePerUnit,
    decimal TotalBill,
    decimal SplitPerTenant,
    int ActiveTenantsCount,
    int UpdatedInvoicesCount,
    DateTime RecordedAt);

// Maintenance Complaints
public record CreateComplaintRequest(
    int? PropertyId,
    int? GuestStayId,
    [Required, MaxLength(150)] string Title,
    [Required, MaxLength(2000)] string Description,
    [Required, MaxLength(50)] string Category);

public record UpdateComplaintStatusRequest(
    [Required] ComplaintStatus Status,
    [MaxLength(500)] string? ResolutionNotes = null);

public record MaintenanceComplaintDto(
    int Id,
    int PgOwnerId,
    int PropertyId,
    string PropertyName,
    int? GuestStayId,
    string? GuestName,
    string? RoomNumber,
    string? BedLabel,
    string Title,
    string Description,
    string Category,
    ComplaintStatus Status,
    string? ResolutionNotes,
    DateTime CreatedAt,
    DateTime? ResolvedAt);

// Food Menu & Notices
public record UpsertFoodMenuRequest(
    [Required] int PropertyId,
    [Required] DayOfWeek DayOfWeek,
    [Required, MaxLength(300)] string Breakfast,
    [Required, MaxLength(300)] string Lunch,
    [Required, MaxLength(300)] string Dinner);

public record FoodMenuDto(
    int Id,
    int PropertyId,
    string PropertyName,
    DayOfWeek DayOfWeek,
    string Breakfast,
    string Lunch,
    string Dinner,
    DateTime UpdatedAt);

public record CreatePropertyNoticeRequest(
    [Required] int PropertyId,
    [Required, MaxLength(200)] string Title,
    [Required, MaxLength(2000)] string Content);

public record PropertyNoticeDto(
    int Id,
    int PropertyId,
    string PropertyName,
    string Title,
    string Content,
    int CreatedByUserId,
    string CreatedByName,
    DateTime CreatedAt);

// Public Directory & QR Self-Onboarding
public record PublicAvailableBedDto(
    int BedId,
    string BedLabel,
    int RoomId,
    string RoomNumber,
    int Floor,
    string SharingType,
    decimal BaseRent,
    decimal? SecurityDeposit,
    bool IsAc,
    bool HasAttachedBathroom,
    bool HasCommonBathroom = false);

public record PublicSharingSummaryDto(
    string SharingType,
    decimal StartingRent,
    int AvailableBeds);

public record PublicFoodMenuItemDto(
    string DayOfWeek,
    string Breakfast,
    string Lunch,
    string Dinner);

public record PublicPgListingDto(
    int Id,
    string PropertyCode,
    string Name,
    string Address,
    string City,
    int TotalBeds,
    int AvailableBeds,
    decimal? StartingRent,
    List<PublicSharingSummaryDto> SharingOptions,
    List<PublicFoodMenuItemDto> FoodMenuPreview,
    string? CoverImageUrl = null,
    int ImageCount = 0,
    string PgType = "Co-living",
    List<string>? Amenities = null,
    string ListingType = "Partner");

public record PublicPgDetailDto(
    int Id,
    string PropertyCode,
    string Name,
    string Address,
    string City,
    int AvailableBedsCount,
    List<PublicAvailableBedDto> AvailableBeds,
    List<PublicSharingSummaryDto> SharingOptions,
    List<PublicFoodMenuItemDto> FoodMenu,
    string? CoverImageUrl = null,
    int ImageCount = 0,
    string PgType = "Co-living",
    List<string>? Amenities = null,
    string ListingType = "Partner");

public record QrSelfOnboardingRequest(
    [Required, MaxLength(150)] string FullName,
    [Required, EmailAddress, MaxLength(200)] string Email,
    [Required, MaxLength(20)] string Phone,
    [MinLength(6)] string? Password = null,
    DateOnly? DateOfBirth = null,
    [MaxLength(100)] string? IdProofNumber = null,
    int? PreferredBedId = null,
    DateOnly? ExpectedCheckInDate = null,
    [MaxLength(500)] string? Notes = null);

public record QrSelfOnboardingResponseDto(
    int StayId,
    int GuestUserId,
    string PropertyCode,
    string PropertyName,
    string StayStatus,
    string? SelectedBedLabel,
    string Message,
    bool RequiresOtpVerification = false,
    string? MaskedPhone = null,
    string? DevOtpPreview = null);

public record JoinOtpVerifyRequest(
    [Required, MaxLength(20)] string Phone,
    [Required, MaxLength(10)] string Otp);

public record JoinOtpResendRequest(
    [Required, MaxLength(20)] string Phone);

public record JoinOtpResultDto(
    bool Verified,
    string Message,
    string? MaskedPhone = null,
    string? DevOtpPreview = null);
