using PgManagement.Api.Domain.Enums;

namespace PgManagement.Api.Domain.Entities;

public class RentInvoice : ITenantEntity
{
    public int Id { get; set; }
    public int PgOwnerId { get; set; }
    public int PropertyId { get; set; }
    public int StayId { get; set; }

    /// <summary>
    /// Billing month in YYYY-MM format (e.g., "2026-12").
    /// </summary>
    public string BillingMonth { get; set; } = string.Empty;
    public decimal BaseRent { get; set; }
    public decimal ElectricityCharges { get; set; }
    public decimal OtherCharges { get; set; }
    public decimal LateFee { get; set; }
    public decimal Discount { get; set; }
    public decimal TotalAmount { get; set; }
    public decimal AmountPaid { get; set; }
    public DateOnly DueDate { get; set; }
    public InvoiceStatus Status { get; set; } = InvoiceStatus.Unpaid;
    public string? PaymentMethod { get; set; }
    public string? VerificationStatus { get; set; }
    public string? GatewayOrderId { get; set; }
    public string? CashfreePaymentSessionId { get; set; }
    public DateTime? LastReminderSentAt { get; set; }
    public string? AcBillBreakdown { get; set; }

    // Navigation properties
    public User PgOwner { get; set; } = null!;
    public PgProperty Property { get; set; } = null!;
    public GuestStay Stay { get; set; } = null!;
    public ICollection<PaymentTransaction> PaymentTransactions { get; set; } = new List<PaymentTransaction>();
}
