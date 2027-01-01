using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PgManagement.Api.Data;
using PgManagement.Api.Domain.Entities;
using PgManagement.Api.Services;

namespace PgManagement.Api.Controllers;

[ApiController]
[Route("api/ac-meters")]
[Authorize(Roles = "SuperAdmin,PgOwner,PgManager")]
public class AcMeterController : ControllerBase
{
    private static readonly HashSet<string> AllowedReadingTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "CheckIn",
        "CheckOut",
        "MonthlyBilling"
    };

    private readonly AppDbContext _db;
    private readonly ITenantContext _tenantContext;

    public AcMeterController(AppDbContext db, ITenantContext tenantContext)
    {
        _db = db;
        _tenantContext = tenantContext;
    }

    public record AcMeterRoomDto(
        int RoomId,
        int PropertyId,
        string PropertyName,
        string RoomNumber,
        string FloorLabel,
        decimal LastAcMeterReading,
        decimal AcElectricityRatePerUnit,
        int ActiveGuestsCount,
        List<string> ActiveGuestNames,
        DateOnly? LastReadingDate,
        string? LastReadingType);

    public record AcMeterReadingDto(
        int Id,
        int PropertyId,
        string PropertyName,
        int RoomId,
        string RoomNumber,
        DateOnly ReadingDate,
        decimal PreviousReading,
        decimal CurrentReading,
        decimal ConsumedUnits,
        decimal RatePerUnit,
        decimal TotalBillAmount,
        string ReadingType,
        string RecordedByUserName,
        DateTime CreatedAt);

    public record RecordAcMeterReadingRequest(
        int RoomId,
        DateOnly ReadingDate,
        decimal CurrentReading,
        string ReadingType = "MonthlyBilling");

    [HttpGet("rooms")]
    public async Task<ActionResult<List<AcMeterRoomDto>>> GetAcMeterRooms(
        [FromQuery] int? propertyId,
        CancellationToken ct)
    {
        var query = _db.Units
            .AsNoTracking()
            .Where(u => u.HasAcMeter);

        if (propertyId.HasValue)
        {
            query = query.Where(u => u.PropertyId == propertyId.Value);
        }

        var units = await query
            .Include(u => u.Property)
                .ThenInclude(p => p.PaymentSettings)
            .Include(u => u.Floor)
            .Include(u => u.Beds)
                .ThenInclude(b => b.GuestStays.Where(s => s.IsActive && s.CheckOutDate == null))
                    .ThenInclude(s => s.GuestUser)
            .OrderBy(u => u.Property.Name)
            .ThenBy(u => u.Floor.Level)
            .ThenBy(u => u.Name)
            .ToListAsync(ct);

        var unitIds = units.Select(u => u.Id).ToList();
        var latestReadings = await _db.AcMeterReadings
            .AsNoTracking()
            .Where(r => unitIds.Contains(r.RoomId))
            .OrderByDescending(r => r.ReadingDate)
            .ThenByDescending(r => r.CreatedAt)
            .ToListAsync(ct);

        var latestByRoom = latestReadings
            .GroupBy(r => r.RoomId)
            .ToDictionary(g => g.Key, g => g.First());

        var result = units.Select(u =>
        {
            var activeGuests = u.Beds
                .SelectMany(b => b.GuestStays)
                .Where(s => s.IsActive && s.CheckOutDate == null)
                .Select(s => s.GuestUser?.FullName ?? "Guest")
                .ToList();

            latestByRoom.TryGetValue(u.Id, out var latest);
            var rate = u.Property.PaymentSettings?.AcElectricityRatePerUnit ?? 0m;

            return new AcMeterRoomDto(
                u.Id,
                u.PropertyId,
                u.Property.Name,
                u.Name,
                u.Floor.Label,
                u.LastAcMeterReading,
                rate,
                activeGuests.Count,
                activeGuests,
                latest?.ReadingDate,
                latest?.ReadingType);
        }).ToList();

        return Ok(result);
    }

    [HttpGet("readings")]
    public async Task<ActionResult<List<AcMeterReadingDto>>> GetReadings(
        [FromQuery] int? propertyId,
        [FromQuery] int? roomId,
        CancellationToken ct)
    {
        var query = _db.AcMeterReadings
            .AsNoTracking()
            .Include(r => r.Property)
            .Include(r => r.Room)
            .AsQueryable();

        if (propertyId.HasValue)
        {
            query = query.Where(r => r.PropertyId == propertyId.Value);
        }

        if (roomId.HasValue)
        {
            query = query.Where(r => r.RoomId == roomId.Value);
        }

        var readings = await query
            .OrderByDescending(r => r.ReadingDate)
            .ThenByDescending(r => r.CreatedAt)
            .Take(50)
            .Select(r => new AcMeterReadingDto(
                r.Id,
                r.PropertyId,
                r.Property.Name,
                r.RoomId,
                r.Room.Name,
                r.ReadingDate,
                r.PreviousReading,
                r.CurrentReading,
                r.ConsumedUnits,
                r.RatePerUnit,
                r.TotalBillAmount,
                r.ReadingType,
                r.RecordedByUserName,
                r.CreatedAt))
            .ToListAsync(ct);

        return Ok(readings);
    }

    [HttpPost("readings")]
    public async Task<ActionResult<AcMeterReadingDto>> RecordReading(
        [FromBody] RecordAcMeterReadingRequest request,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.ReadingType) ||
            !AllowedReadingTypes.Contains(request.ReadingType.Trim()))
        {
            return BadRequest(new { message = "ReadingType must be CheckIn, CheckOut, or MonthlyBilling." });
        }

        var unit = await _db.Units
            .Include(u => u.Property)
                .ThenInclude(p => p.PaymentSettings)
            .FirstOrDefaultAsync(u => u.Id == request.RoomId, ct);

        if (unit is null)
        {
            return NotFound(new { message = "Room not found in your scope." });
        }

        if (!unit.HasAcMeter)
        {
            return BadRequest(new { message = $"Room '{unit.Name}' does not have an AC meter enabled." });
        }

        if (request.CurrentReading < unit.LastAcMeterReading)
        {
            return BadRequest(new
            {
                message = $"Current reading ({request.CurrentReading:0.##}) cannot be less than previous reading ({unit.LastAcMeterReading:0.##})."
            });
        }

        var rate = unit.Property.PaymentSettings?.AcElectricityRatePerUnit ?? 0m;
        var previous = unit.LastAcMeterReading;
        var current = Math.Round(request.CurrentReading, 2, MidpointRounding.AwayFromZero);
        var consumed = Math.Round(current - previous, 2, MidpointRounding.AwayFromZero);
        var totalBill = Math.Round(consumed * rate, 2, MidpointRounding.AwayFromZero);

        var userId = _tenantContext.CurrentUserId ?? 0;
        var userName = await _db.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => u.FullName)
            .FirstOrDefaultAsync(ct) ?? "Staff";

        var readingType = AllowedReadingTypes.First(t => string.Equals(t, request.ReadingType.Trim(), StringComparison.OrdinalIgnoreCase));

        var entity = new AcMeterReading
        {
            PgOwnerId = unit.PgOwnerId,
            PropertyId = unit.PropertyId,
            RoomId = unit.Id,
            ReadingDate = request.ReadingDate,
            PreviousReading = previous,
            CurrentReading = current,
            ConsumedUnits = consumed,
            RatePerUnit = rate,
            TotalBillAmount = totalBill,
            ReadingType = readingType,
            RecordedByUserId = userId,
            RecordedByUserName = userName,
            CreatedAt = DateTime.UtcNow
        };

        unit.LastAcMeterReading = current;
        _db.AcMeterReadings.Add(entity);
        await _db.SaveChangesAsync(ct);

        var dto = new AcMeterReadingDto(
            entity.Id,
            entity.PropertyId,
            unit.Property.Name,
            entity.RoomId,
            unit.Name,
            entity.ReadingDate,
            entity.PreviousReading,
            entity.CurrentReading,
            entity.ConsumedUnits,
            entity.RatePerUnit,
            entity.TotalBillAmount,
            entity.ReadingType,
            entity.RecordedByUserName,
            entity.CreatedAt);

        return CreatedAtAction(nameof(GetReadings), new { propertyId = entity.PropertyId, roomId = entity.RoomId }, dto);
    }
}
