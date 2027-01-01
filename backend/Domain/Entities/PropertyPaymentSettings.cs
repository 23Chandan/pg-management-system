namespace PgManagement.Api.Domain.Entities;

public class PropertyPaymentSettings : ITenantEntity
{
    public int Id { get; set; }
    public int PgOwnerId { get; set; }
    public int PropertyId { get; set; }

    /// <summary>"Refundable" | "PartiallyRefundable" | "NonRefundable"</summary>
    public string DepositRefundPolicy { get; set; } = "Refundable";
    public string? DepositPolicyNote { get; set; }

    /// <summary>Master toggle for exclusive WhatsApp routing (ON = Cashfree link only, OFF = Direct UPI QR + screenshot only).</summary>
    public bool EnableCashfree { get; set; } = true;
    public bool EnableDirectUpi { get; set; } = false;
    public bool EnableCash { get; set; } = true;

    public string? UpiId { get; set; }
    public string? UpiMobileNumber { get; set; }
    public string? BankAccountHolderName { get; set; }
    public string? UpiQrImageUrl { get; set; }
    public byte[]? UpiQrImageData { get; set; }
    public string? UpiQrContentType { get; set; }
    public decimal AcElectricityRatePerUnit { get; set; } = 0m;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    // Navigation properties
    public User PgOwner { get; set; } = null!;
    public PgProperty Property { get; set; } = null!;
}
