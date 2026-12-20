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
    DateTime? UpdatedAt);

public record UpdatePropertyPaymentSettingsRequest(
    string DepositRefundPolicy = "Refundable",
    string? DepositPolicyNote = null,
    bool EnableCashfree = true,
    bool EnableDirectUpi = false,
    bool EnableCash = true,
    string? UpiId = null,
    string? UpiMobileNumber = null,
    string? BankAccountHolderName = null,
    string? UpiQrImageUrl = null);
