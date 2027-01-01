using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PgManagement.Api.Data;
using PgManagement.Api.Domain.Entities;
using PgManagement.Api.Domain.Enums;
using PgManagement.Api.DTOs;
using PgManagement.Api.Services;

namespace PgManagement.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class UsersController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ITenantContext _tenantContext;
    private readonly IOnboardingPaymentService _paymentService;
    private readonly IWhatsAppNotificationService _whatsAppNotificationService;
    private readonly ILogger<UsersController> _logger;

    public UsersController(
        AppDbContext db,
        ITenantContext tenantContext,
        IOnboardingPaymentService paymentService,
        IWhatsAppNotificationService whatsAppNotificationService,
        ILogger<UsersController> logger)
    {
        _db = db;
        _tenantContext = tenantContext;
        _paymentService = paymentService;
        _whatsAppNotificationService = whatsAppNotificationService;
        _logger = logger;
    }

    [HttpGet]
    [Authorize(Roles = "SuperAdmin,PgOwner,PgManager")]
    public async Task<ActionResult<List<UserResponse>>> GetUsers(
        [FromQuery] UserRole? role = null,
        [FromQuery] int? propertyId = null)
    {
        var query = _db.Users
            .AsNoTracking()
            .Include(u => u.ManagerAssignments)
            .AsQueryable();

        if (_tenantContext.IsSuperAdmin)
        {
            if (_tenantContext.EffectiveOwnerId.HasValue)
            {
                var ownerId = _tenantContext.EffectiveOwnerId.Value;
                query = query.Where(u => u.Id == ownerId || u.ParentOwnerId == ownerId);
            }
        }
        else if (_tenantContext.CurrentRole == UserRole.PgOwner)
        {
            var ownerId = _tenantContext.CurrentUserId!.Value;
            query = query.Where(u => u.ParentOwnerId == ownerId);
        }
        else if (_tenantContext.CurrentRole == UserRole.PgManager)
        {
            if (role.HasValue && role.Value != UserRole.Guest)
            {
                return Forbid();
            }

            var ownerId = _tenantContext.EffectiveOwnerId;
            var allowedPropIds = _tenantContext.AssignedPropertyIds;

            query = query.Where(u =>
                u.Role == UserRole.Guest &&
                u.ParentOwnerId == ownerId &&
                ((u.PropertyId.HasValue && allowedPropIds.Contains(u.PropertyId.Value)) ||
                 u.GuestStays.Any(s => allowedPropIds.Contains(s.PropertyId))));
        }

        if (role.HasValue)
        {
            query = query.Where(u => u.Role == role.Value);
        }

        if (propertyId.HasValue)
        {
            if (_tenantContext.RestrictToAssignedProperties &&
                !_tenantContext.AssignedPropertyIds.Contains(propertyId.Value))
            {
                return Forbid();
            }

            query = query.Where(u =>
                u.PropertyId == propertyId.Value ||
                u.ManagerAssignments.Any(ma => ma.PropertyId == propertyId.Value) ||
                u.GuestStays.Any(s => s.PropertyId == propertyId.Value));
        }

        var users = await query
            .OrderByDescending(u => u.CreatedAt)
            .Select(u => MapToResponse(u))
            .ToListAsync();

        return Ok(users);
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<UserResponse>> GetUser(int id)
    {
        var user = await _db.Users
            .AsNoTracking()
            .Include(u => u.ManagerAssignments)
            .Include(u => u.GuestStays)
            .FirstOrDefaultAsync(u => u.Id == id);

        if (user is null)
        {
            return NotFound(new { message = "User not found." });
        }

        if (!CanAccessUser(user))
        {
            return Forbid();
        }

        return Ok(MapToResponse(user));
    }

    [HttpPost]
    [Authorize(Roles = "SuperAdmin,PgOwner,PgManager")]
    public async Task<ActionResult<UserResponse>> CreateUser([FromBody] CreateUserRequest request)
    {
        var normalizedEmail = request.Email.Trim().ToLowerInvariant();
        if (!System.Text.RegularExpressions.Regex.IsMatch(normalizedEmail, @"^[^\s@]+@[^\s@]+\.[^\s@]{2,}$"))
        {
            return BadRequest(new { message = "Please enter a valid email address with a valid domain (e.g., name@example.com)." });
        }

        var emailExists = await _db.Users.AnyAsync(u => u.Email.ToLower() == normalizedEmail);
        if (emailExists)
        {
            return Conflict(new { message = "A user with this email already exists." });
        }

        var callerRole = _tenantContext.CurrentRole;

        switch (request.Role)
        {
            case UserRole.SuperAdmin:
                return StatusCode(StatusCodes.Status403Forbidden,
                    new { message = "Creating SuperAdmin accounts is not permitted via this endpoint." });

            case UserRole.PgOwner:
                if (callerRole != UserRole.SuperAdmin)
                {
                    return Forbid();
                }
                return await CreatePgOwnerAsync(request, normalizedEmail);

            case UserRole.PgManager:
                if (callerRole != UserRole.PgOwner && callerRole != UserRole.SuperAdmin)
                {
                    return Forbid();
                }
                return await CreatePgManagerAsync(request, normalizedEmail);

            case UserRole.Guest:
                return await CreateGuestAsync(request, normalizedEmail);

            default:
                return BadRequest(new { message = "Unsupported user role." });
        }
    }

    [HttpPut("{id:int}/properties")]
    [Authorize(Roles = "SuperAdmin,PgOwner")]
    public async Task<ActionResult<UserResponse>> AssignManagerProperties(
        int id,
        [FromBody] AssignManagerPropertiesRequest request)
    {
        var manager = await _db.Users
            .Include(u => u.ManagerAssignments)
            .FirstOrDefaultAsync(u => u.Id == id);

        if (manager is null)
        {
            return NotFound(new { message = "Manager not found." });
        }

        if (manager.Role != UserRole.PgManager)
        {
            return BadRequest(new { message = "Properties can only be assigned to users with the PgManager role." });
        }

        if (!_tenantContext.IsSuperAdmin && manager.ParentOwnerId != _tenantContext.CurrentUserId)
        {
            return Forbid();
        }

        if (_tenantContext.IsSuperAdmin &&
            _tenantContext.EffectiveOwnerId.HasValue &&
            manager.ParentOwnerId != _tenantContext.EffectiveOwnerId.Value)
        {
            return Forbid();
        }

        var ownerId = manager.ParentOwnerId ?? throw new InvalidOperationException("PgManager has no ParentOwnerId.");
        var requestedPropertyIds = request.PropertyIds.Distinct().ToList();

        var validPropertyIds = await _db.PgProperties
            .IgnoreQueryFilters()
            .Where(p => p.OwnerId == ownerId && requestedPropertyIds.Contains(p.Id))
            .Select(p => p.Id)
            .ToListAsync();

        if (validPropertyIds.Count != requestedPropertyIds.Count)
        {
            return BadRequest(new { message = "One or more PropertyIds do not exist or do not belong to the manager's owner." });
        }

        _db.ManagerAssignments.RemoveRange(manager.ManagerAssignments);

        foreach (var propId in requestedPropertyIds)
        {
            _db.ManagerAssignments.Add(new ManagerAssignment
            {
                PgOwnerId = ownerId,
                ManagerId = manager.Id,
                PropertyId = propId,
                AssignedAt = DateTime.UtcNow
            });
        }

        await _db.SaveChangesAsync();

        var updated = await _db.Users
            .AsNoTracking()
            .Include(u => u.ManagerAssignments)
            .FirstAsync(u => u.Id == manager.Id);

        return Ok(MapToResponse(updated));
    }

    [HttpPatch("{id:int}/status")]
    [Authorize(Roles = "SuperAdmin,PgOwner")]
    public async Task<ActionResult<UserResponse>> UpdateUserStatus(
        int id,
        [FromBody] UpdateUserStatusRequest request)
    {
        if (id == _tenantContext.CurrentUserId && !request.IsActive)
        {
            return BadRequest(new { message = "You cannot deactivate your own account." });
        }

        var user = await _db.Users
            .Include(u => u.ManagerAssignments)
            .FirstOrDefaultAsync(u => u.Id == id);

        if (user is null)
        {
            return NotFound(new { message = "User not found." });
        }

        if (!_tenantContext.IsSuperAdmin && user.ParentOwnerId != _tenantContext.CurrentUserId)
        {
            return Forbid();
        }

        user.IsActive = request.IsActive;
        if (!request.IsActive)
        {
            user.TokenVersion += 1;
        }
        await _db.SaveChangesAsync();

        return Ok(MapToResponse(user));
    }

    private async Task<ActionResult<UserResponse>> CreatePgOwnerAsync(CreateUserRequest request, string normalizedEmail)
    {
        var user = new User
        {
            FullName = request.FullName.Trim(),
            Email = normalizedEmail,
            Phone = request.Phone.Trim(),
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.Password),
            Role = UserRole.PgOwner,
            ParentOwnerId = null,
            PropertyId = null,
            DateOfBirth = request.DateOfBirth,
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };

        _db.Users.Add(user);
        await _db.SaveChangesAsync();

        return CreatedAtAction(nameof(GetUser), new { id = user.Id }, MapToResponse(user));
    }

    private async Task<ActionResult<UserResponse>> CreatePgManagerAsync(CreateUserRequest request, string normalizedEmail)
    {
        var ownerId = ResolveTargetOwnerId(request.OwnerId);
        if (!ownerId.HasValue)
        {
            return BadRequest(new { message = "Target ownerId is required when SuperAdmin creates a PgManager." });
        }

        var ownerExists = await _db.Users.AnyAsync(u => u.Id == ownerId.Value && u.Role == UserRole.PgOwner);
        if (!ownerExists)
        {
            return BadRequest(new { message = "Specified PgOwner does not exist." });
        }

        var propertyIds = (request.PropertyIds ?? new List<int>()).Distinct().ToList();
        if (request.PropertyId.HasValue && !propertyIds.Contains(request.PropertyId.Value))
        {
            propertyIds.Add(request.PropertyId.Value);
        }

        if (propertyIds.Count > 0)
        {
            var validCount = await _db.PgProperties
                .IgnoreQueryFilters()
                .CountAsync(p => p.OwnerId == ownerId.Value && propertyIds.Contains(p.Id));

            if (validCount != propertyIds.Count)
            {
                return BadRequest(new { message = "One or more assigned PropertyIds do not belong to the target owner." });
            }
        }

        await using var transaction = await _db.Database.BeginTransactionAsync();

        var manager = new User
        {
            FullName = request.FullName.Trim(),
            Email = normalizedEmail,
            Phone = request.Phone.Trim(),
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.Password),
            Role = UserRole.PgManager,
            ParentOwnerId = ownerId.Value,
            PropertyId = null,
            DateOfBirth = request.DateOfBirth,
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };

        _db.Users.Add(manager);
        await _db.SaveChangesAsync();

        foreach (var propId in propertyIds)
        {
            _db.ManagerAssignments.Add(new ManagerAssignment
            {
                PgOwnerId = ownerId.Value,
                ManagerId = manager.Id,
                PropertyId = propId,
                AssignedAt = DateTime.UtcNow
            });
        }

        await _db.SaveChangesAsync();
        await transaction.CommitAsync();

        var created = await _db.Users
            .AsNoTracking()
            .Include(u => u.ManagerAssignments)
            .FirstAsync(u => u.Id == manager.Id);

        return CreatedAtAction(nameof(GetUser), new { id = created.Id }, MapToResponse(created));
    }

    private async Task<ActionResult<UserResponse>> CreateGuestAsync(CreateUserRequest request, string normalizedEmail)
    {
        var ownerId = ResolveTargetOwnerId(request.OwnerId);
        if (!ownerId.HasValue)
        {
            return BadRequest(new { message = "Target ownerId is required when creating a Guest." });
        }

        var ownerExists = await _db.Users.AnyAsync(u => u.Id == ownerId.Value && u.Role == UserRole.PgOwner);
        if (!ownerExists)
        {
            return BadRequest(new { message = "Specified PgOwner does not exist." });
        }

        int? scopedPropertyId = request.PropertyId;

        if (_tenantContext.CurrentRole == UserRole.PgManager)
        {
            if (!scopedPropertyId.HasValue)
            {
                if (_tenantContext.AssignedPropertyIds.Count == 1)
                {
                    scopedPropertyId = _tenantContext.AssignedPropertyIds[0];
                }
                else
                {
                    return BadRequest(new { message = "PropertyId is required when a PgManager creates a Guest." });
                }
            }

            if (!_tenantContext.AssignedPropertyIds.Contains(scopedPropertyId.Value))
            {
                return Forbid();
            }
        }

        PgProperty? scopedProperty = null;
        if (scopedPropertyId.HasValue)
        {
            scopedProperty = await _db.PgProperties
                .IgnoreQueryFilters()
                .FirstOrDefaultAsync(p => p.Id == scopedPropertyId.Value && p.OwnerId == ownerId.Value);

            if (scopedProperty is null)
            {
                return BadRequest(new { message = "Specified PropertyId does not exist or does not belong to the target owner." });
            }
        }

        var registrationAmount = request.RegistrationPaymentAmount ?? 0m;
        var shouldCreatePayment = request.PaymentMode == OnboardingPaymentMode.Online ||
                                  registrationAmount > 0m ||
                                  request.CashReceived;

        if (request.PaymentMode == OnboardingPaymentMode.Online && registrationAmount <= 0m)
        {
            return BadRequest(new { message = "Registration payment amount must be greater than zero for Online (Cashfree) payment." });
        }

        if (shouldCreatePayment && scopedProperty is null)
        {
            return BadRequest(new { message = "PropertyId is required when recording a guest registration payment." });
        }

        await using var transaction = await _db.Database.BeginTransactionAsync();

        var guest = new User
        {
            FullName = request.FullName.Trim(),
            Email = normalizedEmail,
            Phone = request.Phone.Trim(),
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.Password),
            Role = UserRole.Guest,
            ParentOwnerId = ownerId.Value,
            PropertyId = scopedPropertyId,
            DateOfBirth = request.DateOfBirth,
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };

        _db.Users.Add(guest);
        await _db.SaveChangesAsync();

        OnboardingPayment? createdPayment = null;
        if (shouldCreatePayment && scopedProperty is not null)
        {
            try
            {
                createdPayment = await _paymentService.CreatePaymentAsync(
                    scopedProperty,
                    OnboardingPaymentType.Registration,
                    advanceBookingId: null,
                    guestStayId: null,
                    guestUserId: guest.Id,
                    guest.FullName,
                    guest.Phone,
                    guest.Email,
                    roomNumber: null,
                    bedLabel: null,
                    registrationAmount,
                    request.PaymentMode,
                    request.CashReceived,
                    request.ReturnUrl);
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        await transaction.CommitAsync();

        if (createdPayment is { PaymentMode: OnboardingPaymentMode.Online } p &&
            !string.IsNullOrWhiteSpace(p.PaymentLink))
        {
            await _paymentService.TrySendPaymentLinkWhatsAppAsync(p);
        }

        var whatsAppWarning = false;
        string? whatsAppWarningMessage = null;
        try
        {
            var waResult = await _whatsAppNotificationService.SendGuestWelcomeAsync(
                guest.Phone,
                guest.FullName,
                scopedProperty?.Name ?? "PG Management System",
                roomOrBedNumber: null,
                portalTokenOrSlug: $"guest-{guest.Id}");

            if (scopedProperty is not null)
            {
                try
                {
                    _db.CommunicationLogs.Add(new CommunicationLog
                    {
                        PgOwnerId = ownerId.Value,
                        PropertyId = scopedProperty.Id,
                        GuestId = guest.Id,
                        GuestName = guest.FullName,
                        RecipientPhone = waResult.NormalizedPhone ?? WhatsAppNotificationService.NormalizePhoneNumber(guest.Phone),
                        TemplateName = "pg_guest_welcome_onboarding",
                        ExternalMessageId = waResult.ExternalId,
                        ErrorMessage = waResult.Success ? null : waResult.ErrorMessage,
                        Type = CommunicationType.Welcome,
                        Channel = CommunicationChannel.WhatsApp,
                        MessageBody = $"Welcome {guest.FullName} to {scopedProperty.Name} (Assigned Room)",
                        Status = waResult.Success ? CommunicationStatus.Sent : CommunicationStatus.Failed,
                        SentAt = DateTime.UtcNow
                    });
                    await _db.SaveChangesAsync();
                }
                catch (Exception logEx)
                {
                    _logger.LogWarning(logEx, "Failed to persist Welcome WhatsApp CommunicationLog for Guest #{GuestId}.", guest.Id);
                }
            }

            if (!waResult.Success)
            {
                whatsAppWarning = true;
                whatsAppWarningMessage = waResult.ErrorMessage;
                _logger.LogWarning(
                    "Manual guest creation succeeded for Guest #{GuestId}, but WhatsApp welcome notification failed. Error={Error} MetaResponse={MetaResponse}",
                    guest.Id,
                    waResult.ErrorMessage,
                    waResult.ResponseBody ?? "(none)");
            }
        }
        catch (Exception ex)
        {
            whatsAppWarning = true;
            whatsAppWarningMessage = ex.Message;
            _logger.LogError(
                ex,
                "Unexpected error sending WhatsApp welcome notification for Guest #{GuestId}; guest creation kept intact.",
                guest.Id);
        }

        return CreatedAtAction(
            nameof(GetUser),
            new { id = guest.Id },
            MapToResponse(guest, createdPayment, whatsAppWarning, whatsAppWarningMessage));
    }

    private int? ResolveTargetOwnerId(int? requestOwnerId)
    {
        if (_tenantContext.IsSuperAdmin)
        {
            return requestOwnerId ?? _tenantContext.EffectiveOwnerId;
        }

        return _tenantContext.EffectiveOwnerId;
    }

    private bool CanAccessUser(User target)
    {
        if (target.Id == _tenantContext.CurrentUserId)
        {
            return true;
        }

        if (_tenantContext.IsSuperAdmin)
        {
            if (!_tenantContext.EffectiveOwnerId.HasValue)
            {
                return true;
            }
            var oid = _tenantContext.EffectiveOwnerId.Value;
            return target.Id == oid || target.ParentOwnerId == oid;
        }

        if (_tenantContext.CurrentRole == UserRole.PgOwner)
        {
            return target.ParentOwnerId == _tenantContext.CurrentUserId;
        }

        if (_tenantContext.CurrentRole == UserRole.PgManager)
        {
            return target.Role == UserRole.Guest &&
                   target.ParentOwnerId == _tenantContext.EffectiveOwnerId &&
                   ((target.PropertyId.HasValue && _tenantContext.AssignedPropertyIds.Contains(target.PropertyId.Value)) ||
                    target.GuestStays.Any(s => _tenantContext.AssignedPropertyIds.Contains(s.PropertyId)));
        }

        return false;
    }

    private static UserResponse MapToResponse(
        User user,
        OnboardingPayment? payment = null,
        bool whatsAppNotificationWarning = false,
        string? whatsAppWarningMessage = null) =>
        new(
            Id: user.Id,
            FullName: user.FullName,
            Email: user.Email,
            Phone: user.Phone,
            Role: user.Role,
            ParentOwnerId: user.ParentOwnerId,
            PropertyId: user.PropertyId,
            AssignedPropertyIds: user.ManagerAssignments.Select(ma => ma.PropertyId).ToList(),
            DateOfBirth: user.DateOfBirth,
            IsActive: user.IsActive,
            CreatedAt: user.CreatedAt,
            Payment: payment is null ? null : DomainMappers.ToOnboardingPaymentDto(payment),
            WhatsAppNotificationWarning: whatsAppNotificationWarning,
            WhatsAppWarningMessage: whatsAppWarningMessage);
}
