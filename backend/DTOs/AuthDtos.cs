using System.ComponentModel.DataAnnotations;
using PgManagement.Api.Domain.Enums;

namespace PgManagement.Api.DTOs;

public record LoginRequest(
    [Required, MaxLength(200)] string Email,
    [Required] string Password);

public record GuestOtpRequestDto(
    [Required, MaxLength(20)] string Phone);

public record GuestOtpVerifyDto(
    [Required, MaxLength(20)] string Phone,
    [Required, MaxLength(10)] string Otp);

public record GuestOtpDispatchResultDto(
    bool Sent,
    string MaskedPhone,
    string Message,
    string? DevOtpPreview = null);

public record AuthenticatedUserDto(
    int Id,
    string FullName,
    string Email,
    string Phone,
    UserRole Role,
    int? OwnerId,
    List<int> PropertyIds,
    bool IsActive);

public record LoginResponse(
    string Token,
    DateTime ExpiresAt,
    AuthenticatedUserDto User);
