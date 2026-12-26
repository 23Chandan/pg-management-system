using PgManagement.Api.Domain.Enums;

namespace PgManagement.Api.Domain.Entities;

public class GuestStay : ITenantEntity
{
    public int Id { get; set; }
    public int PgOwnerId { get; set; }
    public int PropertyId { get; set; }
    public int GuestUserId { get; set; }
    public int? BedId { get; set; }
    public DateOnly CheckInDate { get; set; }
    public DateOnly? CheckOutDate { get; set; }
    public decimal AgreedMonthlyRent { get; set; }
    public decimal DepositPaid { get; set; }
    public string? IdProofType { get; set; }
    public string? IdProofNumber { get; set; }
    public string? IdProofLast4 { get; set; }
    public string? IdProofFileKey { get; set; }
    public string? IdProofUrl { get; set; }
    public byte[]? AadhaarFrontImageData { get; set; }
    public string? AadhaarFrontContentType { get; set; }
    public byte[]? AadhaarBackImageData { get; set; }
    public string? AadhaarBackContentType { get; set; }
    public string? Gender { get; set; }
    public string? PermanentAddress { get; set; }
    public string? OccupationOrCollege { get; set; }
    public string? EmergencyContactName { get; set; }
    public string? EmergencyContactPhone { get; set; }
    public InitialPaymentOption InitialPaymentOption { get; set; } = InitialPaymentOption.RentAndDeposit;
    public string BillingCycleType { get; set; } = "Anniversary"; // "Anniversary" | "CalendarFirst"
    public DateOnly NextDueDate { get; set; }
    public int? InitialProrataDays { get; set; }
    public decimal? InitialProrataAmount { get; set; }
    public DateOnly? PreDueReminderSentForDueDate { get; set; }
    public DateOnly? DueDayReminderSentForDueDate { get; set; }
    public GuestStayStatus StayStatus { get; set; } = GuestStayStatus.Active;
    public DateOnly? NoticeGivenDate { get; set; }
    public DateOnly? ExpectedCheckoutDate { get; set; }
    public decimal? DepositRefundedAmount { get; set; }
    public decimal? DamageDeductionAmount { get; set; }
    public string? CheckoutNotes { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    // Navigation properties
    public User PgOwner { get; set; } = null!;
    public PgProperty Property { get; set; } = null!;
    public User GuestUser { get; set; } = null!;
    public Bed? Bed { get; set; }
    public ICollection<RentInvoice> RentInvoices { get; set; } = new List<RentInvoice>();
    public ICollection<MaintenanceComplaint> Complaints { get; set; } = new List<MaintenanceComplaint>();
}
