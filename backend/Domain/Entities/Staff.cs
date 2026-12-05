using PgManagement.Api.Domain.Enums;

namespace PgManagement.Api.Domain.Entities;

public class Staff : ITenantEntity
{
    public int Id { get; set; }
    public int PgOwnerId { get; set; }
    public int PropertyId { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public string? Email { get; set; }
    public StaffRole Role { get; set; }
    public string? ShiftTimings { get; set; }
    public decimal MonthlySalary { get; set; }
    public DateOnly JoiningDate { get; set; }
    public string? IdProofType { get; set; }
    public string? IdProofNumber { get; set; }
    public bool IsActive { get; set; } = true;
    public bool IsDeleted { get; set; } = false;
    public DateTime? DeletedAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }

    // Navigation properties
    public User PgOwner { get; set; } = null!;
    public PgProperty Property { get; set; } = null!;
    public ICollection<StaffSalaryPayment> SalaryPayments { get; set; } = new List<StaffSalaryPayment>();
}
