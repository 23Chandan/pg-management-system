namespace PgManagement.Api.Domain.Entities;

public class PropertyImage : ITenantEntity
{
    public int Id { get; set; }
    public int PgOwnerId { get; set; }
    public int PropertyId { get; set; }
    public byte[] ImageData { get; set; } = Array.Empty<byte>();
    public string ContentType { get; set; } = "image/jpeg";
    public string? FileName { get; set; }
    public int SortOrder { get; set; }
    public bool IsCover { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public User PgOwner { get; set; } = null!;
    public PgProperty Property { get; set; } = null!;
}
