namespace PgManagement.Api.DTOs;

public record PropertyPaymentSettingsDto(
    int PropertyId,
    string PropertyName,
    string DepositRefundPolicy,
    string? DepositPolicyNote,
    bool EnableCashfree,
    bool EnableDirectUpi,
    bool EnableCash,
    string? UpiId,
    string? UpiMobileNumber,
    string? BankAccountHolderName,
    string? UpiQrImageUrl,
    DateTime? UpdatedAt,
    string? HouseRules = null,
    string? Gstin = null,
    string? CashfreeAppId = null,
    bool HasCashfreeCredentials = false,
    string? RazorpayKeyId = null,
    bool HasRazorpayCredentials = false,
    decimal AcElectricityRatePerUnit = 0m);

public record UpdatePropertyPaymentSettingsRequest(
    string DepositRefundPolicy = "Refundable",
    string? DepositPolicyNote = null,
    bool EnableCashfree = true,
    bool EnableDirectUpi = false,
    bool EnableCash = true,
    string? UpiId = null,
    string? UpiMobileNumber = null,
    string? BankAccountHolderName = null,
    string? UpiQrImageUrl = null,
    string? HouseRules = null,
    string? Gstin = null,
    string? CashfreeAppId = null,
    string? CashfreeSecretKey = null,
    string? CashfreeWebhookSecret = null,
    string? RazorpayKeyId = null,
    string? RazorpayKeySecret = null,
    string? RazorpayWebhookSecret = null,
    decimal? AcElectricityRatePerUnit = null);

public record UpdateAcRateRequest(decimal AcElectricityRatePerUnit);
