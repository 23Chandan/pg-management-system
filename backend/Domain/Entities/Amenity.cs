using PgManagement.Api.Domain.Enums;

namespace PgManagement.Api.Domain.Entities;

public class Amenity
{
    public int Id { get; set; }
    public string? Key { get; set; }
    public string Name { get; set; } = string.Empty;
    public AmenityCategory Category { get; set; } = AmenityCategory.Other;
    public bool IsPredefined { get; set; }
    public int? OwnerId { get; set; }
    public int SortOrder { get; set; }

    public User? Owner { get; set; }
    public ICollection<PropertyAmenity> PropertyAmenities { get; set; } = new List<PropertyAmenity>();
}
