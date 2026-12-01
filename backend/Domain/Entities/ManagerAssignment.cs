namespace PgManagement.Api.Domain.Entities;

public class ManagerAssignment : ITenantEntity
{
    public int Id { get; set; }
    public int PgOwnerId { get; set; }
    public int ManagerId { get; set; }
    public int PropertyId { get; set; }
    public DateTime AssignedAt { get; set; } = DateTime.UtcNow;

    // Navigation properties
    public User PgOwner { get; set; } = null!;
    public User Manager { get; set; } = null!;
    public PgProperty Property { get; set; } = null!;
}
