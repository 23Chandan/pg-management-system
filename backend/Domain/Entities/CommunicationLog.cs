using PgManagement.Api.Domain.Enums;

namespace PgManagement.Api.Domain.Entities;

public class CommunicationLog
{
    public int Id { get; set; }
    public int PgOwnerId { get; set; }
    public int? PropertyId { get; set; }
    public int? GuestId { get; set; }
    public string? GuestName { get; set; }
    public string? RecipientPhone { get; set; }
    public string? TemplateName { get; set; }
    public string? ExternalMessageId { get; set; }
    public string? ErrorMessage { get; set; }
    public CommunicationType Type { get; set; }
    public CommunicationChannel Channel { get; set; }
    public string MessageBody { get; set; } = string.Empty;
    public CommunicationStatus Status { get; set; } = CommunicationStatus.Queued;
    public DateTime SentAt { get; set; } = DateTime.UtcNow;

    // Navigation properties
    public User PgOwner { get; set; } = null!;
    public PgProperty? Property { get; set; }
    public User? Guest { get; set; }
}
