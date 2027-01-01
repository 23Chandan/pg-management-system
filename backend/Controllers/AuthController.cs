using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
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
    private readonly IWhatsAppService _whatsAppService;
    private readonly IWebHostEnvironment _env;

    public AuthController(
        AppDbContext db,
        IJwtTokenService jwtTokenService,
        ITenantContext tenantContext,
        IWhatsAppService whatsAppService,
        IWebHostEnvironment env)
    {
        _db = db;
        _jwtTokenService = jwtTokenService;
        _tenantContext = tenantContext;
        _whatsAppService = whatsAppService;
        _env = env;
    }

    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting("AuthStrict")]
    public async Task<ActionResult<LoginResponse>> Login([FromBody] LoginRequest request)
    {
        var rawIdentifier = request.Email.Trim();
        var normalizedEmail = rawIdentifier.ToLowerInvariant();

        var user = await _db.Users
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(u => u.Email != null && u.Email.ToLower() == normalizedEmail);

        if (user is null && !rawIdentifier.Contains('@'))
        {
            var digits = new string(rawIdentifier.Where(char.IsDigit).ToArray());
            var last10 = digits.Length > 10 ? digits[^10..] : digits;
            if (last10.Length == 10)
            {
                var candidates = await _db.Users
                    .IgnoreQueryFilters()
                    .Where(u => u.IsActive && u.Phone != null && u.Phone != "")
                    .ToListAsync();
                user = candidates.FirstOrDefault(u =>
                {
                    var uDigits = new string(u.Phone.Where(char.IsDigit).ToArray());
                    var uLast10 = uDigits.Length > 10 ? uDigits[^10..] : uDigits;
                    return uLast10 == last10;
                });
            }
        }

        if (user is null || !BCrypt.Net.BCrypt.Verify(request.Password, user.PasswordHash))
        {
            return Unauthorized(new { message = "Invalid email or password." });
        }

        if (!user.IsActive)
        {
            return Unauthorized(new { message = "User account is inactive." });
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
                Email: user.Email ?? string.Empty,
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
                Email: user.Email ?? string.Empty,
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

        if (user is null)
        {
            return NotFound(new { message = "User not found." });
        }

        var (dbOwnerId, propertyIds) = await ResolveUserScopeAsync(user.Id, user.Role, user.ParentOwnerId, user.PropertyId);
        var effectiveOwnerId = _tenantContext.IsSuperAdmin
            ? _tenantContext.EffectiveOwnerId
            : dbOwnerId;

        return Ok(new AuthenticatedUserDto(
            Id: user.Id,
            FullName: user.FullName,
            Email: user.Email ?? string.Empty,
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

    public record ChangePasswordRequest(string CurrentPassword, string NewPassword);

    [HttpPost("change-password")]
    [Authorize]
    public async Task<ActionResult> ChangePassword([FromBody] ChangePasswordRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.CurrentPassword) || string.IsNullOrWhiteSpace(request.NewPassword))
        {
            return BadRequest(new { message = "Current password and new password are required." });
        }

        if (request.NewPassword.Trim().Length < 6)
        {
            return BadRequest(new { message = "New password must be at least 6 characters." });
        }

        var userId = ResolveCurrentUserId();
        if (!userId.HasValue)
        {
            return Unauthorized(new { message = "Invalid user context." });
        }

        var user = await _db.Users
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(u => u.Id == userId.Value && u.IsActive);

        if (user is null)
        {
            return Unauthorized(new { message = "User account not found or inactive." });
        }

        if (!BCrypt.Net.BCrypt.Verify(request.CurrentPassword, user.PasswordHash))
        {
            return BadRequest(new { message = "Current password is incorrect." });
        }

        user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.NewPassword.Trim());
        user.LastActivityAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        return Ok(new { message = "Password updated successfully." });
    }

    public record RegisterOwnerRequest(string FullName, string Email, string Phone, string Password);

    [HttpPost("register-owner")]
    [AllowAnonymous]
    [EnableRateLimiting("AuthStrict")]
    public async Task<ActionResult<LoginResponse>> RegisterOwner([FromBody] RegisterOwnerRequest request)
    {
        var fullName = (request.FullName ?? string.Empty).Trim();
        var email = (request.Email ?? string.Empty).Trim().ToLowerInvariant();
        var rawPhone = (request.Phone ?? string.Empty).Trim();
        var password = (request.Password ?? string.Empty).Trim();

        if (string.IsNullOrWhiteSpace(fullName) || string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(rawPhone) || password.Length < 6)
        {
            return BadRequest(new { message = "Full name, valid email, 10-digit phone, and password (min 6 chars) are required." });
        }

        if (!System.Text.RegularExpressions.Regex.IsMatch(email, @"^[^\s@]+@[^\s@]+\.[^\s@]{2,}$"))
        {
            return BadRequest(new { message = "Please enter a valid email address with a domain (e.g., name@example.com)." });
        }

        var digits = new string(rawPhone.Where(char.IsDigit).ToArray());
        var last10 = digits.Length > 10 ? digits[^10..] : digits;
        if (last10.Length != 10)
        {
            return BadRequest(new { message = "Please enter a valid 10-digit mobile number." });
        }

        var normalizedPhone = $"+91{last10}";
        var emailExists = await _db.Users.IgnoreQueryFilters().AnyAsync(u => u.Email != null && u.Email.ToLower() == email);
        if (emailExists)
        {
            return Conflict(new { message = "An account with this email already exists." });
        }

        var owner = new PgManagement.Api.Domain.Entities.User
        {
            FullName = fullName,
            Email = email,
            Phone = normalizedPhone,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(password),
            Role = UserRole.PgOwner,
            IsActive = true,
            CreatedAt = DateTime.UtcNow,
            LastActivityAtUtc = DateTime.UtcNow
        };

        _db.Users.Add(owner);
        await _db.SaveChangesAsync();

        var (ownerId, propertyIds) = await ResolveUserScopeAsync(owner.Id, owner.Role, null, null);
        var (token, expiresAt) = _jwtTokenService.GenerateToken(owner, ownerId, propertyIds);

        return Ok(new LoginResponse(
            Token: token,
            ExpiresAt: expiresAt,
            User: new AuthenticatedUserDto(
                Id: owner.Id,
                FullName: owner.FullName,
                Email: owner.Email ?? string.Empty,
                Phone: owner.Phone,
                Role: owner.Role,
                OwnerId: ownerId,
                PropertyIds: propertyIds,
                IsActive: owner.IsActive)));
    }

    public record ForgotPasswordRequest(string Email, string Phone, string NewPassword);

    [HttpPost("forgot-password")]
    [AllowAnonymous]
    [EnableRateLimiting("AuthStrict")]
    public async Task<ActionResult> ForgotPassword([FromBody] ForgotPasswordRequest request)
    {
        var email = (request.Email ?? string.Empty).Trim().ToLowerInvariant();
        var rawPhone = (request.Phone ?? string.Empty).Trim();
        var newPassword = (request.NewPassword ?? string.Empty).Trim();

        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(rawPhone) || newPassword.Length < 6)
        {
            return BadRequest(new { message = "Registered email, registered mobile number, and new password (min 6 chars) are required." });
        }

        var digits = new string(rawPhone.Where(char.IsDigit).ToArray());
        var last10 = digits.Length > 10 ? digits[^10..] : digits;
        if (last10.Length != 10)
        {
            return BadRequest(new { message = "Please enter a valid 10-digit mobile number." });
        }

        var user = await _db.Users
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(u => u.IsActive && u.Email != null && u.Email.ToLower() == email);

        if (user is null)
        {
            return BadRequest(new { message = "No active account matched that email and phone number." });
        }

        var userDigits = new string((user.Phone ?? string.Empty).Where(char.IsDigit).ToArray());
        var userLast10 = userDigits.Length > 10 ? userDigits[^10..] : userDigits;
        if (userLast10 != last10)
        {
            return BadRequest(new { message = "No active account matched that email and phone number." });
        }

        user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(newPassword);
        user.TokenVersion += 1;
        user.LastActivityAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        return Ok(new { message = "Password reset successfully. Please sign in with your new password." });
    }
}
