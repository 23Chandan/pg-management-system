using PgManagement.Api.Domain.Enums;

namespace PgManagement.Api.Domain.Entities;

public class Bed : ITenantEntity
{
    public int Id { get; set; }
    public int PgOwnerId { get; set; }
    public int PropertyId { get; set; }
    public int RoomId { get; set; }
    public string BedLabel { get; set; } = string.Empty;
    public BedStatus Status { get; set; } = BedStatus.Available;

    // Navigation properties
    public User PgOwner { get; set; } = null!;
    public PgProperty Property { get; set; } = null!;
    public Room Room { get; set; } = null!;
    public ICollection<AdvanceBooking> AdvanceBookings { get; set; } = new List<AdvanceBooking>();
    public ICollection<GuestStay> GuestStays { get; set; } = new List<GuestStay>();
}
