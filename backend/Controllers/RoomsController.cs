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
public class RoomsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ITenantContext _tenantContext;

    public RoomsController(AppDbContext db, ITenantContext tenantContext)
    {
        _db = db;
        _tenantContext = tenantContext;
    }

    [HttpGet]
    [HttpGet("occupancy")]
    public async Task<ActionResult<OccupancyMatrixResponse>> GetOccupancyMatrix(
        [FromQuery] int? propertyId = null,
        [FromQuery] int? floor = null,
        [FromQuery] BedStatus? status = null)
    {
        if (propertyId.HasValue &&
            _tenantContext.RestrictToAssignedProperties &&
            !_tenantContext.AssignedPropertyIds.Contains(propertyId.Value))
        {
            return Forbid();
        }

        var query = _db.Rooms
            .AsNoTracking()
            .Include(r => r.Property)
            .Include(r => r.Beds)
                .ThenInclude(b => b.GuestStays.Where(s => s.IsActive))
                    .ThenInclude(s => s.GuestUser)
            .Include(r => r.Beds)
                .ThenInclude(b => b.AdvanceBookings.Where(ab =>
                    ab.BookingStatus == BookingStatus.Pending || ab.BookingStatus == BookingStatus.Confirmed))
            .AsQueryable();

        if (propertyId.HasValue)
        {
            query = query.Where(r => r.PropertyId == propertyId.Value);
        }

        if (floor.HasValue)
        {
            query = query.Where(r => r.Floor == floor.Value);
        }

        var rooms = await query
            .OrderBy(r => r.PropertyId)
            .ThenBy(r => r.Floor)
            .ThenBy(r => r.RoomNumber)
            .ToListAsync();

        var bedIds = rooms.SelectMany(r => r.Beds).Select(b => b.Id).ToList();
        var pendingInvites = bedIds.Count == 0
            ? new Dictionary<int, GuestOnboardingInvite>()
            : (await _db.GuestOnboardingInvites
                .AsNoTracking()
                .Where(i => bedIds.Contains(i.BedId) && i.OnboardingStatus == GuestOnboardingStatus.PendingSelfRegistration)
                .OrderByDescending(i => i.CreatedAt)
                .ToListAsync())
                .GroupBy(i => i.BedId)
                .ToDictionary(g => g.Key, g => g.First());

        var roomDtos = new List<RoomMatrixDto>();
        foreach (var room in rooms)
        {
            var filteredBeds = status.HasValue
                ? room.Beds.Where(b => b.Status == status.Value).OrderBy(b => b.BedLabel).ToList()
                : room.Beds.OrderBy(b => b.BedLabel).ToList();

            if (status.HasValue && filteredBeds.Count == 0)
            {
                continue;
            }

            var bedDtos = filteredBeds.Select(b => DomainMappers.ToBedMatrixDto(b, pendingInvites.GetValueOrDefault(b.Id))).ToList();

            roomDtos.Add(new RoomMatrixDto(
                room.Id,
                room.PgOwnerId,
                room.PropertyId,
                room.Property.Name,
                room.RoomNumber,
                room.Floor,
                room.SharingType,
                room.BaseRent,
                room.SecurityDeposit,
                room.IsAc,
                room.HasAttachedBathroom,
                bedDtos.Count,
                bedDtos.Count(b => b.Status == BedStatus.Available),
                bedDtos.Count(b => b.Status == BedStatus.Reserved),
                bedDtos.Count(b => b.Status == BedStatus.Occupied),
                bedDtos.Count(b => b.Status == BedStatus.Maintenance),
                bedDtos));
        }

        var totalBeds = roomDtos.Sum(r => r.TotalBeds);
        var availableBeds = roomDtos.Sum(r => r.AvailableBeds);
        var reservedBeds = roomDtos.Sum(r => r.ReservedBeds);
        var occupiedBeds = roomDtos.Sum(r => r.OccupiedBeds);
        var maintenanceBeds = roomDtos.Sum(r => r.MaintenanceBeds);
        var occupancyRate = totalBeds > 0
            ? Math.Round((decimal)occupiedBeds / totalBeds * 100m, 2)
            : 0m;

        var summary = new OccupancySummaryDto(
            roomDtos.Count,
            totalBeds,
            availableBeds,
            reservedBeds,
            occupiedBeds,
            maintenanceBeds,
            occupancyRate);

        return Ok(new OccupancyMatrixResponse(summary, roomDtos));
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<RoomMatrixDto>> GetRoom(int id)
    {
        var room = await _db.Rooms
            .AsNoTracking()
            .Include(r => r.Property)
            .Include(r => r.Beds)
                .ThenInclude(b => b.GuestStays.Where(s => s.IsActive))
                    .ThenInclude(s => s.GuestUser)
            .Include(r => r.Beds)
                .ThenInclude(b => b.AdvanceBookings.Where(ab =>
                    ab.BookingStatus == BookingStatus.Pending || ab.BookingStatus == BookingStatus.Confirmed))
            .FirstOrDefaultAsync(r => r.Id == id);

        if (room is null)
        {
            return NotFound(new { message = "Room not found in your scope." });
        }

        var roomBedIds = room.Beds.Select(b => b.Id).ToList();
        var pendingInvites = roomBedIds.Count == 0
            ? new Dictionary<int, GuestOnboardingInvite>()
            : (await _db.GuestOnboardingInvites
                .AsNoTracking()
                .Where(i => roomBedIds.Contains(i.BedId) && i.OnboardingStatus == GuestOnboardingStatus.PendingSelfRegistration)
                .OrderByDescending(i => i.CreatedAt)
                .ToListAsync())
                .GroupBy(i => i.BedId)
                .ToDictionary(g => g.Key, g => g.First());

        var bedDtos = room.Beds.OrderBy(b => b.BedLabel)
            .Select(b => DomainMappers.ToBedMatrixDto(b, pendingInvites.GetValueOrDefault(b.Id))).ToList();

        return Ok(new RoomMatrixDto(
            room.Id,
            room.PgOwnerId,
            room.PropertyId,
            room.Property.Name,
            room.RoomNumber,
            room.Floor,
            room.SharingType,
            room.BaseRent,
            room.SecurityDeposit,
            room.IsAc,
            room.HasAttachedBathroom,
            bedDtos.Count,
            bedDtos.Count(b => b.Status == BedStatus.Available),
            bedDtos.Count(b => b.Status == BedStatus.Reserved),
            bedDtos.Count(b => b.Status == BedStatus.Occupied),
            bedDtos.Count(b => b.Status == BedStatus.Maintenance),
            bedDtos));
    }

    [HttpPost]
    [Authorize(Roles = "SuperAdmin,PgOwner")]
    public async Task<ActionResult<RoomMatrixDto>> CreateRoom([FromBody] CreateRoomRequest request)
    {
        if (_tenantContext.IsSuperAdmin &&
            request.OwnerId.HasValue &&
            _tenantContext.EffectiveOwnerId.HasValue &&
            request.OwnerId.Value != _tenantContext.EffectiveOwnerId.Value)
        {
            return BadRequest(new { message = "Body ownerId does not match target ownerId header/query parameter." });
        }

        var property = await _db.PgProperties
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == request.PropertyId);

        if (property is null)
        {
            return NotFound(new { message = "Property not found in your scope." });
        }

        if (_tenantContext.IsSuperAdmin && request.OwnerId.HasValue && property.OwnerId != request.OwnerId.Value)
        {
            return BadRequest(new { message = "Property does not belong to the specified ownerId." });
        }

        var normalizedRoomNumber = request.RoomNumber.Trim();
        var duplicateExists = await _db.Rooms
            .AnyAsync(r => r.PropertyId == property.Id && r.RoomNumber.ToLower() == normalizedRoomNumber.ToLower());

        if (duplicateExists)
        {
            return Conflict(new { message = $"Room '{normalizedRoomNumber}' already exists in this property." });
        }

        var bedLabels = ResolveBedLabels(normalizedRoomNumber, request.BedLabels, request.BedCount);

        await using var transaction = await _db.Database.BeginTransactionAsync();

        var room = new Room
        {
            PgOwnerId = property.OwnerId,
            PropertyId = property.Id,
            RoomNumber = normalizedRoomNumber,
            Floor = request.Floor,
            SharingType = request.SharingType.Trim(),
            BaseRent = request.BaseRent,
            SecurityDeposit = request.SecurityDeposit,
            IsAc = request.IsAc,
            HasAttachedBathroom = request.HasAttachedBathroom
        };

        _db.Rooms.Add(room);
        await _db.SaveChangesAsync();

        var beds = bedLabels.Select(label => new Bed
        {
            PgOwnerId = property.OwnerId,
            PropertyId = property.Id,
            RoomId = room.Id,
            BedLabel = label,
            Status = BedStatus.Available
        }).ToList();

        if (beds.Count > 0)
        {
            _db.Beds.AddRange(beds);
            await _db.SaveChangesAsync();
        }

        await transaction.CommitAsync();

        var bedDtos = beds.Select(b => new BedMatrixDto(
            b.Id, b.PgOwnerId, b.PropertyId, b.RoomId, b.BedLabel, b.Status, null, null)).ToList();

        var dto = new RoomMatrixDto(
            room.Id,
            room.PgOwnerId,
            room.PropertyId,
            property.Name,
            room.RoomNumber,
            room.Floor,
            room.SharingType,
            room.BaseRent,
            room.SecurityDeposit,
            room.IsAc,
            room.HasAttachedBathroom,
            bedDtos.Count,
            bedDtos.Count,
            0, 0, 0,
            bedDtos);

        return CreatedAtAction(nameof(GetRoom), new { id = room.Id }, dto);
    }

    [HttpPut("{id:int}")]
    [Authorize(Roles = "SuperAdmin,PgOwner")]
    public async Task<ActionResult<RoomMatrixDto>> UpdateRoom(int id, [FromBody] UpdateRoomRequest request)
    {
        var room = await _db.Rooms
            .Include(r => r.Property)
            .Include(r => r.Beds)
            .FirstOrDefaultAsync(r => r.Id == id);

        if (room is null)
        {
            return NotFound(new { message = "Room not found in your scope." });
        }

        var normalizedRoomNumber = request.RoomNumber.Trim();
        var duplicateExists = await _db.Rooms.AnyAsync(r =>
            r.Id != id &&
            r.PropertyId == room.PropertyId &&
            r.RoomNumber.ToLower() == normalizedRoomNumber.ToLower());

        if (duplicateExists)
        {
            return Conflict(new { message = $"Room '{normalizedRoomNumber}' already exists in this property." });
        }

        room.RoomNumber = normalizedRoomNumber;
        room.Floor = request.Floor;
        room.SharingType = request.SharingType.Trim();
        room.BaseRent = request.BaseRent;
        room.SecurityDeposit = request.SecurityDeposit;
        room.IsAc = request.IsAc;
        room.HasAttachedBathroom = request.HasAttachedBathroom;

        await _db.SaveChangesAsync();

        return await GetRoom(room.Id);
    }

    private static List<string> ResolveBedLabels(string roomNumber, List<string>? requestedLabels, int? bedCount)
    {
        if (requestedLabels is { Count: > 0 })
        {
            return requestedLabels
                .Select(l => l.Trim())
                .Where(l => !string.IsNullOrWhiteSpace(l))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        if (bedCount is > 0)
        {
            var labels = new List<string>(bedCount.Value);
            for (var i = 0; i < bedCount.Value; i++)
            {
                var suffix = i < 26 ? ((char)('A' + i)).ToString() : (i + 1).ToString();
                labels.Add($"{roomNumber}-{suffix}");
            }
            return labels;
        }

        return new List<string>();
    }
}
