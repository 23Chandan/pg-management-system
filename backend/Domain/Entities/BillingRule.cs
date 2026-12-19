namespace PgManagement.Api.Domain.Entities;

public class BillingRule : ITenantEntity
{
    public int Id { get; set; }
    public int PgOwnerId { get; set; }
    public int PropertyId { get; set; }
    public int? RoomId { get; set; } // null = Entire PG / Property-level

    public string RuleType { get; set; } = "RentIncrease"; // "RentIncrease" | "LateFee"

    // RentIncrease fields
    public decimal? RentDeltaAmount { get; set; }
    public string? EffectiveMonth { get; set; } // "YYYY-MM"

    // LateFee fields
    public string? LateFeeType { get; set; } // "Fixed" | "PerDay"
    public decimal? LateFeeAmount { get; set; }
    public int GraceDays { get; set; } = 2;
    public decimal? MaxLateFeeCap { get; set; }

    public string? Note { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? LastNotifiedAtUtc { get; set; }

    // Navigation properties
    public User PgOwner { get; set; } = null!;
    public PgProperty Property { get; set; } = null!;
    public Unit? Room { get; set; }
}
