using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PgManagement.Api.Data;
using PgManagement.Api.Domain.Enums;
using PgManagement.Api.DTOs;
using PgManagement.Api.Services;

namespace PgManagement.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "SuperAdmin,PgOwner,PgManager")]
public class CommunicationsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ITenantContext _tenantContext;
    private readonly ICommunicationService _communicationService;

    public CommunicationsController(
        AppDbContext db,
        ITenantContext tenantContext,
        ICommunicationService communicationService)
    {
        _db = db;
        _tenantContext = tenantContext;
        _communicationService = communicationService;
    }

    [HttpGet]
    public async Task<ActionResult<List<CommunicationLogDto>>> GetLogs(
        [FromQuery] int? propertyId = null,
        [FromQuery] int? guestId = null,
        [FromQuery] CommunicationType? type = null,
        [FromQuery] CommunicationChannel? channel = null,
        [FromQuery] CommunicationStatus? status = null,
        [FromQuery] int limit = 100)
    {
        if (propertyId.HasValue &&
            _tenantContext.RestrictToAssignedProperties &&
            !_tenantContext.AssignedPropertyIds.Contains(propertyId.Value))
        {
            return Forbid();
        }

        var query = _db.CommunicationLogs
            .AsNoTracking()
            .Include(l => l.Property)
            .Include(l => l.Guest)
            .AsQueryable();

        if (propertyId.HasValue)
        {
            query = query.Where(l => l.PropertyId == propertyId.Value);
        }

        if (guestId.HasValue)
        {
            query = query.Where(l => l.GuestId == guestId.Value);
        }

        if (type.HasValue)
        {
            query = query.Where(l => l.Type == type.Value);
        }

        if (channel.HasValue)
        {
            query = query.Where(l => l.Channel == channel.Value);
        }

        if (status.HasValue)
        {
            query = query.Where(l => l.Status == status.Value);
        }

        var safeLimit = Math.Clamp(limit, 1, 500);
        var logs = await query
            .OrderByDescending(l => l.SentAt)
            .Take(safeLimit)
            .ToListAsync();

        var dtos = logs.Select(l => DomainMappers.ToCommunicationLogDto(
            l,
            l.Property.Name,
            l.Guest.FullName,
            l.Guest.Phone,
            l.Guest.Email)).ToList();

        return Ok(dtos);
    }

    [HttpPost("festival-broadcast")]
    public async Task<ActionResult<FestivalBroadcastResultDto>> SendFestivalBroadcast(
        [FromBody] FestivalBroadcastRequest request)
    {
        if (_tenantContext.IsSuperAdmin &&
            request.OwnerId.HasValue &&
            _tenantContext.EffectiveOwnerId.HasValue &&
            request.OwnerId.Value != _tenantContext.EffectiveOwnerId.Value)
        {
            return BadRequest(new { message = "Body ownerId does not match target ownerId header/query parameter." });
        }

        if (request.PropertyId.HasValue &&
            _tenantContext.RestrictToAssignedProperties &&
            !_tenantContext.AssignedPropertyIds.Contains(request.PropertyId.Value))
        {
            return Forbid();
        }

        var resolvedOwnerId = _tenantContext.IsSuperAdmin
            ? (request.OwnerId ?? _tenantContext.EffectiveOwnerId)
            : _tenantContext.EffectiveOwnerId;

        try
        {
            var result = await _communicationService.SendFestivalBroadcastAsync(request, resolvedOwnerId);
            return Ok(result);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("run-daily-jobs")]
    public async Task<ActionResult<DailyNotificationRunResultDto>> RunDailyJobs(
        [FromBody] RunDailyNotificationsRequest? request = null)
    {
        if (_tenantContext.IsSuperAdmin &&
            request?.OwnerId is not null &&
            _tenantContext.EffectiveOwnerId.HasValue &&
            request.OwnerId.Value != _tenantContext.EffectiveOwnerId.Value)
        {
            return BadRequest(new { message = "Body ownerId does not match target ownerId header/query parameter." });
        }

        if (request?.PropertyId is not null &&
            _tenantContext.RestrictToAssignedProperties &&
            !_tenantContext.AssignedPropertyIds.Contains(request.PropertyId.Value))
        {
            return Forbid();
        }

        var resolvedOwnerId = _tenantContext.IsSuperAdmin
            ? (request?.OwnerId ?? _tenantContext.EffectiveOwnerId)
            : _tenantContext.EffectiveOwnerId;

        var result = await _communicationService.RunDailyNotificationsAsync(
            request?.AsOfDate,
            resolvedOwnerId,
            request?.PropertyId,
            bypassTenantFilters: false);

        return Ok(result);
    }
}
