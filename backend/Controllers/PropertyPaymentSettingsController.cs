using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PgManagement.Api.Data;
using PgManagement.Api.Domain.Entities;
using PgManagement.Api.DTOs;
using PgManagement.Api.Services;

namespace PgManagement.Api.Controllers;

[ApiController]
[Route("api/properties/{propertyId:int}/payment-settings")]
[Authorize(Roles = "SuperAdmin,PgOwner,PgManager")]
public class PropertyPaymentSettingsController : ControllerBase
{
    private const long MaxQrFileBytes = 5 * 1024 * 1024;
    private static readonly HashSet<string> AllowedQrContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "image/png",
        "image/jpeg",
        "image/jpg",
        "image/webp"
    };

    private static readonly HashSet<string> AllowedPolicies = new(StringComparer.OrdinalIgnoreCase)
    {
        "Refundable",
        "PartiallyRefundable",
        "NonRefundable"
    };

    private readonly AppDbContext _db;
    private readonly ITenantContext _tenantContext;
    private readonly IWebHostEnvironment _env;
    private readonly IPropertySecretProtector _secretProtector;

    public PropertyPaymentSettingsController(
        AppDbContext db,
        ITenantContext tenantContext,
        IWebHostEnvironment env,
        IPropertySecretProtector secretProtector)
    {
        _db = db;
        _tenantContext = tenantContext;
        _env = env;
        _secretProtector = secretProtector;
    }

    [HttpGet]
    public async Task<ActionResult<PropertyPaymentSettingsDto>> Get(int propertyId, CancellationToken ct)
    {
        if (_tenantContext.RestrictToAssignedProperties &&
            !_tenantContext.AssignedPropertyIds.Contains(propertyId))
        {
            return Forbid();
        }

        var property = await _db.PgProperties
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == propertyId, ct);

        if (property is null)
        {
            return NotFound(new { message = "Property not found in your scope." });
        }

        var settings = await _db.PropertyPaymentSettings
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.PropertyId == propertyId, ct);

        return Ok(ToDto(property, settings));
    }

    [HttpPut]
    [Authorize(Roles = "SuperAdmin,PgOwner")]
    public async Task<ActionResult<PropertyPaymentSettingsDto>> Put(
        int propertyId,
        [FromBody] UpdatePropertyPaymentSettingsRequest request,
        CancellationToken ct)
    {
        var property = await _db.PgProperties
            .FirstOrDefaultAsync(p => p.Id == propertyId, ct);

        if (property is null)
        {
            return NotFound(new { message = "Property not found in your scope." });
        }

        var policy = NormalizePolicy(request.DepositRefundPolicy);
        if (policy is null)
        {
            return BadRequest(new { message = "DepositRefundPolicy must be Refundable, PartiallyRefundable, or NonRefundable." });
        }

        if (!request.EnableCashfree && !request.EnableDirectUpi && !request.EnableCash)
        {
            return BadRequest(new { message = "At least one payment mode (Cashfree, Direct UPI, or Cash) must be enabled." });
        }

        var settings = await _db.PropertyPaymentSettings
            .FirstOrDefaultAsync(s => s.PropertyId == propertyId, ct);

        if (settings is null)
        {
            settings = new PropertyPaymentSettings
            {
                PgOwnerId = property.OwnerId,
                PropertyId = property.Id
            };
            _db.PropertyPaymentSettings.Add(settings);
        }

        settings.DepositRefundPolicy = policy;
        settings.DepositPolicyNote = string.IsNullOrWhiteSpace(request.DepositPolicyNote)
            ? null
            : request.DepositPolicyNote.Trim();
        settings.EnableCashfree = request.EnableCashfree;
        settings.EnableDirectUpi = request.EnableDirectUpi;
        settings.EnableCash = request.EnableCash;
        settings.UpiId = string.IsNullOrWhiteSpace(request.UpiId) ? null : request.UpiId.Trim();
        settings.UpiMobileNumber = string.IsNullOrWhiteSpace(request.UpiMobileNumber) ? null : request.UpiMobileNumber.Trim();
        settings.BankAccountHolderName = string.IsNullOrWhiteSpace(request.BankAccountHolderName) ? null : request.BankAccountHolderName.Trim();
        if (!string.IsNullOrWhiteSpace(request.UpiQrImageUrl))
        {
            settings.UpiQrImageUrl = request.UpiQrImageUrl.Trim();
        }
        if (request.AcElectricityRatePerUnit.HasValue)
        {
            if (request.AcElectricityRatePerUnit.Value < 0m)
            {
                return BadRequest(new { message = "AC electricity rate per unit cannot be negative." });
            }
            settings.AcElectricityRatePerUnit = Math.Round(request.AcElectricityRatePerUnit.Value, 2, MidpointRounding.AwayFromZero);
        }
        settings.UpdatedAt = DateTime.UtcNow;

        if (request.HouseRules is not null)
        {
            property.HouseRules = string.IsNullOrWhiteSpace(request.HouseRules) ? null : request.HouseRules.Trim();
        }
        if (request.Gstin is not null)
        {
            property.Gstin = string.IsNullOrWhiteSpace(request.Gstin) ? null : request.Gstin.Trim().ToUpperInvariant();
        }
        if (request.CashfreeAppId is not null)
        {
            property.CashfreeAppId = string.IsNullOrWhiteSpace(request.CashfreeAppId) ? null : request.CashfreeAppId.Trim();
        }
        if (!string.IsNullOrWhiteSpace(request.CashfreeSecretKey))
        {
            property.CashfreeSecretKey = _secretProtector.Protect(request.CashfreeSecretKey.Trim());
        }
        if (!string.IsNullOrWhiteSpace(request.CashfreeWebhookSecret))
        {
            property.CashfreeWebhookSecret = _secretProtector.Protect(request.CashfreeWebhookSecret.Trim());
        }
        if (request.RazorpayKeyId is not null)
        {
            property.RazorpayKeyId = string.IsNullOrWhiteSpace(request.RazorpayKeyId) ? null : request.RazorpayKeyId.Trim();
        }
        if (!string.IsNullOrWhiteSpace(request.RazorpayKeySecret))
        {
            property.RazorpayKeySecret = _secretProtector.Protect(request.RazorpayKeySecret.Trim());
        }
        if (!string.IsNullOrWhiteSpace(request.RazorpayWebhookSecret))
        {
            property.RazorpayWebhookSecret = _secretProtector.Protect(request.RazorpayWebhookSecret.Trim());
        }

        await _db.SaveChangesAsync(ct);

        return Ok(ToDto(property, settings));
    }

    [HttpPost("qr")]
    [Authorize(Roles = "SuperAdmin,PgOwner")]
    [RequestSizeLimit(MaxQrFileBytes)]
    public async Task<ActionResult<PropertyPaymentSettingsDto>> UploadQr(
        int propertyId,
        IFormFile file,
        CancellationToken ct)
    {
        var property = await _db.PgProperties
            .FirstOrDefaultAsync(p => p.Id == propertyId, ct);

        if (property is null)
        {
            return NotFound(new { message = "Property not found in your scope." });
        }

        if (file is null || file.Length == 0)
        {
            return BadRequest(new { message = "Please select a PNG, JPEG, or WebP QR code image." });
        }

        if (file.Length > MaxQrFileBytes)
        {
            return BadRequest(new { message = "QR code image must be 5 MB or smaller." });
        }

        if (!AllowedQrContentTypes.Contains(file.ContentType))
        {
            return BadRequest(new { message = "Only PNG, JPEG, or WebP images are supported for the UPI QR code." });
        }

        await using var ms = new MemoryStream();
        await file.CopyToAsync(ms, ct);
        var imageBytes = ms.ToArray();

        var settings = await _db.PropertyPaymentSettings
            .FirstOrDefaultAsync(s => s.PropertyId == propertyId, ct);

        if (settings is null)
        {
            settings = new PropertyPaymentSettings
            {
                PgOwnerId = property.OwnerId,
                PropertyId = property.Id
            };
            _db.PropertyPaymentSettings.Add(settings);
        }

        settings.UpiQrImageData = imageBytes;
        settings.UpiQrContentType = file.ContentType.ToLowerInvariant();
        settings.UpiQrImageUrl = $"/api/properties/{propertyId}/payment-settings/qr?v={DateTimeOffset.UtcNow.ToUnixTimeSeconds()}";
        settings.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);

        return Ok(ToDto(property, settings));
    }

    [HttpGet("qr")]
    [AllowAnonymous]
    public async Task<IActionResult> GetQr(int propertyId, CancellationToken ct)
    {
        var meta = await _db.PropertyPaymentSettings
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(s => s.PropertyId == propertyId)
            .Select(s => new
            {
                s.Id,
                s.UpdatedAt,
                s.UpiQrContentType,
                HasQr = s.UpiQrImageData != null && s.UpiQrImageData.Length > 0
            })
            .FirstOrDefaultAsync(ct);

        if (meta is null || !meta.HasQr)
        {
            return NotFound();
        }

        var etag = $"\"qr-{meta.Id}-{meta.UpdatedAt.Ticks}\"";
        Response.Headers.CacheControl = "public, max-age=86400";
        Response.Headers.ETag = etag;

        if (Request.Headers.IfNoneMatch.Any(v => string.Equals(v?.Trim(), etag, StringComparison.Ordinal)))
        {
            return StatusCode(StatusCodes.Status304NotModified);
        }

        var imageData = await _db.PropertyPaymentSettings
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(s => s.PropertyId == propertyId)
            .Select(s => s.UpiQrImageData)
            .FirstOrDefaultAsync(ct);

        if (imageData is null || imageData.Length == 0)
        {
            return NotFound();
        }

        return File(imageData, meta.UpiQrContentType ?? "image/png");
    }

    [HttpPatch("ac-rate")]
    [Authorize(Roles = "SuperAdmin,PgOwner,PgManager")]
    public async Task<ActionResult<PropertyPaymentSettingsDto>> UpdateAcRate(
        int propertyId,
        [FromBody] UpdateAcRateRequest request,
        CancellationToken ct)
    {
        if (_tenantContext.RestrictToAssignedProperties &&
            !_tenantContext.AssignedPropertyIds.Contains(propertyId))
        {
            return Forbid();
        }

        if (request.AcElectricityRatePerUnit < 0m)
        {
            return BadRequest(new { message = "AC electricity rate per unit cannot be negative." });
        }

        var property = await _db.PgProperties
            .FirstOrDefaultAsync(p => p.Id == propertyId, ct);

        if (property is null)
        {
            return NotFound(new { message = "Property not found in your scope." });
        }

        var settings = await _db.PropertyPaymentSettings
            .FirstOrDefaultAsync(s => s.PropertyId == propertyId, ct);

        if (settings is null)
        {
            settings = new PropertyPaymentSettings
            {
                PgOwnerId = property.OwnerId,
                PropertyId = property.Id
            };
            _db.PropertyPaymentSettings.Add(settings);
        }

        settings.AcElectricityRatePerUnit = Math.Round(request.AcElectricityRatePerUnit, 2, MidpointRounding.AwayFromZero);
        settings.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);

        return Ok(ToDto(property, settings));
    }

    public static PropertyPaymentSettingsDto ToDto(PgProperty property, PropertyPaymentSettings? settings) =>
        new(
            property.Id,
            property.Name,
            settings?.DepositRefundPolicy ?? "Refundable",
            settings?.DepositPolicyNote,
            settings?.EnableCashfree ?? true,
            settings?.EnableDirectUpi ?? false,
            settings?.EnableCash ?? true,
            settings?.UpiId,
            settings?.UpiMobileNumber,
            settings?.BankAccountHolderName,
            settings?.UpiQrImageUrl,
            settings?.UpdatedAt,
            property.HouseRules,
            property.Gstin,
            property.CashfreeAppId,
            !string.IsNullOrWhiteSpace(property.CashfreeAppId) && !string.IsNullOrWhiteSpace(property.CashfreeSecretKey),
            property.RazorpayKeyId,
            !string.IsNullOrWhiteSpace(property.RazorpayKeyId) && !string.IsNullOrWhiteSpace(property.RazorpayKeySecret),
            settings?.AcElectricityRatePerUnit ?? 0m);

    private static string? NormalizePolicy(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "Refundable";
        var trimmed = raw.Trim();
        return AllowedPolicies.FirstOrDefault(p => string.Equals(p, trimmed, StringComparison.OrdinalIgnoreCase));
    }
}
