namespace PgManagement.Api.Domain.Entities;

public class Room : ITenantEntity
{
    public int Id { get; set; }
    public int PgOwnerId { get; set; }
    public int PropertyId { get; set; }
    public string RoomNumber { get; set; } = string.Empty;
    public int Floor { get; set; }
    public string SharingType { get; set; } = string.Empty;
    public decimal BaseRent { get; set; }
    public decimal? SecurityDeposit { get; set; }
    public bool IsAc { get; set; } = false;
    public bool HasAttachedBathroom { get; set; } = false;

    // Navigation properties
    public User PgOwner { get; set; } = null!;
    public PgProperty Property { get; set; } = null!;
    public ICollection<Bed> Beds { get; set; } = new List<Bed>();
    public ICollection<ElectricityReading> ElectricityReadings { get; set; } = new List<ElectricityReading>();
}
