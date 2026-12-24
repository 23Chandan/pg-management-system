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
    private readonly IPropertySetupService _setupService;
    private readonly IPropertySecretProtector _secretProtector;

    public PropertiesController(
        AppDbContext db,
        ITenantContext tenantContext,
        IPropertySetupService setupService,
        IPropertySecretProtector secretProtector)
    {
        _db = db;
        _tenantContext = tenantContext;
        _setupService = setupService;
        _secretProtector = secretProtector;
    }

    [HttpGet("/api/amenities")]
    public async Task<ActionResult<List<AmenityDto>>> GetAmenities(CancellationToken ct)
    {
        var list = await _setupService.GetAmenityCatalogAsync(ct: ct);
        return Ok(list);
    }

    [HttpGet]
    public async Task<ActionResult<List<PropertySummaryDto>>> GetProperties()
    {
        var properties = await _db.PgProperties
            .AsNoTracking()
            .Include(p => p.Owner)
            .Include(p => p.Floors)
            .Include(p => p.Units)
            .Include(p => p.Beds)
            .Include(p => p.PropertyAmenities)
                .ThenInclude(pa => pa.Amenity)
            .OrderBy(p => p.Name)
            .ToListAsync();

        var propIds = properties.Select(p => p.Id).ToList();
        var imageLookup = propIds.Count == 0
            ? new Dictionary<int, List<PropertyImageDto>>()
            : (await _db.PropertyImages
                .AsNoTracking()
                .Where(i => propIds.Contains(i.PropertyId))
                .OrderBy(i => i.SortOrder)
                .ThenBy(i => i.Id)
                .Select(i => new { i.PropertyId, i.Id, i.IsCover, i.SortOrder, i.FileName })
                .ToListAsync())
                .GroupBy(i => i.PropertyId)
                .ToDictionary(
                    g => g.Key,
                    g => g.Select(i => new PropertyImageDto(i.Id, $"/property-images/{i.Id}", i.IsCover, i.SortOrder, i.FileName)).ToList());

        return Ok(properties.Select(p => PropertySetupService.ToPropertySummaryDto(
            p,
            imageLookup.TryGetValue(p.Id, out var imgs) ? imgs : new List<PropertyImageDto>())).ToList());
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<PropertySummaryDto>> GetProperty(int id)
    {
        var property = await _db.PgProperties
            .AsNoTracking()
            .Include(p => p.Owner)
            .Include(p => p.Floors)
            .Include(p => p.Units)
            .Include(p => p.Beds)
            .Include(p => p.PropertyAmenities)
                .ThenInclude(pa => pa.Amenity)
            .FirstOrDefaultAsync(p => p.Id == id);

        if (property is null)
        {
            return NotFound(new { message = "Property not found in your scope." });
        }

        var images = await _db.PropertyImages
            .AsNoTracking()
            .Where(i => i.PropertyId == id)
            .OrderBy(i => i.SortOrder)
            .ThenBy(i => i.Id)
            .Select(i => new PropertyImageDto(i.Id, $"/property-images/{i.Id}", i.IsCover, i.SortOrder, i.FileName))
            .ToListAsync();

        return Ok(PropertySetupService.ToPropertySummaryDto(property, images));
    }

    [HttpPost]
    [Authorize(Roles = "SuperAdmin,PgOwner")]
    public async Task<ActionResult<PropertySummaryDto>> CreateProperty([FromBody] CreatePropertyRequest request, CancellationToken ct)
    {
        if (!PropertyLayoutHelper.TryNormalizePgType(request.PgType, out var normalizedPgType))
        {
            return BadRequest(new { message = "PG type must be Boys, Girls, or Co-living." });
        }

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
            .FirstOrDefaultAsync(u => u.Id == ownerId && u.Role == UserRole.PgOwner && u.IsActive, ct);

        if (owner is null)
        {
            return BadRequest(new { message = "Target PgOwner does not exist or is inactive." });
        }

        await using var tx = await _db.Database.BeginTransactionAsync(ct);

        var propertyCode = await GenerateUniquePropertyCodeAsync(request.PropertyCode, request.Name);

        var property = new PgProperty
        {
            OwnerId = ownerId,
            PropertyCode = propertyCode,
            Name = request.Name.Trim(),
            PgType = normalizedPgType,
            Address = request.Address.Trim(),
            City = (request.City ?? string.Empty).Trim(),
            Latitude = request.Latitude,
            Longitude = request.Longitude,
            Gstin = request.Gstin?.Trim(),
            RazorpayKeyId = request.RazorpayKeyId?.Trim(),
            RazorpayKeySecret = _secretProtector.Protect(request.RazorpayKeySecret),
            RazorpayWebhookSecret = _secretProtector.Protect(request.RazorpayWebhookSecret),
            CashfreeAppId = request.CashfreeAppId?.Trim(),
            CashfreeSecretKey = _secretProtector.Protect(request.CashfreeSecretKey),
            CashfreeWebhookSecret = _secretProtector.Protect(request.CashfreeWebhookSecret),
            HouseRules = string.IsNullOrWhiteSpace(request.HouseRules) ? null : request.HouseRules.Trim(),
            CreatedAt = DateTime.UtcNow
        };

        _db.PgProperties.Add(property);
        await _db.SaveChangesAsync(ct);

        await _setupService.SyncPropertyAmenitiesAsync(property, request.AmenityIds, request.CustomAmenities, ct);

        if (request.NewPhotos is { Count: > 0 })
        {
            var imgRes = await _setupService.SyncPropertyImagesAsync(property, keepImageIds: null, request.NewPhotos, isCreate: true, ct);
            if (!imgRes.Success)
            {
                await tx.RollbackAsync(ct);
                return StatusCode(imgRes.StatusCode, new { message = imgRes.ErrorMessage });
            }
        }

        await tx.CommitAsync(ct);

        var created = await _db.PgProperties
            .AsNoTracking()
            .Include(p => p.Owner)
            .Include(p => p.Floors)
            .Include(p => p.Units)
            .Include(p => p.Beds)
            .Include(p => p.PropertyAmenities)
                .ThenInclude(pa => pa.Amenity)
            .Include(p => p.Images)
            .FirstAsync(p => p.Id == property.Id, ct);

        var dto = PropertySetupService.ToPropertySummaryDto(created);
        return CreatedAtAction(nameof(GetProperty), new { id = property.Id }, dto);
    }

    [HttpPut("{id:int}")]
    [Authorize(Roles = "SuperAdmin,PgOwner")]
    public async Task<ActionResult<PropertySummaryDto>> UpdateProperty(int id, [FromBody] UpdatePropertyRequest request, CancellationToken ct)
    {
        if (!PropertyLayoutHelper.TryNormalizePgType(request.PgType, out var normalizedPgType))
        {
            return BadRequest(new { message = "PG type must be Boys, Girls, or Co-living." });
        }

        var property = await _db.PgProperties
            .Include(p => p.Owner)
            .FirstOrDefaultAsync(p => p.Id == id, ct);

        if (property is null)
        {
            return NotFound(new { message = "Property not found in your scope." });
        }

        await using var tx = await _db.Database.BeginTransactionAsync(ct);

        if (!string.IsNullOrWhiteSpace(request.PropertyCode))
        {
            var requestedCode = SanitizePropertyCode(request.PropertyCode);
            var codeInUse = await _db.PgProperties
                .IgnoreQueryFilters()
                .AnyAsync(p => p.Id != id && p.PropertyCode == requestedCode, ct);
            if (codeInUse)
            {
                return Conflict(new { message = $"Property code '{requestedCode}' is already in use." });
            }
            property.PropertyCode = requestedCode;
        }

        property.Name = request.Name.Trim();
        property.PgType = normalizedPgType;
        property.Address = request.Address.Trim();
        if (request.City is not null)
        {
            property.City = request.City.Trim();
        }
        property.Latitude = request.Latitude;
        property.Longitude = request.Longitude;
        property.Gstin = request.Gstin?.Trim();
        if (request.RazorpayKeyId is not null)
        {
            property.RazorpayKeyId = request.RazorpayKeyId.Trim();
        }
        if (request.RazorpayKeySecret is not null)
        {
            property.RazorpayKeySecret = _secretProtector.Protect(request.RazorpayKeySecret);
        }
        if (request.RazorpayWebhookSecret is not null)
        {
            property.RazorpayWebhookSecret = _secretProtector.Protect(request.RazorpayWebhookSecret);
        }
        if (request.CashfreeAppId is not null)
        {
            property.CashfreeAppId = request.CashfreeAppId.Trim();
        }
        if (request.CashfreeSecretKey is not null)
        {
            property.CashfreeSecretKey = _secretProtector.Protect(request.CashfreeSecretKey);
        }
        if (request.CashfreeWebhookSecret is not null)
        {
            property.CashfreeWebhookSecret = _secretProtector.Protect(request.CashfreeWebhookSecret);
        }
        if (request.HouseRules is not null)
        {
            property.HouseRules = string.IsNullOrWhiteSpace(request.HouseRules) ? null : request.HouseRules.Trim();
        }

        await _db.SaveChangesAsync(ct);

        if (request.AmenityIds is not null || request.CustomAmenities is not null)
        {
            await _setupService.SyncPropertyAmenitiesAsync(property, request.AmenityIds, request.CustomAmenities, ct);
        }

        if (request.KeepImageIds is not null || request.NewPhotos is { Count: > 0 })
        {
            var imgRes = await _setupService.SyncPropertyImagesAsync(property, request.KeepImageIds, request.NewPhotos, isCreate: false, ct);
            if (!imgRes.Success)
            {
                await tx.RollbackAsync(ct);
                return StatusCode(imgRes.StatusCode, new { message = imgRes.ErrorMessage });
            }
        }

        await tx.CommitAsync(ct);

        var updated = await _db.PgProperties
            .AsNoTracking()
            .Include(p => p.Owner)
            .Include(p => p.Floors)
            .Include(p => p.Units)
            .Include(p => p.Beds)
            .Include(p => p.PropertyAmenities)
                .ThenInclude(pa => pa.Amenity)
            .Include(p => p.Images)
            .FirstAsync(p => p.Id == id, ct);

        return Ok(PropertySetupService.ToPropertySummaryDto(updated));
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
