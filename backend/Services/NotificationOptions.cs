namespace PgManagement.Api.Services;

public class WhatsAppOptions
{
    public const string SectionName = "WhatsApp";

    public string Provider { get; set; } = "WaLink";
    public bool Enabled { get; set; } = false;
    public string ApiVersion { get; set; } = "v25.0";
    public string PhoneNumberId { get; set; } = string.Empty;
    public string AccessToken { get; set; } = string.Empty;
    public string DefaultCountryCode { get; set; } = "91";
    public string DefaultTemplateName { get; set; } = "hello_world";
    public string DefaultTemplateLanguage { get; set; } = "en_US";
    public string OnboardingTemplateName { get; set; } = string.Empty;
    public string OnboardingTemplateLanguage { get; set; } = "en_US";
    public bool FallbackToTemplateOn131047 { get; set; } = true;
    public bool SimulateWhenDisabled { get; set; } = true;

    public bool IsWaLinkProvider =>
        string.IsNullOrWhiteSpace(Provider) ||
        string.Equals(Provider.Trim(), "WaLink", StringComparison.OrdinalIgnoreCase);
}

public class SmtpOptions
{
    public const string SectionName = "Smtp";

    public bool Enabled { get; set; } = false;
    public string Host { get; set; } = "smtp.gmail.com";
    public int Port { get; set; } = 587;
    public bool EnableSsl { get; set; } = true;
    public string Username { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public string FromEmail { get; set; } = "noreply@pgms.local";
    public string FromName { get; set; } = "PG Management System";
    public bool SimulateWhenDisabled { get; set; } = true;
}

public class NotificationWorkerOptions
{
    public const string SectionName = "Notifications";

    public int CheckIntervalMinutes { get; set; } = 60;
    public int ReminderDaysBeforeDue { get; set; } = 3;
}
