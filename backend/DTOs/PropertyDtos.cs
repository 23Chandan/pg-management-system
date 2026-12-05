using System.ComponentModel.DataAnnotations;

namespace PgManagement.Api.DTOs;

public record CreatePropertyRequest(
    [Required, MaxLength(150)] string Name,
    [Required, MaxLength(300)] string Address,
    [Required, MaxLength(100)] string City,
    [MaxLength(20)] string? Gstin = null,
    [MaxLength(100)] string? RazorpayKeyId = null,
    [MaxLength(200)] string? RazorpayKeySecret = null,
    int? OwnerId = null,
    [MaxLength(32)] string? PropertyCode = null);

public record UpdatePropertyRequest(
    [Required, MaxLength(150)] string Name,
    [Required, MaxLength(300)] string Address,
    [Required, MaxLength(100)] string City,
    [MaxLength(20)] string? Gstin = null,
    [MaxLength(100)] string? RazorpayKeyId = null,
    [MaxLength(200)] string? RazorpayKeySecret = null,
    [MaxLength(32)] string? PropertyCode = null);

public record PropertySummaryDto(
    int Id,
    int OwnerId,
    string OwnerName,
    string PropertyCode,
    string Name,
    string Address,
    string City,
    string? Gstin,
    bool HasRazorpayConfigured,
    int TotalRooms,
    int TotalBeds,
    int AvailableBeds,
    int ReservedBeds,
    int OccupiedBeds,
    int MaintenanceBeds,
    DateTime CreatedAt);
