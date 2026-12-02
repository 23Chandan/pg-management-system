namespace PgManagement.Api.Domain.Entities;

public class PgProperty
{
    public int Id { get; set; }
    public int OwnerId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Address { get; set; } = string.Empty;
    public string City { get; set; } = string.Empty;
    public string? Gstin { get; set; }
    public string? RazorpayKeyId { get; set; }
    public string? RazorpayKeySecret { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    // Navigation properties
    public User Owner { get; set; } = null!;
    public ICollection<ManagerAssignment> ManagerAssignments { get; set; } = new List<ManagerAssignment>();
    public ICollection<Room> Rooms { get; set; } = new List<Room>();
    public ICollection<Bed> Beds { get; set; } = new List<Bed>();
    public ICollection<AdvanceBooking> AdvanceBookings { get; set; } = new List<AdvanceBooking>();
    public ICollection<GuestStay> GuestStays { get; set; } = new List<GuestStay>();
    public ICollection<RentInvoice> RentInvoices { get; set; } = new List<RentInvoice>();
    public ICollection<PaymentTransaction> PaymentTransactions { get; set; } = new List<PaymentTransaction>();
    public ICollection<CommunicationLog> CommunicationLogs { get; set; } = new List<CommunicationLog>();
    public ICollection<Staff> StaffMembers { get; set; } = new List<Staff>();
}
