using PgManagement.Api.Domain.Enums;

namespace PgManagement.Api.Domain.Entities;

public class OnboardingPayment : ITenantEntity
{
    public int Id { get; set; }
    public int PgOwnerId { get; set; }
    public int PropertyId { get; set; }
    public OnboardingPaymentType PaymentType { get; set; }
    public int? AdvanceBookingId { get; set; }
    public int? GuestStayId { get; set; }
    public int? GuestUserId { get; set; }
    public string GuestName { get; set; } = string.Empty;
    public string GuestPhone { get; set; } = string.Empty;
    public string? GuestEmail { get; set; }
    public string? RoomNumber { get; set; }
    public string? BedLabel { get; set; }
    public decimal Amount { get; set; }
    public OnboardingPaymentMode PaymentMode { get; set; } = OnboardingPaymentMode.Cash;
    public OnboardingPaymentStatus PaymentStatus { get; set; } = OnboardingPaymentStatus.Pending;
    public string PaymentMethod { get; set; } = "Cash";
    public string VerificationStatus { get; set; } = "Pending";
    public string? ScreenshotImageUrl { get; set; }
    public byte[]? ScreenshotImageData { get; set; }
    public string? ScreenshotContentType { get; set; }
    public DateTimeOffset? ScreenshotReceivedAt { get; set; }
    public string? UtrReference { get; set; }
    public string? GuestPhoneNormalized { get; set; }
    public int? VerifiedByUserId { get; set; }
    public DateTimeOffset? VerifiedAt { get; set; }
    public string? ApprovedByUserName { get; set; }
    public string? CashfreeLinkId { get; set; }
    public string? CashfreeCfLinkId { get; set; }
    public string? PaymentLink { get; set; }
    public string? TransactionId { get; set; }
    public DateTime? PaidDate { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }

    // Navigation properties
    public User PgOwner { get; set; } = null!;
    public PgProperty Property { get; set; } = null!;
    public AdvanceBooking? AdvanceBooking { get; set; }
    public GuestStay? GuestStay { get; set; }
    public User? GuestUser { get; set; }
}
