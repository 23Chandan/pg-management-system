namespace PgManagement.Api.Domain.Entities;

public class GuestStay : ITenantEntity
{
    public int Id { get; set; }
    public int PgOwnerId { get; set; }
    public int PropertyId { get; set; }
    public int GuestUserId { get; set; }
    public int BedId { get; set; }
    public DateOnly CheckInDate { get; set; }
    public DateOnly? CheckOutDate { get; set; }
    public decimal AgreedMonthlyRent { get; set; }
    public decimal DepositPaid { get; set; }
    public string? IdProofNumber { get; set; }
    public string? IdProofUrl { get; set; }
    public bool IsActive { get; set; } = true;

    // Navigation properties
    public User PgOwner { get; set; } = null!;
    public PgProperty Property { get; set; } = null!;
    public User GuestUser { get; set; } = null!;
    public Bed Bed { get; set; } = null!;
    public ICollection<RentInvoice> RentInvoices { get; set; } = new List<RentInvoice>();
}
