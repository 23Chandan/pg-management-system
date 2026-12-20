using System.ComponentModel.DataAnnotations;
using PgManagement.Api.Domain.Enums;

namespace PgManagement.Api.DTOs;

public record CreateAdvanceBookingRequest(
    [Required] int BedId,
    [Required, MaxLength(150)] string GuestName,
    [Required, MaxLength(20)] string GuestPhone,
    [Required] DateOnly ExpectedCheckInDate,
    [Range(1, 1000000, ErrorMessage = "Reservation / Security Deposit (INR) must be greater than 0.")] decimal TokenAmount,
    AdvancePaymentStatus PaymentStatus = AdvancePaymentStatus.Pending,
    int? PropertyId = null,
    int? OwnerId = null,
    OnboardingPaymentMode PaymentMode = OnboardingPaymentMode.Cash,
    bool CashReceived = false,
    [EmailAddress, MaxLength(200)] string? GuestEmail = null,
    [MaxLength(500)] string? ReturnUrl = null,
    [MaxLength(32)] string? PaymentMethod = null,
    [MaxLength(500)] string? Notes = null,
    [MaxLength(120)] string? UtrReference = null);

public record UpdateBookingPaymentRequest(
    [Required] AdvancePaymentStatus PaymentStatus,
    BookingStatus? BookingStatus = null);

public record CancelBookingRequest(
    AdvancePaymentStatus? PaymentStatus = null);

public record AdvanceBookingDto(
    int Id,
    int PgOwnerId,
    int PropertyId,
    string PropertyName,
    int RoomId,
    string RoomNumber,
    int BedId,
    string BedLabel,
    BedStatus BedStatus,
    string GuestName,
    string GuestPhone,
    DateOnly ExpectedCheckInDate,
    decimal TokenAmount,
    AdvancePaymentStatus PaymentStatus,
    BookingStatus BookingStatus,
    DateTime CreatedAt,
    OnboardingPaymentMode PaymentMode = OnboardingPaymentMode.Cash,
    OnboardingPaymentDto? Payment = null,
    string PaymentMethod = "Cash",
    string VerificationStatus = "Pending",
    string? Notes = null);
