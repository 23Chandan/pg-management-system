using PgManagement.Api.Services;

namespace PgManagement.Api.Middleware;

public class TenantResolutionMiddleware
{
    private readonly RequestDelegate _next;

    public TenantResolutionMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context, TenantContextService tenantContext)
    {
        if (!tenantContext.TryInitialize(context, out var error))
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            await context.Response.WriteAsJsonAsync(new { message = error });
            return;
        }

        await _next(context);
    }
}
