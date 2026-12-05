using PgManagement.Api.Domain.Enums;

namespace PgManagement.Api.Domain.Entities;

public class GuestOnboardingInvite : ITenantEntity
{
    public int Id { get; set; }
    public int PgOwnerId { get; set; }
    public int PropertyId { get; set; }
    public int RoomId { get; set; }
    public int BedId { get; set; }
    public string GuestName { get; set; } = string.Empty;
    public string WhatsAppNumber { get; set; } = string.Empty;
    public decimal AgreedMonthlyRent { get; set; }
    public decimal SecurityDepositAmount { get; set; }
    public InitialPaymentOption InitialPaymentOption { get; set; } = InitialPaymentOption.RentAndDeposit;
    public string OnboardingToken { get; set; } = string.Empty;
    public GuestOnboardingStatus OnboardingStatus { get; set; } = GuestOnboardingStatus.PendingSelfRegistration;
    public DateOnly CheckInDate { get; set; }
    public int? GuestStayId { get; set; }
    public int? InitialInvoiceId { get; set; }
    public string? CheckoutPaymentUrl { get; set; }
    public int? CreatedByUserId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? CompletedAt { get; set; }

    // Navigation properties
    public User PgOwner { get; set; } = null!;
    public PgProperty Property { get; set; } = null!;
    public Room Room { get; set; } = null!;
    public Bed Bed { get; set; } = null!;
    public GuestStay? GuestStay { get; set; }
    public RentInvoice? InitialInvoice { get; set; }
}
