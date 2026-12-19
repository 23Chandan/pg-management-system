using System.ComponentModel.DataAnnotations;

namespace PgManagement.Api.DTOs;

public record AmenityDto(
    int Id,
    string? Key,
    string Name,
    string Category,
    bool IsPredefined);

public record PropertyImageDto(
    int Id,
    string Url,
    bool IsCover,
    int SortOrder,
    string? FileName = null);

public record PropertyPhotoUploadDto(
    string Base64DataUrl,
    string? FileName = null);

public record CreatePropertyRequest(
    [Required, MaxLength(150)] string Name,
    [Required, MaxLength(300)] string Address,
    [MaxLength(100)] string? City = null,
    [MaxLength(20)] string PgType = "Co-living",
    [MaxLength(20)] string? Gstin = null,
    [MaxLength(100)] string? RazorpayKeyId = null,
    [MaxLength(200)] string? RazorpayKeySecret = null,
    int? OwnerId = null,
    [MaxLength(32)] string? PropertyCode = null,
    List<int>? AmenityIds = null,
    List<string>? CustomAmenities = null,
    [MaxLength(100)] string? CashfreeAppId = null,
    [MaxLength(200)] string? CashfreeSecretKey = null,
    [MaxLength(200)] string? CashfreeWebhookSecret = null,
    [MaxLength(4000)] string? HouseRules = null,
    [MaxLength(200)] string? RazorpayWebhookSecret = null,
    double? Latitude = null,
    double? Longitude = null,
    List<PropertyPhotoUploadDto>? NewPhotos = null);

public record UpdatePropertyRequest(
    [Required, MaxLength(150)] string Name,
    [Required, MaxLength(300)] string Address,
    [MaxLength(100)] string? City = null,
    [MaxLength(20)] string PgType = "Co-living",
    [MaxLength(20)] string? Gstin = null,
    [MaxLength(100)] string? RazorpayKeyId = null,
    [MaxLength(200)] string? RazorpayKeySecret = null,
    [MaxLength(32)] string? PropertyCode = null,
    List<int>? AmenityIds = null,
    List<string>? CustomAmenities = null,
    [MaxLength(100)] string? CashfreeAppId = null,
    [MaxLength(200)] string? CashfreeSecretKey = null,
    [MaxLength(200)] string? CashfreeWebhookSecret = null,
    [MaxLength(4000)] string? HouseRules = null,
    [MaxLength(200)] string? RazorpayWebhookSecret = null,
    double? Latitude = null,
    double? Longitude = null,
    List<PropertyPhotoUploadDto>? NewPhotos = null,
    List<int>? KeepImageIds = null);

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
    DateTime CreatedAt,
    string PgType = "Co-living",
    int FloorCount = 0,
    int RoomCount = 0,
    int HallCount = 0,
    List<AmenityDto>? Amenities = null,
    bool HasCashfreeConfigured = false,
    string? HouseRules = null,
    double? Latitude = null,
    double? Longitude = null,
    string? CoverImageUrl = null,
    int ImageCount = 0,
    List<PropertyImageDto>? Images = null);
