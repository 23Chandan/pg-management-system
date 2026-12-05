using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PgManagement.Api.Data;
using PgManagement.Api.DTOs;
using PgManagement.Api.Services;

namespace PgManagement.Api.Controllers;

[ApiController]
[Route("api/onboarding-invites")]
[Authorize(Roles = "SuperAdmin,PgOwner,PgManager")]
public class OnboardingInvitesController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ITenantContext _tenantContext;
    private readonly IGuestOnboardingService _onboardingService;

    public OnboardingInvitesController(
        AppDbContext db,
        ITenantContext tenantContext,
        IGuestOnboardingService onboardingService)
    {
        _db = db;
        _tenantContext = tenantContext;
        _onboardingService = onboardingService;
    }

    [HttpGet]
    public async Task<ActionResult<List<GuestOnboardingInviteDto>>> GetInvites(
        [FromQuery] int? propertyId = null,
        [FromQuery] string? frontendBaseUrl = null)
    {
        if (propertyId.HasValue &&
            _tenantContext.RestrictToAssignedProperties &&
            !_tenantContext.AssignedPropertyIds.Contains(propertyId.Value))
        {
            return Forbid();
        }

        var query = _db.GuestOnboardingInvites
            .AsNoTracking()
            .Include(i => i.Property)
            .Include(i => i.Room)
            .Include(i => i.Bed)
            .AsQueryable();

        if (propertyId.HasValue)
        {
            query = query.Where(i => i.PropertyId == propertyId.Value);
        }

        var list = await query
            .OrderByDescending(i => i.CreatedAt)
            .ToListAsync();

        var baseUrl = string.IsNullOrWhiteSpace(frontendBaseUrl) ? "http://localhost:3000" : frontendBaseUrl;
        return Ok(list.Select(i => GuestOnboardingService.ToInviteDto(i, baseUrl)).ToList());
    }

    [HttpPost("manual")]
    public async Task<ActionResult<ManualOnboardingResultDto>> OnboardManual([FromBody] ManualGuestOnboardingRequest request)
    {
        try
        {
            var result = await _onboardingService.OnboardManualAsync(
                request,
                request.FrontendBaseUrl ?? "http://localhost:3000");
            return Ok(result);
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("invite")]
    public async Task<ActionResult<GuestOnboardingInviteDto>> CreateInvite([FromBody] CreateGuestOnboardingInviteRequest request)
    {
        try
        {
            var dto = await _onboardingService.CreateSelfOnboardingInviteAsync(
                request,
                request.FrontendBaseUrl ?? "http://localhost:3000",
                _tenantContext.CurrentUserId);
            return Ok(dto);
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("{id:int}/resend")]
    public async Task<ActionResult<GuestOnboardingInviteDto>> ResendInvite(
        int id,
        [FromQuery] string? frontendBaseUrl = null)
    {
        try
        {
            var dto = await _onboardingService.ResendInviteWhatsAppAsync(
                id,
                frontendBaseUrl ?? "http://localhost:3000");
            return Ok(dto);
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("{id:int}/cancel")]
    public async Task<ActionResult<GuestOnboardingInviteDto>> CancelInvite(int id)
    {
        try
        {
            var dto = await _onboardingService.CancelInviteAsync(id);
            return Ok(dto);
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }
}
