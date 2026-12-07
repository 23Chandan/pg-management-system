using System.Security.Claims;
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
public class AuthController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IJwtTokenService _jwtTokenService;
    private readonly ITenantContext _tenantContext;

    public AuthController(
        AppDbContext db,
        IJwtTokenService jwtTokenService,
        ITenantContext tenantContext)
    {
        _db = db;
        _jwtTokenService = jwtTokenService;
        _tenantContext = tenantContext;
    }

    [HttpPost("login")]
    [AllowAnonymous]
    public async Task<ActionResult<LoginResponse>> Login([FromBody] LoginRequest request)
    {
        var normalizedEmail = request.Email.Trim().ToLowerInvariant();

        var user = await _db.Users
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(u => u.Email.ToLower() == normalizedEmail);

        if (user is null || !BCrypt.Net.BCrypt.Verify(request.Password, user.PasswordHash))
        {
            return Unauthorized(new { message = "Invalid email or password." });
        }

        if (!user.IsActive)
        {
            return Unauthorized(new { message = "Invalid email or password." });
        }

        user.LastActivityAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        var (ownerId, propertyIds) = await ResolveUserScopeAsync(user.Id, user.Role, user.ParentOwnerId, user.PropertyId);

        var (token, expiresAt) = _jwtTokenService.GenerateToken(user, ownerId, propertyIds);

        return Ok(new LoginResponse(
            Token: token,
            ExpiresAt: expiresAt,
            User: new AuthenticatedUserDto(
                Id: user.Id,
                FullName: user.FullName,
                Email: user.Email,
                Phone: user.Phone,
                Role: user.Role,
                OwnerId: ownerId,
                PropertyIds: propertyIds,
                IsActive: user.IsActive)));
    }

    [HttpPost("logout")]
    [Authorize]
    public async Task<IActionResult> Logout()
    {
        var userId = ResolveCurrentUserId();
        if (!userId.HasValue)
        {
            return Unauthorized(new { message = "Invalid user context." });
        }

        var user = await _db.Users
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(u => u.Id == userId.Value);

        if (user is not null)
        {
            user.TokenVersion += 1;
            user.LastActivityAtUtc = DateTime.UtcNow;
            await _db.SaveChangesAsync();
        }

        return Ok(new { message = "Logged out successfully." });
    }

    [HttpPost("refresh")]
    [Authorize]
    public async Task<ActionResult<LoginResponse>> Refresh()
    {
        var userId = ResolveCurrentUserId();
        var tvRaw = User.FindFirstValue("tv");

        if (!userId.HasValue || !int.TryParse(tvRaw, out var tokenVersion))
        {
            return Unauthorized(new { message = "Session has been logged out or revoked." });
        }

        var user = await _db.Users
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(u => u.Id == userId.Value);

        if (user is null || !user.IsActive || user.TokenVersion != tokenVersion)
        {
            return Unauthorized(new { message = "Session has been logged out or revoked." });
        }

        user.LastActivityAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        var (dbOwnerId, propertyIds) = await ResolveUserScopeAsync(user.Id, user.Role, user.ParentOwnerId, user.PropertyId);
        var effectiveOwnerId = user.Role == UserRole.SuperAdmin
            ? _tenantContext.EffectiveOwnerId
            : dbOwnerId;

        var (token, expiresAt) = _jwtTokenService.GenerateToken(user, effectiveOwnerId, propertyIds);

        return Ok(new LoginResponse(
            Token: token,
            ExpiresAt: expiresAt,
            User: new AuthenticatedUserDto(
                Id: user.Id,
                FullName: user.FullName,
                Email: user.Email,
                Phone: user.Phone,
                Role: user.Role,
                OwnerId: effectiveOwnerId,
                PropertyIds: propertyIds,
                IsActive: user.IsActive)));
    }

    private int? ResolveCurrentUserId()
    {
        if (_tenantContext.CurrentUserId.HasValue)
        {
            return _tenantContext.CurrentUserId.Value;
        }

        var raw = User.FindFirstValue("UserId") ?? User.FindFirstValue(ClaimTypes.NameIdentifier);
        return int.TryParse(raw, out var parsed) ? parsed : null;
    }

    [HttpGet("me")]
    [Authorize]
    public async Task<ActionResult<AuthenticatedUserDto>> Me()
    {
        if (!_tenantContext.CurrentUserId.HasValue)
        {
            return Unauthorized(new { message = "Invalid user context." });
        }

        var user = await _db.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == _tenantContext.CurrentUserId.Value);

        if (user is null || !user.IsActive)
        {
            return Unauthorized(new { message = "Session has been logged out or revoked." });
        }

        var (dbOwnerId, propertyIds) = await ResolveUserScopeAsync(user.Id, user.Role, user.ParentOwnerId, user.PropertyId);
        var effectiveOwnerId = _tenantContext.IsSuperAdmin
            ? _tenantContext.EffectiveOwnerId
            : dbOwnerId;

        return Ok(new AuthenticatedUserDto(
            Id: user.Id,
            FullName: user.FullName,
            Email: user.Email,
            Phone: user.Phone,
            Role: user.Role,
            OwnerId: effectiveOwnerId,
            PropertyIds: propertyIds,
            IsActive: user.IsActive));
    }

    private async Task<(int? OwnerId, List<int> PropertyIds)> ResolveUserScopeAsync(
        int userId,
        UserRole role,
        int? parentOwnerId,
        int? guestPropertyId)
    {
        switch (role)
        {
            case UserRole.SuperAdmin:
                return (null, new List<int>());

            case UserRole.PgOwner:
            {
                var ownedPropertyIds = await _db.PgProperties
                    .IgnoreQueryFilters()
                    .Where(p => p.OwnerId == userId)
                    .Select(p => p.Id)
                    .ToListAsync();
                return (userId, ownedPropertyIds);
            }

            case UserRole.PgManager:
            {
                var assignedPropertyIds = await _db.ManagerAssignments
                    .IgnoreQueryFilters()
                    .Where(ma => ma.ManagerId == userId)
                    .Select(ma => ma.PropertyId)
                    .Distinct()
                    .ToListAsync();
                return (parentOwnerId, assignedPropertyIds);
            }

            case UserRole.Guest:
            {
                var stayPropertyIds = await _db.GuestStays
                    .IgnoreQueryFilters()
                    .Where(s => s.GuestUserId == userId && s.IsActive)
                    .Select(s => s.PropertyId)
                    .ToListAsync();

                if (guestPropertyId.HasValue && !stayPropertyIds.Contains(guestPropertyId.Value))
                {
                    stayPropertyIds.Add(guestPropertyId.Value);
                }

                return (parentOwnerId, stayPropertyIds.Distinct().ToList());
            }

            default:
                return (parentOwnerId, new List<int>());
        }
    }
}
