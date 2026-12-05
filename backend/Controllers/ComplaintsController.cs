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
public class ComplaintsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ITenantContext _tenantContext;

    public ComplaintsController(AppDbContext db, ITenantContext tenantContext)
    {
        _db = db;
        _tenantContext = tenantContext;
    }

    [HttpGet]
    public async Task<ActionResult<List<MaintenanceComplaintDto>>> GetComplaints(
        [FromQuery] int? propertyId = null,
        [FromQuery] ComplaintStatus? status = null,
        [FromQuery] string? category = null)
    {
        if (propertyId.HasValue &&
            _tenantContext.RestrictToAssignedProperties &&
            !_tenantContext.AssignedPropertyIds.Contains(propertyId.Value))
        {
            return Forbid();
        }

        var query = _db.MaintenanceComplaints
            .AsNoTracking()
            .Include(c => c.Property)
            .Include(c => c.GuestStay)
                .ThenInclude(s => s!.GuestUser)
            .Include(c => c.GuestStay)
                .ThenInclude(s => s!.Bed)
                    .ThenInclude(b => b!.Room)
            .AsQueryable();

        if (_tenantContext.CurrentRole == UserRole.Guest)
        {
            var userId = _tenantContext.CurrentUserId!.Value;
            query = query.Where(c => c.GuestStay != null && c.GuestStay.GuestUserId == userId);
        }

        if (propertyId.HasValue)
        {
            query = query.Where(c => c.PropertyId == propertyId.Value);
        }

        if (status.HasValue)
        {
            query = query.Where(c => c.Status == status.Value);
        }

        if (!string.IsNullOrWhiteSpace(category))
        {
            var cat = category.Trim().ToLowerInvariant();
            query = query.Where(c => c.Category.ToLower() == cat);
        }

        var list = await query
            .OrderBy(c => c.Status)
            .ThenByDescending(c => c.CreatedAt)
            .ToListAsync();

        return Ok(list.Select(ToDto).ToList());
    }

    [HttpPost]
    public async Task<ActionResult<MaintenanceComplaintDto>> CreateComplaint([FromBody] CreateComplaintRequest request)
    {
        int propertyId;
        int ownerId;
        int? stayId = request.GuestStayId;
        GuestStay? stay = null;

        if (_tenantContext.CurrentRole == UserRole.Guest)
        {
            var userId = _tenantContext.CurrentUserId!.Value;
            stay = await _db.GuestStays
                .Include(s => s.Property)
                .Include(s => s.GuestUser)
                .Include(s => s.Bed)
                    .ThenInclude(b => b!.Room)
                .Where(s => s.GuestUserId == userId && (stayId.HasValue ? s.Id == stayId.Value : s.IsActive))
                .OrderByDescending(s => s.IsActive)
                .FirstOrDefaultAsync();

            if (stay is null)
            {
                return BadRequest(new { message = "You need an active PG stay to raise a maintenance complaint." });
            }

            stayId = stay.Id;
            propertyId = stay.PropertyId;
            ownerId = stay.PgOwnerId;
        }
        else
        {
            if (stayId.HasValue)
            {
                stay = await _db.GuestStays
                    .Include(s => s.Property)
                    .Include(s => s.GuestUser)
                    .Include(s => s.Bed)
                        .ThenInclude(b => b!.Room)
                    .FirstOrDefaultAsync(s => s.Id == stayId.Value);
                if (stay is null)
                {
                    return NotFound(new { message = "Guest stay not found in your scope." });
                }
                propertyId = stay.PropertyId;
                ownerId = stay.PgOwnerId;
            }
            else if (request.PropertyId.HasValue)
            {
                var prop = await _db.PgProperties.FirstOrDefaultAsync(p => p.Id == request.PropertyId.Value);
                if (prop is null)
                {
                    return NotFound(new { message = "Property not found in your scope." });
                }
                propertyId = prop.Id;
                ownerId = prop.OwnerId;
            }
            else
            {
                return BadRequest(new { message = "PropertyId or GuestStayId is required." });
            }
        }

        var property = stay?.Property ?? await _db.PgProperties.AsNoTracking().FirstAsync(p => p.Id == propertyId);

        var complaint = new MaintenanceComplaint
        {
            PgOwnerId = ownerId,
            PropertyId = propertyId,
            GuestStayId = stayId,
            Title = request.Title.Trim(),
            Description = request.Description.Trim(),
            Category = request.Category.Trim(),
            Status = ComplaintStatus.Open,
            CreatedAt = DateTime.UtcNow
        };

        _db.MaintenanceComplaints.Add(complaint);
        await _db.SaveChangesAsync();

        complaint.Property = property;
        complaint.GuestStay = stay;

        return Ok(ToDto(complaint));
    }

    [HttpPatch("{id:int}/status")]
    [Authorize(Roles = "SuperAdmin,PgOwner,PgManager")]
    public async Task<ActionResult<MaintenanceComplaintDto>> UpdateStatus(
        int id,
        [FromBody] UpdateComplaintStatusRequest request)
    {
        var complaint = await _db.MaintenanceComplaints
            .Include(c => c.Property)
            .Include(c => c.GuestStay)
                .ThenInclude(s => s!.GuestUser)
            .Include(c => c.GuestStay)
                .ThenInclude(s => s!.Bed)
                    .ThenInclude(b => b!.Room)
            .FirstOrDefaultAsync(c => c.Id == id);

        if (complaint is null)
        {
            return NotFound(new { message = "Complaint not found in your scope." });
        }

        complaint.Status = request.Status;
        complaint.ResolutionNotes = string.IsNullOrWhiteSpace(request.ResolutionNotes)
            ? complaint.ResolutionNotes
            : request.ResolutionNotes.Trim();
        complaint.ResolvedAt = request.Status == ComplaintStatus.Resolved
            ? (complaint.ResolvedAt ?? DateTime.UtcNow)
            : null;

        await _db.SaveChangesAsync();
        return Ok(ToDto(complaint));
    }

    private static MaintenanceComplaintDto ToDto(MaintenanceComplaint c) =>
        new(
            c.Id,
            c.PgOwnerId,
            c.PropertyId,
            c.Property.Name,
            c.GuestStayId,
            c.GuestStay?.GuestUser.FullName,
            c.GuestStay?.Bed?.Room.RoomNumber,
            c.GuestStay?.Bed?.BedLabel,
            c.Title,
            c.Description,
            c.Category,
            c.Status,
            c.ResolutionNotes,
            c.CreatedAt,
            c.ResolvedAt);
}
