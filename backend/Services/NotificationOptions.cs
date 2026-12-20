namespace PgManagement.Api.Services;

public class WhatsAppOptions
{
    public const string SectionName = "WhatsApp";

    public string Provider { get; set; } = "WaLink";
    public bool Enabled { get; set; } = false;
    public string ApiVersion { get; set; } = "v21.0";
    public string PhoneNumberId { get; set; } = "1456631387541304";
    public string AccessToken { get; set; } = string.Empty;
    public string DefaultCountryCode { get; set; } = "91";
    public string WelcomeTemplateName { get; set; } = "pg_guest_welcome_onboarding";
    public string RentReminderTemplateName { get; set; } = "pg_rent_payment_reminder";
    public WhatsAppTemplateNames Templates { get; set; } = new();
    public string TemplateLanguage { get; set; } = "en";
    public bool WelcomeTemplateIncludePortalButton { get; set; } = true;
    public bool PaymentReminderTemplateIncludePortalButton { get; set; } = true;
    public string DefaultTemplateName { get; set; } = "hello_world";
    public string DefaultTemplateLanguage { get; set; } = "en_US";
    public string OnboardingTemplateName { get; set; } = string.Empty;
    public string OnboardingTemplateLanguage { get; set; } = "en_US";
    public bool FallbackToTemplateOn131047 { get; set; } = true;
    public bool SimulateWhenDisabled { get; set; } = true;
    public string WebhookVerifyToken { get; set; } = "pgms_whatsapp_verify_2026";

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

public class WhatsAppTemplateNames
{
    public string WelcomeOnboarding { get; set; } = "pg_guest_welcome_onboarding";
    public string RentPaymentReminder { get; set; } = "pg_rent_payment_reminder";
    public string RentRuleNotice { get; set; } = "pg_rent_rule_notice";
    public string GatewayPaymentLink { get; set; } = "pg_gateway_payment_link";
    public string UpiQrVerification { get; set; } = "pg_upi_qr_verification_request";
    public string PaymentReceiptPdf { get; set; } = "pg_payment_receipt_pdf";
    public string OverduePaymentReminder { get; set; } = "pg_overdue_payment_reminder";
}

public class NotificationWorkerOptions
{
    public const string SectionName = "Notifications";

    public int CheckIntervalMinutes { get; set; } = 60;
    public int ReminderDaysBeforeDue { get; set; } = 2;
}
