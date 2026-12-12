using PgManagement.Api.Domain.Enums;

namespace PgManagement.Api.Domain.Entities;

public class User
{
    public int Id { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string? Email { get; set; }
    public string Phone { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public UserRole Role { get; set; }

    /// <summary>
    /// For PgManager and Guest, references the owning PgOwner user.
    /// Null for SuperAdmin and PgOwner.
    /// </summary>
    public int? ParentOwnerId { get; set; }

    /// <summary>
    /// Optional primary property scope for Guest users created prior to check-in.
    /// </summary>
    public int? PropertyId { get; set; }

    public DateOnly? DateOfBirth { get; set; }
    public bool IsActive { get; set; } = true;
    public int TokenVersion { get; set; } = 1;
    public string? OtpCodeHash { get; set; }
    public DateTime? OtpExpiresAtUtc { get; set; }
    public int OtpAttempts { get; set; }
    public DateTime? LastActivityAtUtc { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    // Navigation properties
    public User? ParentOwner { get; set; }
    public PgProperty? ScopedProperty { get; set; }
    public ICollection<User> ManagedUsers { get; set; } = new List<User>();
    public ICollection<PgProperty> OwnedProperties { get; set; } = new List<PgProperty>();
    public ICollection<ManagerAssignment> ManagerAssignments { get; set; } = new List<ManagerAssignment>();
    public ICollection<GuestStay> GuestStays { get; set; } = new List<GuestStay>();
    public ICollection<CommunicationLog> CommunicationLogs { get; set; } = new List<CommunicationLog>();
}
