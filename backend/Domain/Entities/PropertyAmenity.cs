namespace PgManagement.Api.Domain.Entities;

public class PropertyAmenity : ITenantEntity
{
    public int Id { get; set; }
    public int PgOwnerId { get; set; }
    public int PropertyId { get; set; }
    public int AmenityId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public User PgOwner { get; set; } = null!;
    public PgProperty Property { get; set; } = null!;
    public Amenity Amenity { get; set; } = null!;
}
