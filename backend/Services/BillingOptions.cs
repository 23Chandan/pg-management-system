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
