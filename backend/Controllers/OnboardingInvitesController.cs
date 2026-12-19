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
    private readonly IConfiguration _configuration;

    public OnboardingInvitesController(
        AppDbContext db,
        ITenantContext tenantContext,
        IGuestOnboardingService onboardingService,
        IConfiguration configuration)
    {
        _db = db;
        _tenantContext = tenantContext;
        _onboardingService = onboardingService;
        _configuration = configuration;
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
            .Include(i => i.Unit)
                .ThenInclude(u => u.Floor)
            .Include(i => i.Unit)
                .ThenInclude(u => u.Beds)
            .Include(i => i.Bed)
            .AsQueryable();

        await _onboardingService.ExpireOverdueHoldsAsync();

        if (propertyId.HasValue)
        {
            query = query.Where(i => i.PropertyId == propertyId.Value);
        }

        var list = await query
            .OrderByDescending(i => i.CreatedAt)
            .ToListAsync();

        var baseUrl = ResolveFrontendBaseUrl(frontendBaseUrl);
        return Ok(list.Select(i => GuestOnboardingService.ToInviteDto(i, baseUrl)).ToList());
    }

    private string ResolveFrontendBaseUrl(string? candidate)
    {
        if (!string.IsNullOrWhiteSpace(candidate))
        {
            return candidate.Trim().TrimEnd('/');
        }

        var configured = (_configuration["App:FrontendUrl"] ?? _configuration["FRONTEND_URL"] ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .FirstOrDefault();

        return !string.IsNullOrWhiteSpace(configured)
            ? configured.TrimEnd('/')
            : "http://localhost:3000";
    }

    [HttpPost("manual")]
    public async Task<ActionResult<ManualOnboardingResultDto>> OnboardManual([FromBody] ManualGuestOnboardingRequest request)
    {
        try
        {
            var result = await _onboardingService.OnboardManualAsync(
                request,
                request.FrontendBaseUrl ?? string.Empty);
            return Ok(result);
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            var code = ex.Message.Contains("not vacant", StringComparison.OrdinalIgnoreCase) ||
                       ex.Message.Contains("held", StringComparison.OrdinalIgnoreCase) ||
                       ex.Message.Contains("booking", StringComparison.OrdinalIgnoreCase)
                ? StatusCodes.Status409Conflict
                : StatusCodes.Status400BadRequest;
            return StatusCode(code, new { message = ex.Message });
        }
    }

    [HttpPost("invite")]
    public async Task<ActionResult<GuestOnboardingInviteDto>> CreateInvite([FromBody] CreateGuestOnboardingInviteRequest request)
    {
        try
        {
            var dto = await _onboardingService.CreateSelfOnboardingInviteAsync(
                request,
                request.FrontendBaseUrl ?? string.Empty,
                _tenantContext.CurrentUserId);
            return Ok(dto);
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            var code = ex.Message.Contains("not vacant", StringComparison.OrdinalIgnoreCase) ||
                       ex.Message.Contains("held", StringComparison.OrdinalIgnoreCase) ||
                       ex.Message.Contains("booking", StringComparison.OrdinalIgnoreCase)
                ? StatusCodes.Status409Conflict
                : StatusCodes.Status400BadRequest;
            return StatusCode(code, new { message = ex.Message });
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
                frontendBaseUrl ?? string.Empty);
            return Ok(dto);
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            var code = ex.Message.Contains("not vacant", StringComparison.OrdinalIgnoreCase) ||
                       ex.Message.Contains("held", StringComparison.OrdinalIgnoreCase) ||
                       ex.Message.Contains("booking", StringComparison.OrdinalIgnoreCase)
                ? StatusCodes.Status409Conflict
                : StatusCodes.Status400BadRequest;
            return StatusCode(code, new { message = ex.Message });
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
            var code = ex.Message.Contains("not vacant", StringComparison.OrdinalIgnoreCase) ||
                       ex.Message.Contains("held", StringComparison.OrdinalIgnoreCase) ||
                       ex.Message.Contains("booking", StringComparison.OrdinalIgnoreCase)
                ? StatusCodes.Status409Conflict
                : StatusCodes.Status400BadRequest;
            return StatusCode(code, new { message = ex.Message });
        }
    }
}
