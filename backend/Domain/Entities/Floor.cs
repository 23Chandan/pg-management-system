namespace PgManagement.Api.Domain.Entities;

public class Floor : ITenantEntity
{
    public int Id { get; set; }
    public int PgOwnerId { get; set; }
    public int PropertyId { get; set; }
    public int Level { get; set; }
    public string Label { get; set; } = string.Empty;

    public User PgOwner { get; set; } = null!;
    public PgProperty Property { get; set; } = null!;
    public ICollection<Unit> Units { get; set; } = new List<Unit>();
}
