using PgManagement.Api.Domain.Enums;

namespace PgManagement.Api.Domain.Entities;

public class AdvanceBooking : ITenantEntity
{
    public int Id { get; set; }
    public int PgOwnerId { get; set; }
    public int PropertyId { get; set; }
    public int BedId { get; set; }
    public string GuestName { get; set; } = string.Empty;
    public string GuestPhone { get; set; } = string.Empty;
    public DateOnly ExpectedCheckInDate { get; set; }
    public decimal TokenAmount { get; set; }
    public OnboardingPaymentMode PaymentMode { get; set; } = OnboardingPaymentMode.Cash;
    public AdvancePaymentStatus PaymentStatus { get; set; } = AdvancePaymentStatus.Pending;
    public BookingStatus BookingStatus { get; set; } = BookingStatus.Pending;
    public string PaymentMethod { get; set; } = "Cash";
    public string VerificationStatus { get; set; } = "Pending";
    public string? Notes { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    // Navigation properties
    public User PgOwner { get; set; } = null!;
    public PgProperty Property { get; set; } = null!;
    public Bed Bed { get; set; } = null!;
    public OnboardingPayment? OnboardingPayment { get; set; }
}
