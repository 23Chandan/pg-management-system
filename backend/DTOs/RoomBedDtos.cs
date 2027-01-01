using System.ComponentModel.DataAnnotations;
using PgManagement.Api.Domain.Enums;

namespace PgManagement.Api.DTOs;

public record CreateRoomRequest(
    [Required] int PropertyId,
    [Required, MaxLength(30)] string RoomNumber,
    int Floor,
    string? SharingType = null,
    [Range(0.01, 1000000)] decimal BaseRent = 0m,
    [Range(0, 5000000)] decimal? SecurityDeposit = null,
    bool IsAc = false,
    bool HasAttachedBathroom = false,
    bool HasBalcony = false,
    UnitType Type = UnitType.Room,
    bool HasBeds = true,
    List<string>? BedLabels = null,
    int? BedCount = null,
    Dictionary<string, decimal>? BedRentOverrides = null,
    int? OwnerId = null,
    bool HasCommonBathroom = false,
    bool HasAcMeter = false,
    decimal LastAcMeterReading = 0m);

public record UpdateRoomRequest(
    [Required, MaxLength(30)] string RoomNumber,
    int Floor,
    string? SharingType = null,
    [Range(0.01, 1000000)] decimal BaseRent = 0m,
    [Range(0, 5000000)] decimal? SecurityDeposit = null,
    bool IsAc = false,
    bool HasAttachedBathroom = false,
    bool HasBalcony = false,
    UnitType Type = UnitType.Room,
    bool HasBeds = true,
    int? BedCount = null,
    Dictionary<string, decimal>? BedRentOverrides = null,
    bool HasCommonBathroom = false,
    bool? HasAcMeter = null,
    decimal? LastAcMeterReading = null);

public record CreateFloorRequest(
    int Level,
    [MaxLength(60)] string? Label = null);

public record UpdateFloorRequest(
    int Level,
    [Required, MaxLength(60)] string Label);

public record CopyFloorRequest(
    int TargetLevel,
    [MaxLength(60)] string? TargetLabel = null);

public record UpsertUnitRequest(
    [Required] UnitType Type,
    [Required, MaxLength(30)] string Name,
    bool HasBeds = true,
    [Range(0, 20)] int BedCount = 1,
    decimal? DefaultRent = null,
    Dictionary<string, decimal>? BedRentOverrides = null,
    bool IsAc = false,
    bool HasAttachedBathroom = false,
    bool HasBalcony = false,
    [Range(0, 5000000)] decimal? SecurityDeposit = null,
    bool HasCommonBathroom = false,
    bool HasAcMeter = false,
    decimal? LastAcMeterReading = null);

public record BulkCreateUnitsRequest(
    [Required] UnitType Type,
    [MaxLength(15)] string? Prefix,
    int StartNumber,
    int EndNumber,
    bool HasBeds = true,
    [Range(0, 20)] int BedCount = 1,
    decimal? DefaultRent = null,
    bool IsAc = false,
    bool HasAttachedBathroom = false,
    bool HasBalcony = false,
    [Range(0, 5000000)] decimal? SecurityDeposit = null,
    bool HasCommonBathroom = false,
    bool HasAcMeter = false);

public record DuplicateUnitRequest(
    [MaxLength(30)] string? NewName = null);

public record BedSetupDto(
    int Id,
    int UnitId,
    string BedLabel,
    decimal MonthlyRent,
    BedStatus Status,
    string? OccupantName = null);

public record UnitDto(
    int Id,
    int PropertyId,
    int FloorId,
    int FloorLevel,
    string FloorLabel,
    UnitType Type,
    string Name,
    bool HasBeds,
    int BedCount,
    string SharingLabel,
    decimal? MinRent,
    decimal? MaxRent,
    decimal? SecurityDeposit,
    bool IsAc,
    bool HasAttachedBathroom,
    bool HasBalcony,
    List<BedSetupDto> Beds,
    bool HasCommonBathroom = false,
    bool HasAcMeter = false,
    decimal LastAcMeterReading = 0m);

public record FloorDto(
    int Id,
    int PropertyId,
    int Level,
    string Label,
    int UnitCount,
    int TotalBeds,
    List<UnitDto> Units);

public record PropertyLayoutDto(
    PropertySummaryDto Property,
    List<FloorDto> Floors,
    int FloorCount,
    int UnitCount,
    int TotalBeds);

public record CreateBedRequest(
    [Required] int RoomId,
    [Required, MaxLength(30)] string BedLabel,
    [Range(0.01, 1000000)] decimal MonthlyRent = 0m,
    BedStatus Status = BedStatus.Vacant);

public record UpdateBedStatusRequest(
    [Required] BedStatus Status);

public record BedOccupantSummaryDto(
    int StayId,
    int GuestUserId,
    string GuestName,
    string GuestPhone,
    DateOnly CheckInDate,
    decimal AgreedMonthlyRent);

public record BedBookingSummaryDto(
    int BookingId,
    string GuestName,
    string GuestPhone,
    DateOnly ExpectedCheckInDate,
    decimal TokenAmount,
    AdvancePaymentStatus PaymentStatus,
    BookingStatus BookingStatus);

public record BedOnboardingSummaryDto(
    int InviteId,
    string GuestName,
    string WhatsAppNumber,
    DateOnly CheckInDate,
    string OnboardingToken);

public record BedMatrixDto(
    int Id,
    int PgOwnerId,
    int PropertyId,
    int RoomId,
    string BedLabel,
    BedStatus Status,
    BedOccupantSummaryDto? ActiveStay,
    BedBookingSummaryDto? ActiveBooking,
    BedOnboardingSummaryDto? ActiveInvite = null,
    decimal MonthlyRent = 0m);

public record RoomMatrixDto(
    int Id,
    int PgOwnerId,
    int PropertyId,
    string PropertyName,
    string RoomNumber,
    int Floor,
    string SharingType,
    decimal BaseRent,
    decimal? SecurityDeposit,
    bool IsAc,
    bool HasAttachedBathroom,
    int TotalBeds,
    int AvailableBeds,
    int ReservedBeds,
    int OccupiedBeds,
    int MaintenanceBeds,
    List<BedMatrixDto> Beds,
    UnitType UnitType = UnitType.Room,
    int FloorId = 0,
    string FloorLabel = "",
    bool HasBeds = true,
    bool HasBalcony = false,
    decimal? MinRent = null,
    decimal? MaxRent = null,
    bool HasCommonBathroom = false,
    bool HasAcMeter = false,
    decimal LastAcMeterReading = 0m);

public record OccupancySummaryDto(
    int TotalRooms,
    int TotalBeds,
    int AvailableBeds,
    int ReservedBeds,
    int OccupiedBeds,
    int MaintenanceBeds,
    decimal OccupancyRatePercent);

public record OccupancyMatrixResponse(
    OccupancySummaryDto Summary,
    List<RoomMatrixDto> Rooms);
