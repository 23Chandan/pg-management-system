using PgManagement.Api.Domain.Enums;

namespace PgManagement.Api.Domain.Entities;

public class GuestOnboardingInvite : ITenantEntity
{
    public int Id { get; set; }
    public int PgOwnerId { get; set; }
    public int PropertyId { get; set; }
    public int UnitId { get; set; }
    public int BedId { get; set; }
    public string GuestName { get; set; } = string.Empty;
    public string WhatsAppNumber { get; set; } = string.Empty;
    public string? GuestEmail { get; set; }
    public decimal AgreedMonthlyRent { get; set; }
    public decimal SecurityDepositAmount { get; set; }
    public InitialPaymentOption InitialPaymentOption { get; set; } = InitialPaymentOption.RentAndDeposit;
    public string BillingCycleType { get; set; } = "Anniversary"; // "Anniversary" | "CalendarFirst"
    public DateOnly? NextDueDate { get; set; }
    public int? InitialProrataDays { get; set; }
    public decimal? InitialProrataAmount { get; set; }
    public string? OnboardingToken { get; set; }
    public string TokenHash { get; set; } = string.Empty;
    public GuestOnboardingStatus OnboardingStatus { get; set; } = GuestOnboardingStatus.LinkSent;
    public DateOnly CheckInDate { get; set; }
    public DateTime ExpiresAtUtc { get; set; } = DateTime.UtcNow.AddHours(48);
    public DateTime? OpenedAtUtc { get; set; }
    public DateTime? DetailsSubmittedAtUtc { get; set; }
    public DateTime? PaidAtUtc { get; set; }
    public DateTime? ExpiredAtUtc { get; set; }
    public DateTime? CancelledAtUtc { get; set; }
    public bool AcceptedHouseRules { get; set; }
    public DateTime? AcceptedHouseRulesAtUtc { get; set; }
    public string? OtpCodeHash { get; set; }
    public DateTime? OtpExpiresAtUtc { get; set; }
    public DateTime? OtpVerifiedAtUtc { get; set; }
    public int OtpAttempts { get; set; }
    public int? GuestStayId { get; set; }
    public int? InitialInvoiceId { get; set; }
    public string? GatewayOrderId { get; set; }
    public string? CheckoutPaymentUrl { get; set; }
    public decimal PaymentReceivedAmount { get; set; }
    public bool RefundRequired { get; set; }
    public string? RefundReason { get; set; }
    public int? CreatedByUserId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? CompletedAt { get; set; }

    // Navigation properties
    public User PgOwner { get; set; } = null!;
    public PgProperty Property { get; set; } = null!;
    public Unit Unit { get; set; } = null!;
    public Bed Bed { get; set; } = null!;
    public GuestStay? GuestStay { get; set; }
    public RentInvoice? InitialInvoice { get; set; }
}
