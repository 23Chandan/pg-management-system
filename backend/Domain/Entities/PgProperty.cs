namespace PgManagement.Api.Domain.Entities;

public class PgProperty
{
    public int Id { get; set; }
    public int OwnerId { get; set; }
    public string PropertyCode { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string PgType { get; set; } = "Co-living";
    public string Address { get; set; } = string.Empty;
    public string City { get; set; } = string.Empty;
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public string? Gstin { get; set; }
    public string? RazorpayKeyId { get; set; }
    /// <summary>Encrypted at rest via ASP.NET Core Data Protection (IPropertySecretProtector).</summary>
    public string? RazorpayKeySecret { get; set; }
    /// <summary>Encrypted at rest via ASP.NET Core Data Protection (IPropertySecretProtector).</summary>
    public string? RazorpayWebhookSecret { get; set; }
    public string? CashfreeAppId { get; set; }
    /// <summary>Encrypted at rest via ASP.NET Core Data Protection (IPropertySecretProtector).</summary>
    public string? CashfreeSecretKey { get; set; }
    /// <summary>Encrypted at rest via ASP.NET Core Data Protection (IPropertySecretProtector).</summary>
    public string? CashfreeWebhookSecret { get; set; }
    public string? HouseRules { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    // Navigation properties
    public User Owner { get; set; } = null!;
    public PropertyPaymentSettings? PaymentSettings { get; set; }
    public ICollection<ManagerAssignment> ManagerAssignments { get; set; } = new List<ManagerAssignment>();
    public ICollection<PropertyAmenity> PropertyAmenities { get; set; } = new List<PropertyAmenity>();
    public ICollection<PropertyImage> Images { get; set; } = new List<PropertyImage>();
    public ICollection<Floor> Floors { get; set; } = new List<Floor>();
    public ICollection<Unit> Units { get; set; } = new List<Unit>();
    public ICollection<Bed> Beds { get; set; } = new List<Bed>();
    public ICollection<AdvanceBooking> AdvanceBookings { get; set; } = new List<AdvanceBooking>();
    public ICollection<GuestStay> GuestStays { get; set; } = new List<GuestStay>();
    public ICollection<RentInvoice> RentInvoices { get; set; } = new List<RentInvoice>();
    public ICollection<PaymentTransaction> PaymentTransactions { get; set; } = new List<PaymentTransaction>();
    public ICollection<CommunicationLog> CommunicationLogs { get; set; } = new List<CommunicationLog>();
    public ICollection<Staff> StaffMembers { get; set; } = new List<Staff>();
    public ICollection<PropertyExpense> PropertyExpenses { get; set; } = new List<PropertyExpense>();
    public ICollection<StaffSalaryPayment> StaffSalaryPayments { get; set; } = new List<StaffSalaryPayment>();
    public ICollection<ElectricityReading> ElectricityReadings { get; set; } = new List<ElectricityReading>();
    public ICollection<MaintenanceComplaint> MaintenanceComplaints { get; set; } = new List<MaintenanceComplaint>();
    public ICollection<FoodMenu> FoodMenus { get; set; } = new List<FoodMenu>();
    public ICollection<PropertyNotice> PropertyNotices { get; set; } = new List<PropertyNotice>();
}
