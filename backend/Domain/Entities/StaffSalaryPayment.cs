using PgManagement.Api.Domain.Enums;

namespace PgManagement.Api.Domain.Entities;

public class StaffSalaryPayment : ITenantEntity
{
    public int Id { get; set; }
    public int PgOwnerId { get; set; }
    public int PropertyId { get; set; }
    public int StaffMemberId { get; set; }

    /// <summary>
    /// Salary month in YYYY-MM format (e.g., "2026-12").
    /// </summary>
    public string Month { get; set; } = string.Empty;
    public decimal AmountPaid { get; set; }
    public DateOnly PaidDate { get; set; }
    public PaymentMode PaymentMode { get; set; } = PaymentMode.Cash;
    public string? Notes { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    // Navigation properties
    public User PgOwner { get; set; } = null!;
    public PgProperty Property { get; set; } = null!;
    public Staff StaffMember { get; set; } = null!;
}
