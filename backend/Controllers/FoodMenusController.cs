using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PgManagement.Api.Data;
using PgManagement.Api.Domain.Entities;
using PgManagement.Api.DTOs;
using PgManagement.Api.Services;

namespace PgManagement.Api.Controllers;

[ApiController]
[Route("api/food-menus")]
[Authorize]
public class FoodMenusController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ITenantContext _tenantContext;

    public FoodMenusController(AppDbContext db, ITenantContext tenantContext)
    {
        _db = db;
        _tenantContext = tenantContext;
    }

    [HttpGet]
    public async Task<ActionResult<List<FoodMenuDto>>> GetMenus([FromQuery] int? propertyId = null)
    {
        if (propertyId.HasValue &&
            _tenantContext.RestrictToAssignedProperties &&
            !_tenantContext.AssignedPropertyIds.Contains(propertyId.Value))
        {
            return Forbid();
        }

        var query = _db.FoodMenus
            .AsNoTracking()
            .Include(fm => fm.Property)
            .AsQueryable();

        if (propertyId.HasValue)
        {
            query = query.Where(fm => fm.PropertyId == propertyId.Value);
        }

        var items = await query.ToListAsync();
        var ordered = items
            .OrderBy(fm => fm.Property.Name)
            .ThenBy(fm => fm.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)fm.DayOfWeek)
            .Select(fm => new FoodMenuDto(
                fm.Id,
                fm.PropertyId,
                fm.Property.Name,
                fm.DayOfWeek,
                fm.Breakfast,
                fm.Lunch,
                fm.Dinner,
                fm.UpdatedAt))
            .ToList();

        return Ok(ordered);
    }

    [HttpPut]
    [Authorize(Roles = "SuperAdmin,PgOwner,PgManager")]
    public async Task<ActionResult<FoodMenuDto>> UpsertMenu([FromBody] UpsertFoodMenuRequest request)
    {
        var property = await _db.PgProperties
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == request.PropertyId);

        if (property is null)
        {
            return NotFound(new { message = "Property not found in your scope." });
        }

        var existing = await _db.FoodMenus
            .FirstOrDefaultAsync(fm => fm.PropertyId == property.Id && fm.DayOfWeek == request.DayOfWeek);

        if (existing is not null)
        {
            existing.Breakfast = request.Breakfast.Trim();
            existing.Lunch = request.Lunch.Trim();
            existing.Dinner = request.Dinner.Trim();
            existing.UpdatedAt = DateTime.UtcNow;
        }
        else
        {
            existing = new FoodMenu
            {
                PgOwnerId = property.OwnerId,
                PropertyId = property.Id,
                DayOfWeek = request.DayOfWeek,
                Breakfast = request.Breakfast.Trim(),
                Lunch = request.Lunch.Trim(),
                Dinner = request.Dinner.Trim(),
                UpdatedAt = DateTime.UtcNow
            };
            _db.FoodMenus.Add(existing);
        }

        await _db.SaveChangesAsync();

        return Ok(new FoodMenuDto(
            existing.Id,
            existing.PropertyId,
            property.Name,
            existing.DayOfWeek,
            existing.Breakfast,
            existing.Lunch,
            existing.Dinner,
            existing.UpdatedAt));
    }
}
