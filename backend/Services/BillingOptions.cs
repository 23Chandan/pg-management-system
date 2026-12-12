namespace PgManagement.Api.Services;

public class BillingOptions
{
    public const string SectionName = "Billing";

    public int DueDayOfMonth { get; set; } = 5;
    public int GraceDays { get; set; } = 3;
    public decimal LateFeePerDay { get; set; } = 100m;
    public decimal MaxLateFee { get; set; } = 1000m;
    public string TimeZoneId { get; set; } = "India Standard Time";
    public int CheckIntervalMinutes { get; set; } = 60;
}

public class RazorpayOptions
{
    public const string SectionName = "Razorpay";

    public string DefaultKeyId { get; set; } = string.Empty;
    public string DefaultKeySecret { get; set; } = string.Empty;
    public string WebhookSecret { get; set; } = string.Empty;
    public bool AllowSimulatedOrders { get; set; } = true;
}

public class CashfreeOptions
{
    public const string SectionName = "Cashfree";

    public string AppId { get; set; } = string.Empty;
    public string SecretKey { get; set; } = string.Empty;
    public string Environment { get; set; } = "SANDBOX";
    public string ApiVersion { get; set; } = "2023-08-01";
    public string ReturnUrl { get; set; } = "http://localhost:3000/guest/payments/cashfree/return?order_id={order_id}";
    public string LinkReturnUrl { get; set; } = "http://localhost:3000/payments/cashfree-link/return?link_id={link_id}";
    public string WebhookSecret { get; set; } = string.Empty;
    public bool AllowSimulatedOrders { get; set; } = true;
}

public class OnboardingOptions
{
    public const string SectionName = "Onboarding";

    public int InviteHoldHours { get; set; } = 48;
    public int OtpExpiryMinutes { get; set; } = 10;
    public int MaxOtpAttempts { get; set; } = 5;
    public int SignedUrlExpiryMinutes { get; set; } = 5;
    public string FileSigningSecret { get; set; } = string.Empty;
    public string PrivateStorageRoot { get; set; } = "App_Data/private-idproofs";
    public int HoldExpiryCheckIntervalMinutes { get; set; } = 15;
}
