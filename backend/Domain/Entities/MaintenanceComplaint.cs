using PgManagement.Api.Domain.Enums;

namespace PgManagement.Api.Domain.Entities;

public class MaintenanceComplaint : ITenantEntity
{
    public int Id { get; set; }
    public int PgOwnerId { get; set; }
    public int PropertyId { get; set; }
    public int? GuestStayId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Category { get; set; } = "Other";
    public ComplaintStatus Status { get; set; } = ComplaintStatus.Open;
    public string? ResolutionNotes { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ResolvedAt { get; set; }

    // Navigation properties
    public User PgOwner { get; set; } = null!;
    public PgProperty Property { get; set; } = null!;
    public GuestStay? GuestStay { get; set; }
}
