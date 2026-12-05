using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PgManagement.Api.Data;
using PgManagement.Api.Domain.Entities;
using PgManagement.Api.DTOs;
using PgManagement.Api.Services;

namespace PgManagement.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class NoticesController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ITenantContext _tenantContext;

    public NoticesController(AppDbContext db, ITenantContext tenantContext)
    {
        _db = db;
        _tenantContext = tenantContext;
    }

    [HttpGet]
    public async Task<ActionResult<List<PropertyNoticeDto>>> GetNotices([FromQuery] int? propertyId = null)
    {
        if (propertyId.HasValue &&
            _tenantContext.RestrictToAssignedProperties &&
            !_tenantContext.AssignedPropertyIds.Contains(propertyId.Value))
        {
            return Forbid();
        }

        var query = _db.PropertyNotices
            .AsNoTracking()
            .Include(n => n.Property)
            .Include(n => n.CreatedByUser)
            .AsQueryable();

        if (propertyId.HasValue)
        {
            query = query.Where(n => n.PropertyId == propertyId.Value);
        }

        var notices = await query
            .OrderByDescending(n => n.CreatedAt)
            .ToListAsync();

        return Ok(notices.Select(n => new PropertyNoticeDto(
            n.Id,
            n.PropertyId,
            n.Property.Name,
            n.Title,
            n.Content,
            n.CreatedByUserId,
            n.CreatedByUser.FullName,
            n.CreatedAt)).ToList());
    }

    [HttpPost]
    [Authorize(Roles = "SuperAdmin,PgOwner,PgManager")]
    public async Task<ActionResult<PropertyNoticeDto>> CreateNotice([FromBody] CreatePropertyNoticeRequest request)
    {
        var property = await _db.PgProperties
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == request.PropertyId);

        if (property is null)
        {
            return NotFound(new { message = "Property not found in your scope." });
        }

        var userId = _tenantContext.CurrentUserId!.Value;
        var user = await _db.Users.AsNoTracking().FirstAsync(u => u.Id == userId);

        var notice = new PropertyNotice
        {
            PgOwnerId = property.OwnerId,
            PropertyId = property.Id,
            Title = request.Title.Trim(),
            Content = request.Content.Trim(),
            CreatedByUserId = userId,
            CreatedAt = DateTime.UtcNow
        };

        _db.PropertyNotices.Add(notice);
        await _db.SaveChangesAsync();

        return Ok(new PropertyNoticeDto(
            notice.Id,
            notice.PropertyId,
            property.Name,
            notice.Title,
            notice.Content,
            notice.CreatedByUserId,
            user.FullName,
            notice.CreatedAt));
    }

    [HttpDelete("{id:int}")]
    [Authorize(Roles = "SuperAdmin,PgOwner,PgManager")]
    public async Task<IActionResult> DeleteNotice(int id)
    {
        var notice = await _db.PropertyNotices.FirstOrDefaultAsync(n => n.Id == id);
        if (notice is null)
        {
            return NotFound(new { message = "Notice not found in your scope." });
        }

        _db.PropertyNotices.Remove(notice);
        await _db.SaveChangesAsync();
        return Ok(new { message = "Notice removed.", id });
    }
}
