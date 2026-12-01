using System.ComponentModel.DataAnnotations;
using PgManagement.Api.Domain.Enums;

namespace PgManagement.Api.DTOs;

public record LoginRequest(
    [Required, EmailAddress] string Email,
    [Required] string Password);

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
