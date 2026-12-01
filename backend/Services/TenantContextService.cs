using System.Security.Claims;
using PgManagement.Api.Domain.Enums;

namespace PgManagement.Api.Services;

public interface ITenantContext
{
    bool IsAuthenticated { get; }
    int? CurrentUserId { get; }
    UserRole? CurrentRole { get; }
    int? EffectiveOwnerId { get; }
    bool IsSuperAdmin { get; }
    bool RestrictToAssignedProperties { get; }
    List<int> AssignedPropertyIds { get; }
}

public class TenantContextService : ITenantContext
{
    public bool IsAuthenticated { get; private set; }
    public int? CurrentUserId { get; private set; }
    public UserRole? CurrentRole { get; private set; }
    public int? EffectiveOwnerId { get; private set; }
    public bool IsSuperAdmin => CurrentRole == UserRole.SuperAdmin;
    public bool RestrictToAssignedProperties =>
        CurrentRole == UserRole.PgManager || CurrentRole == UserRole.Guest;
    public List<int> AssignedPropertyIds { get; private set; } = new();

    public bool TryInitialize(HttpContext context, out string? error)
    {
        error = null;

        if (context.User.Identity?.IsAuthenticated != true)
        {
            IsAuthenticated = false;
            CurrentUserId = null;
            CurrentRole = null;
            EffectiveOwnerId = null;
            AssignedPropertyIds = new List<int>();
            return true;
        }

        IsAuthenticated = true;

        var userIdRaw = context.User.FindFirstValue("UserId")
            ?? context.User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (int.TryParse(userIdRaw, out var userId))
        {
            CurrentUserId = userId;
        }

        var roleRaw = context.User.FindFirstValue("Role")
            ?? context.User.FindFirstValue(ClaimTypes.Role);
        if (Enum.TryParse<UserRole>(roleRaw, ignoreCase: true, out var role))
        {
            CurrentRole = role;
        }

        var propertyIds = new HashSet<int>();
        foreach (var claim in context.User.FindAll("PropertyIds"))
        {
            foreach (var part in claim.Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (int.TryParse(part, out var pid))
                {
                    propertyIds.Add(pid);
                }
            }
        }
        AssignedPropertyIds = propertyIds.ToList();

        if (CurrentRole == UserRole.SuperAdmin)
        {
            var targetOwnerRaw = context.Request.Headers["X-Owner-Id"].FirstOrDefault();
            if (string.IsNullOrWhiteSpace(targetOwnerRaw))
            {
                targetOwnerRaw = context.Request.Query["ownerId"].FirstOrDefault();
            }

            if (!string.IsNullOrWhiteSpace(targetOwnerRaw))
            {
                if (!int.TryParse(targetOwnerRaw, out var targetOwnerId) || targetOwnerId <= 0)
                {
                    error = "Invalid target ownerId. Must be a positive integer.";
                    return false;
                }
                EffectiveOwnerId = targetOwnerId;
            }
            else
            {
                EffectiveOwnerId = null;
            }
        }
        else if (CurrentRole == UserRole.PgOwner)
        {
            var ownerClaim = context.User.FindFirstValue("OwnerId");
            EffectiveOwnerId = int.TryParse(ownerClaim, out var oid) ? oid : CurrentUserId;
        }
        else
        {
            var ownerClaim = context.User.FindFirstValue("OwnerId");
            EffectiveOwnerId = int.TryParse(ownerClaim, out var oid) ? oid : null;
        }

        return true;
    }
}
