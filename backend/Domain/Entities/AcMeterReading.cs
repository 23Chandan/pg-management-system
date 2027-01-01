namespace PgManagement.Api.Domain.Entities;

public class AcMeterReading : ITenantEntity
{
    public int Id { get; set; }
    public int PgOwnerId { get; set; }
    public int PropertyId { get; set; }
    public int RoomId { get; set; }
    public DateOnly ReadingDate { get; set; }
    public decimal PreviousReading { get; set; }
    public decimal CurrentReading { get; set; }
    public decimal ConsumedUnits { get; set; }
    public decimal RatePerUnit { get; set; }
    public decimal TotalBillAmount { get; set; }
    public string ReadingType { get; set; } = "MonthlyBilling";
    public int RecordedByUserId { get; set; }
    public string RecordedByUserName { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public User PgOwner { get; set; } = null!;
    public PgProperty Property { get; set; } = null!;
    public Unit Room { get; set; } = null!;
}
