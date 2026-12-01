using System.ComponentModel.DataAnnotations;
using PgManagement.Api.Domain.Enums;

namespace PgManagement.Api.DTOs;

public record FestivalBroadcastRequest(
    [Required, MaxLength(100)] string FestivalName,
    [Required, MaxLength(1800)] string MessageBody,
    int? PropertyId = null,
    List<CommunicationChannel>? Channels = null,
    bool ActiveGuestsOnly = true,
    int? OwnerId = null);

public record RunDailyNotificationsRequest(
    DateOnly? AsOfDate = null,
    int? PropertyId = null,
    int? OwnerId = null);

public record CommunicationLogDto(
    int Id,
    int PgOwnerId,
    int PropertyId,
    string PropertyName,
    int GuestId,
    string GuestName,
    string GuestPhone,
    string GuestEmail,
    CommunicationType Type,
    CommunicationChannel Channel,
    string MessageBody,
    CommunicationStatus Status,
    DateTime SentAt);

public record FestivalBroadcastResultDto(
    string FestivalName,
    int TotalRecipients,
    int TotalDispatches,
    int SentCount,
    int FailedCount,
    List<CommunicationLogDto> Logs);

public record DailyNotificationRunResultDto(
    DateOnly AsOfDate,
    int TMinus3RemindersSent,
    int OverdueRemindersSent,
    int BirthdayWishesSent,
    int FailedCount);
