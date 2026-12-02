using System.ComponentModel.DataAnnotations;
using PgManagement.Api.Domain.Enums;

namespace PgManagement.Api.DTOs;

public record CreateStaffRequest(
    [Required] int PropertyId,
    [Required, MaxLength(150)] string FullName,
    [Required, MaxLength(20)] string Phone,
    [EmailAddress, MaxLength(200)] string? Email,
    [Required] StaffRole Role,
    [MaxLength(100)] string? ShiftTimings,
    [Range(0, 10000000)] decimal MonthlySalary,
    [Required] DateOnly JoiningDate,
    [MaxLength(50)] string? IdProofType = null,
    [MaxLength(100)] string? IdProofNumber = null,
    bool IsActive = true,
    int? OwnerId = null);

public record UpdateStaffRequest(
    [Required] int PropertyId,
    [Required, MaxLength(150)] string FullName,
    [Required, MaxLength(20)] string Phone,
    [EmailAddress, MaxLength(200)] string? Email,
    [Required] StaffRole Role,
    [MaxLength(100)] string? ShiftTimings,
    [Range(0, 10000000)] decimal MonthlySalary,
    [Required] DateOnly JoiningDate,
    [MaxLength(50)] string? IdProofType = null,
    [MaxLength(100)] string? IdProofNumber = null,
    bool IsActive = true);

public record UpdateStaffStatusRequest(
    bool IsActive);

public record StaffDto(
    int Id,
    int PgOwnerId,
    int PropertyId,
    string PropertyName,
    string FullName,
    string Phone,
    string? Email,
    StaffRole Role,
    string? ShiftTimings,
    decimal MonthlySalary,
    DateOnly JoiningDate,
    string? IdProofType,
    string? IdProofNumber,
    bool IsActive,
    string Status,
    DateTime CreatedAt,
    DateTime? UpdatedAt);
