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
    private readonly IPropertySetupService _setupService;

    public RoomsController(
        AppDbContext db,
        ITenantContext tenantContext,
        IPropertySetupService setupService)
    {
        _db = db;
        _tenantContext = tenantContext;
        _setupService = setupService;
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

        var query = _db.Units
            .AsNoTracking()
            .Include(u => u.Property)
            .Include(u => u.Floor)
            .Include(u => u.Beds)
                .ThenInclude(b => b.GuestStays.Where(s => s.IsActive))
                    .ThenInclude(s => s.GuestUser)
            .Include(u => u.Beds)
                .ThenInclude(b => b.AdvanceBookings.Where(ab =>
                    ab.BookingStatus == BookingStatus.Pending || ab.BookingStatus == BookingStatus.Confirmed))
            .AsQueryable();

        if (propertyId.HasValue)
        {
            query = query.Where(u => u.PropertyId == propertyId.Value);
        }

        if (floor.HasValue)
        {
            query = query.Where(u => u.Floor.Level == floor.Value);
        }

        var units = await query
            .OrderBy(u => u.PropertyId)
            .ThenBy(u => u.Floor.Level)
            .ThenBy(u => u.Type)
            .ThenBy(u => u.Name)
            .ToListAsync();

        var bedIds = units.SelectMany(u => u.Beds).Select(b => b.Id).ToList();
        var pendingInvites = bedIds.Count == 0
            ? new Dictionary<int, GuestOnboardingInvite>()
            : (await _db.GuestOnboardingInvites
                .AsNoTracking()
                .Where(i => bedIds.Contains(i.BedId) &&
                    (i.OnboardingStatus == GuestOnboardingStatus.LinkSent ||
                     i.OnboardingStatus == GuestOnboardingStatus.Opened ||
                     i.OnboardingStatus == GuestOnboardingStatus.DetailsSubmitted ||
                     i.OnboardingStatus == GuestOnboardingStatus.Paid))
                .OrderByDescending(i => i.CreatedAt)
                .ToListAsync())
                .GroupBy(i => i.BedId)
                .ToDictionary(g => g.Key, g => g.First());

        var unitDtos = new List<RoomMatrixDto>();
        foreach (var unit in units)
        {
            var orderedBeds = PropertyLayoutHelper.OrderBeds(unit.Beds);
            var filteredBeds = status.HasValue
                ? orderedBeds.Where(b => b.Status == status.Value).ToList()
                : orderedBeds;

            if (status.HasValue && filteredBeds.Count == 0)
            {
                continue;
            }

            var bedDtos = filteredBeds.Select(b => DomainMappers.ToBedMatrixDto(b, pendingInvites.GetValueOrDefault(b.Id))).ToList();
            var derivedBedCount = unit.HasBeds ? unit.Beds.Count : 0;
            var derivedSharing = PropertyLayoutHelper.GetSharingLabel(unit.HasBeds, derivedBedCount);
            decimal? minRent = unit.Beds.Count > 0 ? unit.Beds.Min(b => b.MonthlyRent) : null;
            decimal? maxRent = unit.Beds.Count > 0 ? unit.Beds.Max(b => b.MonthlyRent) : null;

            unitDtos.Add(new RoomMatrixDto(
                unit.Id,
                unit.PgOwnerId,
                unit.PropertyId,
                unit.Property.Name,
                unit.Name,
                unit.Floor.Level,
                derivedSharing,
                minRent ?? 0m,
                unit.SecurityDeposit,
                unit.IsAc,
                unit.HasAttachedBathroom,
                bedDtos.Count,
                bedDtos.Count(b => b.Status == BedStatus.Vacant),
                bedDtos.Count(b => b.Status == BedStatus.Reserved),
                bedDtos.Count(b => b.Status == BedStatus.Occupied),
                bedDtos.Count(b => b.Status == BedStatus.Maintenance),
                bedDtos,
                unit.Type,
                unit.FloorId,
                unit.Floor.Label,
                unit.HasBeds,
                unit.HasBalcony,
                minRent,
                maxRent,
                unit.HasCommonBathroom,
                unit.HasAcMeter,
                unit.LastAcMeterReading));
        }

        var totalBeds = unitDtos.Sum(r => r.TotalBeds);
        var availableBeds = unitDtos.Sum(r => r.AvailableBeds);
        var reservedBeds = unitDtos.Sum(r => r.ReservedBeds);
        var occupiedBeds = unitDtos.Sum(r => r.OccupiedBeds);
        var maintenanceBeds = unitDtos.Sum(r => r.MaintenanceBeds);
        var occupancyRate = totalBeds > 0
            ? Math.Round((decimal)occupiedBeds / totalBeds * 100m, 2)
            : 0m;

        var summary = new OccupancySummaryDto(
            unitDtos.Count,
            totalBeds,
            availableBeds,
            reservedBeds,
            occupiedBeds,
            maintenanceBeds,
            occupancyRate);

        return Ok(new OccupancyMatrixResponse(summary, unitDtos));
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<RoomMatrixDto>> GetRoom(int id)
    {
        var unit = await _db.Units
            .AsNoTracking()
            .Include(u => u.Property)
            .Include(u => u.Floor)
            .Include(u => u.Beds)
                .ThenInclude(b => b.GuestStays.Where(s => s.IsActive))
                    .ThenInclude(s => s.GuestUser)
            .Include(u => u.Beds)
                .ThenInclude(b => b.AdvanceBookings.Where(ab =>
                    ab.BookingStatus == BookingStatus.Pending || ab.BookingStatus == BookingStatus.Confirmed))
            .FirstOrDefaultAsync(u => u.Id == id);

        if (unit is null)
        {
            return NotFound(new { message = "Unit not found in your scope." });
        }

        var roomBedIds = unit.Beds.Select(b => b.Id).ToList();
        var pendingInvites = roomBedIds.Count == 0
            ? new Dictionary<int, GuestOnboardingInvite>()
            : (await _db.GuestOnboardingInvites
                .AsNoTracking()
                .Where(i => roomBedIds.Contains(i.BedId) &&
                    (i.OnboardingStatus == GuestOnboardingStatus.LinkSent ||
                     i.OnboardingStatus == GuestOnboardingStatus.Opened ||
                     i.OnboardingStatus == GuestOnboardingStatus.DetailsSubmitted ||
                     i.OnboardingStatus == GuestOnboardingStatus.Paid))
                .OrderByDescending(i => i.CreatedAt)
                .ToListAsync())
                .GroupBy(i => i.BedId)
                .ToDictionary(g => g.Key, g => g.First());

        var bedDtos = PropertyLayoutHelper.OrderBeds(unit.Beds)
            .Select(b => DomainMappers.ToBedMatrixDto(b, pendingInvites.GetValueOrDefault(b.Id)))
            .ToList();

        var derivedSharing = PropertyLayoutHelper.GetSharingLabel(unit.HasBeds, unit.Beds.Count);
        decimal? minRent = unit.Beds.Count > 0 ? unit.Beds.Min(b => b.MonthlyRent) : null;
        decimal? maxRent = unit.Beds.Count > 0 ? unit.Beds.Max(b => b.MonthlyRent) : null;

        return Ok(new RoomMatrixDto(
            unit.Id,
            unit.PgOwnerId,
            unit.PropertyId,
            unit.Property.Name,
            unit.Name,
            unit.Floor.Level,
            derivedSharing,
            minRent ?? 0m,
            unit.SecurityDeposit,
            unit.IsAc,
            unit.HasAttachedBathroom,
            bedDtos.Count,
            bedDtos.Count(b => b.Status == BedStatus.Vacant),
            bedDtos.Count(b => b.Status == BedStatus.Reserved),
            bedDtos.Count(b => b.Status == BedStatus.Occupied),
            bedDtos.Count(b => b.Status == BedStatus.Maintenance),
            bedDtos,
            unit.Type,
            unit.FloorId,
            unit.Floor.Label,
            unit.HasBeds,
            unit.HasBalcony,
            minRent,
            maxRent));
    }

    [HttpPost]
    [Authorize(Roles = "SuperAdmin,PgOwner")]
    public async Task<ActionResult<RoomMatrixDto>> CreateRoom([FromBody] CreateRoomRequest request, CancellationToken ct)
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
            .FirstOrDefaultAsync(p => p.Id == request.PropertyId, ct);

        if (property is null)
        {
            return NotFound(new { message = "Property not found in your scope." });
        }

        if (_tenantContext.IsSuperAdmin && request.OwnerId.HasValue && property.OwnerId != request.OwnerId.Value)
        {
            return BadRequest(new { message = "Property does not belong to the specified ownerId." });
        }

        var floor = await _db.Floors
            .FirstOrDefaultAsync(f => f.PropertyId == property.Id && f.Level == request.Floor, ct);

        if (floor is null)
        {
            floor = new Floor
            {
                PgOwnerId = property.OwnerId,
                PropertyId = property.Id,
                Level = request.Floor,
                Label = PropertyLayoutHelper.GetDefaultFloorLabel(request.Floor)
            };
            _db.Floors.Add(floor);
            await _db.SaveChangesAsync(ct);
        }

        var bedCount = request.HasBeds ? (request.BedLabels is { Count: > 0 } ? request.BedLabels.Count : (request.BedCount ?? 1)) : 0;
        var upsertReq = new UpsertUnitRequest(
            request.Type,
            request.RoomNumber,
            request.HasBeds,
            bedCount,
            request.HasBeds ? request.BaseRent : null,
            request.BedRentOverrides,
            request.IsAc,
            request.HasAttachedBathroom,
            request.HasBalcony,
            request.SecurityDeposit,
            request.HasCommonBathroom,
            request.HasAcMeter,
            request.LastAcMeterReading);

        var result = await _setupService.CreateUnitAsync(floor.Id, upsertReq, ct);
        if (!result.Success)
        {
            return StatusCode(result.StatusCode, new { message = result.ErrorMessage });
        }

        var created = await GetRoom(result.Data!.Id);
        if (created.Result is OkObjectResult ok)
        {
            return CreatedAtAction(nameof(GetRoom), new { id = result.Data!.Id }, ok.Value);
        }
        return created;
    }

    [HttpPut("{id:int}")]
    [Authorize(Roles = "SuperAdmin,PgOwner")]
    public async Task<ActionResult<RoomMatrixDto>> UpdateRoom(int id, [FromBody] UpdateRoomRequest request, CancellationToken ct)
    {
        var existing = await _db.Units
            .Include(u => u.Floor)
            .Include(u => u.Beds)
            .FirstOrDefaultAsync(u => u.Id == id, ct);

        if (existing is null)
        {
            return NotFound(new { message = "Unit not found in your scope." });
        }

        if (existing.Floor.Level != request.Floor)
        {
            var targetFloor = await _db.Floors
                .FirstOrDefaultAsync(f => f.PropertyId == existing.PropertyId && f.Level == request.Floor, ct);
            if (targetFloor is null)
            {
                targetFloor = new Floor
                {
                    PgOwnerId = existing.PgOwnerId,
                    PropertyId = existing.PropertyId,
                    Level = request.Floor,
                    Label = PropertyLayoutHelper.GetDefaultFloorLabel(request.Floor)
                };
                _db.Floors.Add(targetFloor);
                await _db.SaveChangesAsync(ct);
            }
            existing.FloorId = targetFloor.Id;
            await _db.SaveChangesAsync(ct);
        }

        var bedCount = request.HasBeds ? (request.BedCount ?? Math.Max(1, existing.Beds.Count)) : 0;
        var upsertReq = new UpsertUnitRequest(
            request.Type,
            request.RoomNumber,
            request.HasBeds,
            bedCount,
            request.HasBeds && request.BaseRent > 0 ? request.BaseRent : null,
            request.BedRentOverrides,
            request.IsAc,
            request.HasAttachedBathroom,
            request.HasBalcony,
            request.SecurityDeposit,
            request.HasCommonBathroom,
            request.HasAcMeter ?? existing.HasAcMeter,
            request.LastAcMeterReading);

        var result = await _setupService.UpdateUnitAsync(id, upsertReq, ct);
        if (!result.Success)
        {
            return StatusCode(result.StatusCode, new { message = result.ErrorMessage });
        }

        return await GetRoom(id);
    }
}
