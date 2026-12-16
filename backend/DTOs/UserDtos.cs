using System.ComponentModel.DataAnnotations;
using PgManagement.Api.Domain.Enums;

namespace PgManagement.Api.DTOs;

public record CreateUserRequest(
    [Required, MaxLength(150)] string FullName,
    [Required, EmailAddress, MaxLength(200)] string Email,
    [Required, MaxLength(20)] string Phone,
    [Required, MinLength(6)] string Password,
    [Required] UserRole Role,
    int? OwnerId = null,
    int? PropertyId = null,
    List<int>? PropertyIds = null,
    DateOnly? DateOfBirth = null,
    OnboardingPaymentMode PaymentMode = OnboardingPaymentMode.Cash,
    bool CashReceived = false,
    [Range(0, 5000000)] decimal? RegistrationPaymentAmount = null,
    [MaxLength(500)] string? ReturnUrl = null);

public record AssignManagerPropertiesRequest(
    [Required] List<int> PropertyIds);

public record UpdateUserStatusRequest(
    bool IsActive);

public record UserResponse(
    int Id,
    string FullName,
    string Email,
    string Phone,
    UserRole Role,
    int? ParentOwnerId,
    int? PropertyId,
    List<int> AssignedPropertyIds,
    DateOnly? DateOfBirth,
    bool IsActive,
    DateTime CreatedAt,
    OnboardingPaymentDto? Payment = null,
    bool WhatsAppNotificationWarning = false,
    string? WhatsAppWarningMessage = null);
