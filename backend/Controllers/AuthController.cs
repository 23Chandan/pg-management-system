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

    [HttpPost("guest-otp/request")]
    [AllowAnonymous]
    [EnableRateLimiting("AuthStrict")]
    public async Task<ActionResult<GuestOtpDispatchResultDto>> RequestGuestOtp([FromBody] GuestOtpRequestDto request)
    {
        if (!OnboardingSecurityHelper.TryNormalizeIndianMobile(request.Phone, out var normalizedPhone))
        {
            return BadRequest(new { message = "Enter a valid 10-digit Indian mobile number." });
        }

        var guest = await _db.Users
            .IgnoreQueryFilters()
            .Where(u => u.Role == UserRole.Guest && u.IsActive && u.Phone == normalizedPhone)
            .OrderByDescending(u => u.CreatedAt)
            .FirstOrDefaultAsync();

        if (guest is null)
        {
            return NotFound(new { message = "No active guest account found for this mobile number." });
        }

        var otp = OnboardingSecurityHelper.GenerateOtpCode();
        guest.OtpCodeHash = OnboardingSecurityHelper.HashOtp(otp, normalizedPhone);
        guest.OtpExpiresAtUtc = DateTime.UtcNow.AddMinutes(10);
        guest.OtpAttempts = 0;
        await _db.SaveChangesAsync();

        await _whatsAppService.SendTextMessageAsync(
            normalizedPhone,
            $"Your PGMS Guest Portal login OTP is {otp}. Valid for 10 minutes.",
            allowTemplateFallback: true);

        var masked = $"******{normalizedPhone[^4..]}";
        return Ok(new GuestOtpDispatchResultDto(
            Sent: true,
            MaskedPhone: masked,
            Message: $"OTP sent to WhatsApp {masked}.",
            DevOtpPreview: _env.IsDevelopment() ? otp : null));
    }

    [HttpPost("guest-otp/verify")]
    [AllowAnonymous]
    [EnableRateLimiting("AuthStrict")]
    public async Task<ActionResult<LoginResponse>> VerifyGuestOtp([FromBody] GuestOtpVerifyDto request)
    {
        if (!OnboardingSecurityHelper.TryNormalizeIndianMobile(request.Phone, out var normalizedPhone))
        {
            return BadRequest(new { message = "Enter a valid 10-digit Indian mobile number." });
        }

        var guest = await _db.Users
            .IgnoreQueryFilters()
            .Where(u => u.Role == UserRole.Guest && u.IsActive && u.Phone == normalizedPhone)
            .OrderByDescending(u => u.CreatedAt)
            .FirstOrDefaultAsync();

        if (guest is null || string.IsNullOrWhiteSpace(guest.OtpCodeHash) || !guest.OtpExpiresAtUtc.HasValue)
        {
            return Unauthorized(new { message = "Request an OTP first." });
        }

        if (guest.OtpExpiresAtUtc.Value < DateTime.UtcNow)
        {
            return Unauthorized(new { message = "OTP has expired. Please request a new OTP." });
        }

        if (guest.OtpAttempts >= 5)
        {
            return Unauthorized(new { message = "Too many invalid OTP attempts. Please request a new OTP." });
        }

        if (!OnboardingSecurityHelper.VerifyOtpHash(request.Otp, normalizedPhone, guest.OtpCodeHash))
        {
            guest.OtpAttempts += 1;
            await _db.SaveChangesAsync();
            return Unauthorized(new { message = "Invalid OTP code." });
        }

        guest.OtpCodeHash = null;
        guest.OtpExpiresAtUtc = null;
        guest.OtpAttempts = 0;
        guest.LastActivityAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        var (ownerId, propertyIds) = await ResolveUserScopeAsync(guest.Id, guest.Role, guest.ParentOwnerId, guest.PropertyId);
        var (token, expiresAt) = _jwtTokenService.GenerateToken(guest, ownerId, propertyIds);

        return Ok(new LoginResponse(
            Token: token,
            ExpiresAt: expiresAt,
            User: new AuthenticatedUserDto(
                Id: guest.Id,
                FullName: guest.FullName,
                Email: guest.Email ?? string.Empty,
                Phone: guest.Phone,
                Role: guest.Role,
                OwnerId: ownerId,
                PropertyIds: propertyIds,
                IsActive: guest.IsActive)));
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
}
