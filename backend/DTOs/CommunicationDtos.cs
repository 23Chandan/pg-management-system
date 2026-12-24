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
    int? PropertyId,
    string PropertyName,
    int? GuestId,
    string GuestName,
    string GuestPhone,
    string GuestEmail,
    CommunicationType Type,
    CommunicationChannel Channel,
    string MessageBody,
    CommunicationStatus Status,
    DateTime SentAt,
    string? RecipientPhone = null,
    string? TemplateName = null,
    string? ErrorMessage = null);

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

public record SendTestWhatsAppRequest(
    [Required, MaxLength(30)] string Phone,
    [MaxLength(1800)] string? Message = null,
    string Mode = "auto",
    [MaxLength(100)] string TemplateName = "hello_world",
    [MaxLength(20)] string LanguageCode = "en_US");

public record TestWhatsAppResultDto(
    bool Success,
    bool Simulated,
    string NormalizedPhone,
    int? HttpStatusCode,
    string? ExternalId,
    bool UsedTemplateFallback,
    int? MetaErrorCode,
    string? ErrorMessage,
    string ModeUsed,
    string? WhatsappShareUrl = null,
    string Provider = "WaLink");

public record SendWhatsAppTemplateTestRequest(
    [Required, MaxLength(30)] string Phone,
    [MaxLength(100)] string? TemplateName = null,
    [MaxLength(20)] string? LanguageCode = null,
    [MaxLength(150)] string? GuestName = null,
    [MaxLength(150)] string? PropertyName = null,
    [MaxLength(100)] string? RoomOrBedNumber = null,
    [MaxLength(500)] string? ButtonUrlParameter = null,
    List<string>? BodyParameters = null);

public record WhatsAppTestNotificationResultDto(
    bool Success,
    bool Simulated,
    bool Warning,
    string NormalizedPhone,
    string TemplateName,
    string LanguageCode,
    int? HttpStatusCode,
    string? ExternalId,
    int? MetaErrorCode,
    string? ErrorMessage,
    string? MetaResponseBody = null);
