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
public class PropertiesController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ITenantContext _tenantContext;

    public PropertiesController(AppDbContext db, ITenantContext tenantContext)
    {
        _db = db;
        _tenantContext = tenantContext;
    }

    [HttpGet]
    public async Task<ActionResult<List<PropertySummaryDto>>> GetProperties()
    {
        var properties = await _db.PgProperties
            .AsNoTracking()
            .Include(p => p.Owner)
            .Include(p => p.Rooms)
            .Include(p => p.Beds)
            .OrderBy(p => p.Name)
            .Select(p => new PropertySummaryDto(
                p.Id,
                p.OwnerId,
                p.Owner.FullName,
                p.PropertyCode,
                p.Name,
                p.Address,
                p.City,
                p.Gstin,
                !string.IsNullOrWhiteSpace(p.RazorpayKeyId),
                p.Rooms.Count,
                p.Beds.Count,
                p.Beds.Count(b => b.Status == BedStatus.Available),
                p.Beds.Count(b => b.Status == BedStatus.Reserved),
                p.Beds.Count(b => b.Status == BedStatus.Occupied),
                p.Beds.Count(b => b.Status == BedStatus.Maintenance),
                p.CreatedAt))
            .ToListAsync();

        return Ok(properties);
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<PropertySummaryDto>> GetProperty(int id)
    {
        var property = await _db.PgProperties
            .AsNoTracking()
            .Include(p => p.Owner)
            .Include(p => p.Rooms)
            .Include(p => p.Beds)
            .Where(p => p.Id == id)
            .Select(p => new PropertySummaryDto(
                p.Id,
                p.OwnerId,
                p.Owner.FullName,
                p.PropertyCode,
                p.Name,
                p.Address,
                p.City,
                p.Gstin,
                !string.IsNullOrWhiteSpace(p.RazorpayKeyId),
                p.Rooms.Count,
                p.Beds.Count,
                p.Beds.Count(b => b.Status == BedStatus.Available),
                p.Beds.Count(b => b.Status == BedStatus.Reserved),
                p.Beds.Count(b => b.Status == BedStatus.Occupied),
                p.Beds.Count(b => b.Status == BedStatus.Maintenance),
                p.CreatedAt))
            .FirstOrDefaultAsync();

        if (property is null)
        {
            return NotFound(new { message = "Property not found in your scope." });
        }

        return Ok(property);
    }

    [HttpPost]
    [Authorize(Roles = "SuperAdmin,PgOwner")]
    public async Task<ActionResult<PropertySummaryDto>> CreateProperty([FromBody] CreatePropertyRequest request)
    {
        int ownerId;
        if (_tenantContext.IsSuperAdmin)
        {
            if (request.OwnerId.HasValue && _tenantContext.EffectiveOwnerId.HasValue &&
                request.OwnerId.Value != _tenantContext.EffectiveOwnerId.Value)
            {
                return BadRequest(new { message = "Body ownerId does not match target ownerId header/query parameter." });
            }

            var resolvedOwnerId = request.OwnerId ?? _tenantContext.EffectiveOwnerId;
            if (!resolvedOwnerId.HasValue)
            {
                return BadRequest(new { message = "Target ownerId is required when SuperAdmin creates a property." });
            }

            ownerId = resolvedOwnerId.Value;
        }
        else
        {
            ownerId = _tenantContext.CurrentUserId!.Value;
        }

        var owner = await _db.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == ownerId && u.Role == UserRole.PgOwner && u.IsActive);

        if (owner is null)
        {
            return BadRequest(new { message = "Target PgOwner does not exist or is inactive." });
        }

        var propertyCode = await GenerateUniquePropertyCodeAsync(request.PropertyCode, request.Name);

        var property = new PgProperty
        {
            OwnerId = ownerId,
            PropertyCode = propertyCode,
            Name = request.Name.Trim(),
            Address = request.Address.Trim(),
            City = request.City.Trim(),
            Gstin = request.Gstin?.Trim(),
            RazorpayKeyId = request.RazorpayKeyId?.Trim(),
            RazorpayKeySecret = request.RazorpayKeySecret?.Trim(),
            CreatedAt = DateTime.UtcNow
        };

        _db.PgProperties.Add(property);
        await _db.SaveChangesAsync();

        var dto = new PropertySummaryDto(
            property.Id,
            property.OwnerId,
            owner.FullName,
            property.PropertyCode,
            property.Name,
            property.Address,
            property.City,
            property.Gstin,
            !string.IsNullOrWhiteSpace(property.RazorpayKeyId),
            0, 0, 0, 0, 0, 0,
            property.CreatedAt);

        return CreatedAtAction(nameof(GetProperty), new { id = property.Id }, dto);
    }

    [HttpPut("{id:int}")]
    [Authorize(Roles = "SuperAdmin,PgOwner")]
    public async Task<ActionResult<PropertySummaryDto>> UpdateProperty(int id, [FromBody] UpdatePropertyRequest request)
    {
        var property = await _db.PgProperties
            .Include(p => p.Owner)
            .Include(p => p.Rooms)
            .Include(p => p.Beds)
            .FirstOrDefaultAsync(p => p.Id == id);

        if (property is null)
        {
            return NotFound(new { message = "Property not found in your scope." });
        }

        if (!string.IsNullOrWhiteSpace(request.PropertyCode))
        {
            var requestedCode = SanitizePropertyCode(request.PropertyCode);
            var codeInUse = await _db.PgProperties
                .IgnoreQueryFilters()
                .AnyAsync(p => p.Id != id && p.PropertyCode == requestedCode);
            if (codeInUse)
            {
                return Conflict(new { message = $"Property code '{requestedCode}' is already in use." });
            }
            property.PropertyCode = requestedCode;
        }

        property.Name = request.Name.Trim();
        property.Address = request.Address.Trim();
        property.City = request.City.Trim();
        property.Gstin = request.Gstin?.Trim();
        if (request.RazorpayKeyId is not null)
        {
            property.RazorpayKeyId = request.RazorpayKeyId.Trim();
        }
        if (request.RazorpayKeySecret is not null)
        {
            property.RazorpayKeySecret = request.RazorpayKeySecret.Trim();
        }

        await _db.SaveChangesAsync();

        return Ok(new PropertySummaryDto(
            property.Id,
            property.OwnerId,
            property.Owner.FullName,
            property.PropertyCode,
            property.Name,
            property.Address,
            property.City,
            property.Gstin,
            !string.IsNullOrWhiteSpace(property.RazorpayKeyId),
            property.Rooms.Count,
            property.Beds.Count,
            property.Beds.Count(b => b.Status == BedStatus.Available),
            property.Beds.Count(b => b.Status == BedStatus.Reserved),
            property.Beds.Count(b => b.Status == BedStatus.Occupied),
            property.Beds.Count(b => b.Status == BedStatus.Maintenance),
            property.CreatedAt));
    }

    private async Task<string> GenerateUniquePropertyCodeAsync(string? requestedCode, string propertyName)
    {
        var baseCode = SanitizePropertyCode(!string.IsNullOrWhiteSpace(requestedCode) ? requestedCode : propertyName);
        if (string.IsNullOrWhiteSpace(baseCode))
        {
            baseCode = "PG";
        }

        var candidate = baseCode;
        var suffix = 1;
        while (await _db.PgProperties.IgnoreQueryFilters().AnyAsync(p => p.PropertyCode == candidate))
        {
            var suffixStr = $"-{suffix++}";
            var maxPrefix = Math.Max(4, 32 - suffixStr.Length);
            candidate = $"{baseCode[..Math.Min(baseCode.Length, maxPrefix)]}{suffixStr}";
        }

        return candidate;
    }

    private static string SanitizePropertyCode(string raw)
    {
        var chars = raw.Trim().ToUpperInvariant()
            .Select(c => char.IsLetterOrDigit(c) ? c : '-')
            .ToArray();
        var collapsed = string.Join('-', new string(chars).Split('-', StringSplitOptions.RemoveEmptyEntries));
        return collapsed.Length > 26 ? collapsed[..26].TrimEnd('-') : collapsed;
    }
}
