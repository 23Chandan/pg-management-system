using PgManagement.Api.Domain.Enums;

namespace PgManagement.Api.Domain.Entities;

public class PaymentTransaction : ITenantEntity
{
    public int Id { get; set; }
    public int PgOwnerId { get; set; }
    public int PropertyId { get; set; }
    public int InvoiceId { get; set; }
    public string? GatewayOrderId { get; set; }
    public string? GatewayPaymentId { get; set; }
    public decimal Amount { get; set; }
    public PaymentMode PaymentMode { get; set; }
    public string PaymentMethod { get; set; } = "Cash";
    public string VerificationStatus { get; set; } = "Paid";
    public DateTime PaidAt { get; set; } = DateTime.UtcNow;
    public string? ProofScreenshotUrl { get; set; }
    public string? ScreenshotImageUrl { get; set; }
    public byte[]? ScreenshotImageData { get; set; }
    public string? ScreenshotContentType { get; set; }
    public DateTimeOffset? ScreenshotReceivedAt { get; set; }
    public string? UtrReference { get; set; }
    public string? GuestPhoneNormalized { get; set; }
    public PaymentApprovalStatus ApprovalStatus { get; set; } = PaymentApprovalStatus.Approved;
    public string? RejectionReason { get; set; }
    public int? ReviewedByUserId { get; set; }
    public DateTime? ReviewedAt { get; set; }
    public int? VerifiedByUserId { get; set; }
    public DateTimeOffset? VerifiedAt { get; set; }
    public string? ApprovedByUserName { get; set; }

    // Navigation properties
    public User PgOwner { get; set; } = null!;
    public PgProperty Property { get; set; } = null!;
    public RentInvoice Invoice { get; set; } = null!;
    public User? ReviewedByUser { get; set; }
}
