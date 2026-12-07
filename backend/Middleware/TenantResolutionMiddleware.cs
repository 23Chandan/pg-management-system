using Microsoft.EntityFrameworkCore;
using PgManagement.Api.Data;
using PgManagement.Api.Domain.Enums;
using PgManagement.Api.Services;

namespace PgManagement.Api.Middleware;

public class TenantResolutionMiddleware
{
    private readonly RequestDelegate _next;

    public TenantResolutionMiddleware(RequestDelegate next) => _next = next;

    public async Task InvokeAsync(HttpContext context, TenantContextService tenantContext, AppDbContext db)
    {
        if (!tenantContext.TryInitialize(context, out var error))
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            await context.Response.WriteAsJsonAsync(new { message = error });
            return;
        }

        if (tenantContext.IsSuperAdmin && tenantContext.EffectiveOwnerId.HasValue)
        {
            var ownerId = tenantContext.EffectiveOwnerId.Value;
            var validOwner = await db.Users.IgnoreQueryFilters().AsNoTracking()
                .AnyAsync(u => u.Id == ownerId && u.Role == UserRole.PgOwner && u.IsActive,
                    context.RequestAborted);
            if (!validOwner)
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                await context.Response.WriteAsJsonAsync(new { message = "The selected owner is invalid or inactive." });
                return;
            }
        }

        await _next(context);
    }
}
