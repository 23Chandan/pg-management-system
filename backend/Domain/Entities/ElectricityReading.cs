namespace PgManagement.Api.Domain.Entities;

public class ElectricityReading : ITenantEntity
{
    public int Id { get; set; }
    public int PgOwnerId { get; set; }
    public int PropertyId { get; set; }
    public int UnitId { get; set; }

    /// <summary>
    /// Billing month in YYYY-MM format (e.g., "2026-12").
    /// </summary>
    public string BillingMonth { get; set; } = string.Empty;
    public decimal PreviousReading { get; set; }
    public decimal CurrentReading { get; set; }
    public decimal RatePerUnit { get; set; }
    public decimal TotalBill { get; set; }
    public decimal SplitPerTenant { get; set; }
    public int ActiveTenantsCount { get; set; }
    public int RecordedByUserId { get; set; }
    public DateTime RecordedAt { get; set; } = DateTime.UtcNow;

    // Navigation properties
    public User PgOwner { get; set; } = null!;
    public PgProperty Property { get; set; } = null!;
    public Unit Unit { get; set; } = null!;
    public User RecordedByUser { get; set; } = null!;
}
