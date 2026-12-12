using PgManagement.Api.Domain.Enums;

namespace PgManagement.Api.Domain.Entities;

public class Bed : ITenantEntity
{
    public int Id { get; set; }
    public int PgOwnerId { get; set; }
    public int PropertyId { get; set; }
    public int UnitId { get; set; }
    public string BedLabel { get; set; } = string.Empty;
    public decimal MonthlyRent { get; set; }
    public BedStatus Status { get; set; } = BedStatus.Vacant;

    // Navigation properties
    public User PgOwner { get; set; } = null!;
    public PgProperty Property { get; set; } = null!;
    public Unit Unit { get; set; } = null!;
    public ICollection<AdvanceBooking> AdvanceBookings { get; set; } = new List<AdvanceBooking>();
    public ICollection<GuestStay> GuestStays { get; set; } = new List<GuestStay>();
}
