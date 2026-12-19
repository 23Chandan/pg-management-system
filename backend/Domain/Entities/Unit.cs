using PgManagement.Api.Domain.Enums;

namespace PgManagement.Api.Domain.Entities;

public class Unit : ITenantEntity
{
    public int Id { get; set; }
    public int PgOwnerId { get; set; }
    public int PropertyId { get; set; }
    public int FloorId { get; set; }
    public UnitType Type { get; set; } = UnitType.Room;
    public string Name { get; set; } = string.Empty;
    public bool HasBeds { get; set; } = true;
    public bool IsAc { get; set; } = false;
    public bool HasAttachedBathroom { get; set; } = false;
    public bool HasCommonBathroom { get; set; } = false;
    public bool HasBalcony { get; set; } = false;
    public decimal? SecurityDeposit { get; set; }

    public User PgOwner { get; set; } = null!;
    public PgProperty Property { get; set; } = null!;
    public Floor Floor { get; set; } = null!;
    public ICollection<Bed> Beds { get; set; } = new List<Bed>();
    public ICollection<ElectricityReading> ElectricityReadings { get; set; } = new List<ElectricityReading>();
}
