using System.ComponentModel.DataAnnotations;

namespace PgManagement.Api.DTOs;

public record CreateBillingRuleRequest(
    [Required] int PropertyId,
    int? RoomId,
    [Required] string RuleType, // "RentIncrease" | "LateFee"
    decimal? RentDeltaAmount = null,
    string? EffectiveMonth = null,
    string? LateFeeType = null, // "Fixed" | "PerDay"
    decimal? LateFeeAmount = null,
    int GraceDays = 2,
    decimal? MaxLateFeeCap = null,
    [MaxLength(500)] string? Note = null);

public record BillingRuleDto(
    int Id,
    int PropertyId,
    string PropertyName,
    int? RoomId,
    string? RoomLabel,
    string RuleType,
    decimal? RentDeltaAmount,
    string? EffectiveMonth,
    string? LateFeeType,
    decimal? LateFeeAmount,
    int GraceDays,
    decimal? MaxLateFeeCap,
    string? Note,
    bool IsActive,
    DateTime CreatedAtUtc,
    DateTime? LastNotifiedAtUtc);

public record NotifiedGuestShareDto(
    int GuestId,
    string Name,
    string Phone,
    string Room,
    string WhatsappShareUrl,
    bool SentViaApi,
    string? Error = null);

public record NotifyBillingRuleResponseDto(
    int RuleId,
    int TargetedCount,
    int SentViaApiCount,
    string Provider,
    DateTime? LastNotifiedAtUtc,
    List<NotifiedGuestShareDto> Guests);
