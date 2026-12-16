using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PgManagement.Api.Data;
using PgManagement.Api.Domain.Entities;
using PgManagement.Api.Domain.Enums;
using PgManagement.Api.DTOs;
using PgManagement.Api.Services;

namespace PgManagement.Api.Controllers;

[ApiController]
[Route("api/notifications")]
[Authorize(Roles = "SuperAdmin,PgOwner,PgManager")]
public class NotificationsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ITenantContext _tenantContext;
    private readonly IWhatsAppNotificationService _whatsAppNotificationService;
    private readonly IOptionsMonitor<WhatsAppOptions> _whatsAppOptions;

    public NotificationsController(
        AppDbContext db,
        ITenantContext tenantContext,
        IWhatsAppNotificationService whatsAppNotificationService,
        IOptionsMonitor<WhatsAppOptions> whatsAppOptions)
    {
        _db = db;
        _tenantContext = tenantContext;
        _whatsAppNotificationService = whatsAppNotificationService;
        _whatsAppOptions = whatsAppOptions;
    }

    [HttpPost("whatsapp/resend-welcome/{guestId:int}")]
    public async Task<ActionResult<WhatsAppTestNotificationResultDto>> ResendGuestWelcome(
        int guestId,
        CancellationToken cancellationToken)
    {
        var guest = await _db.Users
            .AsNoTracking()
            .Where(u => u.Id == guestId && u.Role == UserRole.Guest)
            .Include(u => u.ScopedProperty)
            .Include(u => u.GuestStays.Where(s => s.IsActive))
                .ThenInclude(s => s.Property)
            .Include(u => u.GuestStays.Where(s => s.IsActive))
                .ThenInclude(s => s.Bed)
                    .ThenInclude(b => b!.Unit)
            .FirstOrDefaultAsync(cancellationToken);

        if (guest is null)
        {
            return NotFound(new { message = "Guest not found in your scope." });
        }

        if (_tenantContext.IsSuperAdmin &&
            _tenantContext.EffectiveOwnerId.HasValue &&
            guest.ParentOwnerId != _tenantContext.EffectiveOwnerId.Value)
        {
            return Forbid();
        }
        if (_tenantContext.CurrentRole == UserRole.PgOwner && guest.ParentOwnerId != _tenantContext.CurrentUserId)
        {
            return Forbid();
        }
        if (_tenantContext.CurrentRole == UserRole.PgManager)
        {
            var allowedPropIds = _tenantContext.AssignedPropertyIds;
            var inScope = guest.ParentOwnerId == _tenantContext.EffectiveOwnerId &&
                ((guest.PropertyId.HasValue && allowedPropIds.Contains(guest.PropertyId.Value)) ||
                 guest.GuestStays.Any(s => allowedPropIds.Contains(s.PropertyId)));
            if (!inScope)
            {
                return Forbid();
            }
        }

        var activeStay = guest.GuestStays.FirstOrDefault(s => s.IsActive);
        var propertyName = activeStay?.Property?.Name ?? guest.ScopedProperty?.Name ?? "PG Management System";
        var propertyId = activeStay?.PropertyId ?? guest.PropertyId;
        var roomPart = activeStay?.Bed?.Unit?.Name?.Trim();
        var bedPart = activeStay?.Bed?.BedLabel?.Trim();
        var roomOrBed = !string.IsNullOrWhiteSpace(roomPart) && !string.IsNullOrWhiteSpace(bedPart)
            ? $"Room {roomPart} - Bed {bedPart}"
            : !string.IsNullOrWhiteSpace(roomPart)
                ? $"Room {roomPart}"
                : !string.IsNullOrWhiteSpace(bedPart)
                    ? $"Bed {bedPart}"
                    : null;

        var portalSlug = _whatsAppOptions.CurrentValue.WelcomeTemplateIncludePortalButton
            ? (activeStay is not null ? $"stay-{activeStay.Id}" : $"guest-{guest.Id}")
            : null;

        var delivery = await _whatsAppNotificationService.SendGuestWelcomeAsync(
            guest.Phone,
            guest.FullName,
            propertyName,
            roomOrBed,
            portalSlug,
            cancellationToken: cancellationToken);

        if (propertyId.HasValue && guest.ParentOwnerId.HasValue)
        {
            try
            {
                _db.CommunicationLogs.Add(new CommunicationLog
                {
                    PgOwnerId = guest.ParentOwnerId.Value,
                    PropertyId = propertyId.Value,
                    GuestId = guest.Id,
                    Type = CommunicationType.Welcome,
                    Channel = CommunicationChannel.WhatsApp,
                    MessageBody = $"Welcome {guest.FullName} to {propertyName} ({roomOrBed ?? "Assigned Room"})",
                    Status = delivery.Success ? CommunicationStatus.Sent : CommunicationStatus.Failed,
                    SentAt = DateTime.UtcNow
                });
                await _db.SaveChangesAsync(cancellationToken);
            }
            catch
            {
                // Non-blocking communication log write
            }
        }

        var opts = _whatsAppOptions.CurrentValue;
        return Ok(new WhatsAppTestNotificationResultDto(
            Success: delivery.Success,
            Simulated: delivery.Simulated,
            Warning: !delivery.Success,
            NormalizedPhone: delivery.NormalizedPhone ?? WhatsAppNotificationService.NormalizePhoneNumber(guest.Phone),
            TemplateName: string.IsNullOrWhiteSpace(opts.WelcomeTemplateName) ? "pg_guest_welcome_onboarding" : opts.WelcomeTemplateName,
            LanguageCode: string.IsNullOrWhiteSpace(opts.TemplateLanguage) ? "en" : opts.TemplateLanguage,
            HttpStatusCode: delivery.HttpStatusCode,
            ExternalId: delivery.ExternalId,
            MetaErrorCode: delivery.MetaErrorCode,
            ErrorMessage: delivery.ErrorMessage,
            MetaResponseBody: delivery.ResponseBody));
    }

    [HttpPost("whatsapp/test")]
    public async Task<ActionResult<WhatsAppTestNotificationResultDto>> TestWhatsApp(
        [FromBody] SendWhatsAppTemplateTestRequest request,
        CancellationToken cancellationToken)
    {
        var opts = _whatsAppOptions.CurrentValue;
        var defaultWelcomeTemplate = string.IsNullOrWhiteSpace(opts.WelcomeTemplateName)
            ? "pg_guest_welcome_onboarding"
            : opts.WelcomeTemplateName.Trim();
        var defaultLanguage = string.IsNullOrWhiteSpace(opts.TemplateLanguage)
            ? "en"
            : opts.TemplateLanguage.Trim();

        var templateName = string.IsNullOrWhiteSpace(request.TemplateName)
            ? defaultWelcomeTemplate
            : request.TemplateName.Trim();
        var languageCode = string.IsNullOrWhiteSpace(request.LanguageCode)
            ? defaultLanguage
            : request.LanguageCode.Trim();

        NotificationDeliveryResult delivery;
        if (request.BodyParameters is not null)
        {
            delivery = await _whatsAppNotificationService.SendTemplateMessageAsync(
                request.Phone,
                templateName,
                languageCode,
                request.BodyParameters,
                request.ButtonUrlParameter,
                cancellationToken);
        }
        else if (string.Equals(templateName, defaultWelcomeTemplate, StringComparison.OrdinalIgnoreCase) &&
                 string.Equals(languageCode, defaultLanguage, StringComparison.OrdinalIgnoreCase))
        {
            delivery = await _whatsAppNotificationService.SendGuestWelcomeNotificationAsync(
                request.Phone,
                string.IsNullOrWhiteSpace(request.GuestName) ? "Test Guest" : request.GuestName,
                string.IsNullOrWhiteSpace(request.PropertyName) ? "PG Management System" : request.PropertyName,
                request.RoomOrBedNumber,
                request.ButtonUrlParameter,
                cancellationToken);
        }
        else if (string.Equals(templateName, defaultWelcomeTemplate, StringComparison.OrdinalIgnoreCase))
        {
            var roomOrBed = string.IsNullOrWhiteSpace(request.RoomOrBedNumber)
                ? "Assigned Room"
                : request.RoomOrBedNumber;
            delivery = await _whatsAppNotificationService.SendTemplateMessageAsync(
                request.Phone,
                templateName,
                languageCode,
                new[]
                {
                    string.IsNullOrWhiteSpace(request.GuestName) ? "Test Guest" : request.GuestName,
                    string.IsNullOrWhiteSpace(request.PropertyName) ? "PG Management System" : request.PropertyName,
                    roomOrBed
                },
                request.ButtonUrlParameter,
                cancellationToken);
        }
        else
        {
            // Parameterless integration test templates like 3p_direct_integration_test_template / hello_world
            delivery = await _whatsAppNotificationService.SendTemplateMessageAsync(
                request.Phone,
                templateName,
                languageCode,
                bodyParameters: null,
                buttonUrlParameter: request.ButtonUrlParameter,
                cancellationToken: cancellationToken);
        }

        return Ok(new WhatsAppTestNotificationResultDto(
            Success: delivery.Success,
            Simulated: delivery.Simulated,
            Warning: !delivery.Success,
            NormalizedPhone: delivery.NormalizedPhone ?? WhatsAppNotificationService.NormalizePhoneNumber(request.Phone),
            TemplateName: templateName,
            LanguageCode: languageCode,
            HttpStatusCode: delivery.HttpStatusCode,
            ExternalId: delivery.ExternalId,
            MetaErrorCode: delivery.MetaErrorCode,
            ErrorMessage: delivery.ErrorMessage,
            MetaResponseBody: delivery.ResponseBody));
    }
}
