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

    public PropertyPaymentSettingsController(
        AppDbContext db,
        ITenantContext tenantContext,
        IWebHostEnvironment env)
    {
        _db = db;
        _tenantContext = tenantContext;
        _env = env;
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
        settings.UpdatedAt = DateTime.UtcNow;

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

        var ext = file.ContentType.ToLowerInvariant() switch
        {
            "image/png" => ".png",
            "image/webp" => ".webp",
            _ => ".jpg"
        };

        var webRoot = string.IsNullOrWhiteSpace(_env.WebRootPath)
            ? Path.Combine(_env.ContentRootPath, "wwwroot")
            : _env.WebRootPath;
        var qrDir = Path.Combine(webRoot, "uploads", "upi-qr");
        Directory.CreateDirectory(qrDir);

        var fileName = $"{Guid.NewGuid():N}{ext}";
        var fullPath = Path.Combine(qrDir, fileName);

        await using (var stream = System.IO.File.Create(fullPath))
        {
            await file.CopyToAsync(stream, ct);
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

        settings.UpiQrImageUrl = $"/uploads/upi-qr/{fileName}";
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
            settings?.UpdatedAt);

    private static string? NormalizePolicy(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "Refundable";
        var trimmed = raw.Trim();
        return AllowedPolicies.FirstOrDefault(p => string.Equals(p, trimmed, StringComparison.OrdinalIgnoreCase));
    }
}
