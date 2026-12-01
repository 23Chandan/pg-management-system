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
[Authorize(Roles = "SuperAdmin,PgOwner,PgManager")]
public class BedsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ITenantContext _tenantContext;

    public BedsController(AppDbContext db, ITenantContext tenantContext)
    {
        _db = db;
        _tenantContext = tenantContext;
    }

    [HttpGet]
    public async Task<ActionResult<List<BedMatrixDto>>> GetBeds(
        [FromQuery] int? propertyId = null,
        [FromQuery] int? roomId = null,
        [FromQuery] BedStatus? status = null)
    {
        if (propertyId.HasValue &&
            _tenantContext.RestrictToAssignedProperties &&
            !_tenantContext.AssignedPropertyIds.Contains(propertyId.Value))
        {
            return Forbid();
        }

        var query = _db.Beds
            .AsNoTracking()
            .Include(b => b.GuestStays.Where(s => s.IsActive))
                .ThenInclude(s => s.GuestUser)
            .Include(b => b.AdvanceBookings.Where(ab =>
                ab.BookingStatus == BookingStatus.Pending || ab.BookingStatus == BookingStatus.Confirmed))
            .AsQueryable();

        if (propertyId.HasValue)
        {
            query = query.Where(b => b.PropertyId == propertyId.Value);
        }

        if (roomId.HasValue)
        {
            query = query.Where(b => b.RoomId == roomId.Value);
        }

        if (status.HasValue)
        {
            query = query.Where(b => b.Status == status.Value);
        }

        var beds = await query
            .OrderBy(b => b.RoomId)
            .ThenBy(b => b.BedLabel)
            .ToListAsync();

        var dtos = beds.Select(DomainMappers.ToBedMatrixDto).ToList();

        return Ok(dtos);
    }

    [HttpPost]
    [Authorize(Roles = "SuperAdmin,PgOwner")]
    public async Task<ActionResult<BedMatrixDto>> CreateBed([FromBody] CreateBedRequest request)
    {
        if (request.Status is BedStatus.Occupied or BedStatus.Reserved)
        {
            return BadRequest(new { message = "New beds can only be created with Available or Maintenance status." });
        }

        var room = await _db.Rooms
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.Id == request.RoomId);

        if (room is null)
        {
            return NotFound(new { message = "Room not found in your scope." });
        }

        var normalizedLabel = request.BedLabel.Trim();
        var duplicate = await _db.Beds
            .AnyAsync(b => b.RoomId == room.Id && b.BedLabel.ToLower() == normalizedLabel.ToLower());

        if (duplicate)
        {
            return Conflict(new { message = $"Bed '{normalizedLabel}' already exists in this room." });
        }

        var bed = new Bed
        {
            PgOwnerId = room.PgOwnerId,
            PropertyId = room.PropertyId,
            RoomId = room.Id,
            BedLabel = normalizedLabel,
            Status = request.Status
        };

        _db.Beds.Add(bed);
        await _db.SaveChangesAsync();

        var dto = new BedMatrixDto(
            bed.Id, bed.PgOwnerId, bed.PropertyId, bed.RoomId, bed.BedLabel, bed.Status, null, null);

        return CreatedAtAction(nameof(GetBeds), new { roomId = bed.RoomId }, dto);
    }

    [HttpPatch("{id:int}/status")]
    public async Task<ActionResult<BedMatrixDto>> UpdateBedStatus(int id, [FromBody] UpdateBedStatusRequest request)
    {
        if (request.Status is BedStatus.Occupied or BedStatus.Reserved)
        {
            return BadRequest(new { message = "Occupied and Reserved statuses are managed through Bookings and Guest Check-In." });
        }

        var bed = await _db.Beds.FirstOrDefaultAsync(b => b.Id == id);
        if (bed is null)
        {
            return NotFound(new { message = "Bed not found in your scope." });
        }

        if (bed.Status is BedStatus.Occupied or BedStatus.Reserved)
        {
            return Conflict(new { message = $"Cannot manually change bed status while it is {bed.Status}." });
        }

        bed.Status = request.Status;
        await _db.SaveChangesAsync();

        return Ok(new BedMatrixDto(
            bed.Id, bed.PgOwnerId, bed.PropertyId, bed.RoomId, bed.BedLabel, bed.Status, null, null));
    }
}
