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
public class ElectricityController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ITenantContext _tenantContext;
    private readonly IRentCalculationService _rentService;

    public ElectricityController(
        AppDbContext db,
        ITenantContext tenantContext,
        IRentCalculationService rentService)
    {
        _db = db;
        _tenantContext = tenantContext;
        _rentService = rentService;
    }

    [HttpGet]
    public async Task<ActionResult<List<ElectricityReadingDto>>> GetReadings(
        [FromQuery] int? propertyId = null,
        [FromQuery] int? roomId = null,
        [FromQuery] string? billingMonth = null)
    {
        if (propertyId.HasValue &&
            _tenantContext.RestrictToAssignedProperties &&
            !_tenantContext.AssignedPropertyIds.Contains(propertyId.Value))
        {
            return Forbid();
        }

        var query = _db.ElectricityReadings
            .AsNoTracking()
            .Include(er => er.Property)
            .Include(er => er.Room)
            .AsQueryable();

        if (propertyId.HasValue)
        {
            query = query.Where(er => er.PropertyId == propertyId.Value);
        }

        if (roomId.HasValue)
        {
            query = query.Where(er => er.RoomId == roomId.Value);
        }

        if (!string.IsNullOrWhiteSpace(billingMonth))
        {
            query = query.Where(er => er.BillingMonth == billingMonth.Trim());
        }

        var readings = await query
            .OrderByDescending(er => er.BillingMonth)
            .ThenBy(er => er.Property.Name)
            .ThenBy(er => er.Room.RoomNumber)
            .ToListAsync();

        return Ok(readings.Select(er => new ElectricityReadingDto(
            er.Id,
            er.PgOwnerId,
            er.PropertyId,
            er.Property.Name,
            er.RoomId,
            er.Room.RoomNumber,
            er.BillingMonth,
            er.PreviousReading,
            er.CurrentReading,
            er.CurrentReading - er.PreviousReading,
            er.RatePerUnit,
            er.TotalBill,
            er.SplitPerTenant,
            er.ActiveTenantsCount,
            0,
            er.RecordedAt)).ToList());
    }

    [HttpPost]
    public async Task<ActionResult<ElectricityReadingDto>> RecordReading([FromBody] RecordElectricityReadingRequest request)
    {
        if (request.CurrentReading < request.PreviousReading)
        {
            return BadRequest(new { message = "Current reading cannot be less than previous reading." });
        }

        if (!_rentService.TryParseBillingMonth(request.BillingMonth, out _, out _))
        {
            return BadRequest(new { message = "BillingMonth must be in YYYY-MM format." });
        }

        var room = await _db.Rooms
            .Include(r => r.Property)
            .FirstOrDefaultAsync(r => r.Id == request.RoomId);

        if (room is null)
        {
            return NotFound(new { message = "Room not found in your scope." });
        }

        await using var transaction = await _db.Database.BeginTransactionAsync();

        var billingMonth = request.BillingMonth.Trim();
        var activeStayIds = await _db.GuestStays
            .Where(s => s.Bed != null && s.Bed.RoomId == room.Id && s.IsActive)
            .Select(s => s.Id)
            .ToListAsync();

        var tenantCount = activeStayIds.Count;
        var unitsConsumed = Math.Round(request.CurrentReading - request.PreviousReading, 2, MidpointRounding.AwayFromZero);
        var totalBill = Math.Round(unitsConsumed * request.RatePerUnit, 2, MidpointRounding.AwayFromZero);
        var splitPerTenant = tenantCount > 0
            ? Math.Round(totalBill / tenantCount, 2, MidpointRounding.AwayFromZero)
            : totalBill;

        var existing = await _db.ElectricityReadings
            .FirstOrDefaultAsync(er => er.RoomId == room.Id && er.BillingMonth == billingMonth);

        decimal previousSplit = existing?.SplitPerTenant ?? 0m;
        decimal delta = splitPerTenant - previousSplit;

        ElectricityReading reading;
        if (existing is not null)
        {
            existing.PreviousReading = request.PreviousReading;
            existing.CurrentReading = request.CurrentReading;
            existing.RatePerUnit = request.RatePerUnit;
            existing.TotalBill = totalBill;
            existing.SplitPerTenant = splitPerTenant;
            existing.ActiveTenantsCount = tenantCount;
            existing.RecordedByUserId = _tenantContext.CurrentUserId!.Value;
            existing.RecordedAt = DateTime.UtcNow;
            reading = existing;
        }
        else
        {
            reading = new ElectricityReading
            {
                PgOwnerId = room.PgOwnerId,
                PropertyId = room.PropertyId,
                RoomId = room.Id,
                BillingMonth = billingMonth,
                PreviousReading = request.PreviousReading,
                CurrentReading = request.CurrentReading,
                RatePerUnit = request.RatePerUnit,
                TotalBill = totalBill,
                SplitPerTenant = splitPerTenant,
                ActiveTenantsCount = tenantCount,
                RecordedByUserId = _tenantContext.CurrentUserId!.Value,
                RecordedAt = DateTime.UtcNow
            };
            _db.ElectricityReadings.Add(reading);
        }

        // Automatically add per-tenant share (or delta if updating) to existing unpaid/partial/overdue invoices for this room & month
        var invoices = await _db.RentInvoices
            .Include(i => i.Stay)
                .ThenInclude(s => s.Bed)
            .Where(i =>
                i.BillingMonth == billingMonth &&
                i.Stay.Bed != null &&
                i.Stay.Bed.RoomId == room.Id &&
                i.Status != InvoiceStatus.Paid)
            .ToListAsync();

        var updatedCount = 0;
        var today = _rentService.GetBillingToday();
        foreach (var inv in invoices)
        {
            inv.ElectricityCharges = Math.Max(0m, Math.Round(inv.ElectricityCharges + delta, 2, MidpointRounding.AwayFromZero));
            inv.TotalAmount = _rentService.CalculateInvoiceTotal(
                inv.BaseRent,
                inv.ElectricityCharges,
                inv.OtherCharges,
                inv.LateFee,
                inv.Discount);
            inv.Status = _rentService.ComputeInvoiceStatus(inv.TotalAmount, inv.AmountPaid, inv.DueDate, today);
            updatedCount++;
        }

        await _db.SaveChangesAsync();
        await transaction.CommitAsync();

        return Ok(new ElectricityReadingDto(
            reading.Id,
            reading.PgOwnerId,
            reading.PropertyId,
            room.Property.Name,
            reading.RoomId,
            room.RoomNumber,
            reading.BillingMonth,
            reading.PreviousReading,
            reading.CurrentReading,
            unitsConsumed,
            reading.RatePerUnit,
            reading.TotalBill,
            reading.SplitPerTenant,
            reading.ActiveTenantsCount,
            updatedCount,
            reading.RecordedAt));
    }
}
