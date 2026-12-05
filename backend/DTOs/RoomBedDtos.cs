using System.ComponentModel.DataAnnotations;
using PgManagement.Api.Domain.Enums;

namespace PgManagement.Api.DTOs;

public record CreateRoomRequest(
    [Required] int PropertyId,
    [Required, MaxLength(30)] string RoomNumber,
    int Floor,
    [Required, MaxLength(50)] string SharingType,
    [Range(0, 1000000)] decimal BaseRent,
    [Range(0, 5000000)] decimal? SecurityDeposit = null,
    bool IsAc = false,
    bool HasAttachedBathroom = false,
    List<string>? BedLabels = null,
    int? BedCount = null,
    int? OwnerId = null);

public record UpdateRoomRequest(
    [Required, MaxLength(30)] string RoomNumber,
    int Floor,
    [Required, MaxLength(50)] string SharingType,
    [Range(0, 1000000)] decimal BaseRent,
    [Range(0, 5000000)] decimal? SecurityDeposit = null,
    bool IsAc = false,
    bool HasAttachedBathroom = false);

public record CreateBedRequest(
    [Required] int RoomId,
    [Required, MaxLength(30)] string BedLabel,
    BedStatus Status = BedStatus.Available);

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
    BedOnboardingSummaryDto? ActiveInvite = null);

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
    List<BedMatrixDto> Beds);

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
