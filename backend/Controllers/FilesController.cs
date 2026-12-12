using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PgManagement.Api.Data;
using PgManagement.Api.Domain.Enums;
using PgManagement.Api.Services;

namespace PgManagement.Api.Controllers;

public record UploadDataUrlRequest([Required] string DataUrl);

public record UploadUpiProofFileRequest([Required] int InvoiceId, [Required] string DataUrl);

[ApiController]
[Route("api/files")]
public class FilesController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ITenantContext _tenantContext;
    private readonly IPrivateFileStorageService _fileStorage;

    public FilesController(
        AppDbContext db,
        ITenantContext tenantContext,
        IPrivateFileStorageService fileStorage)
    {
        _db = db;
        _tenantContext = tenantContext;
        _fileStorage = fileStorage;
    }

    [HttpPost("id-proof")]
    [Authorize(Roles = "SuperAdmin,PgOwner,PgManager")]
    [RequestSizeLimit(6 * 1024 * 1024)]
    public async Task<IActionResult> UploadIdProof(
        [FromForm] int propertyId,
        [FromForm] IFormFile file,
        CancellationToken ct)
    {
        var property = await _db.PgProperties
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == propertyId, ct);

        if (property is null)
        {
            return NotFound(new { message = "Property not found in your scope." });
        }

        if (file is null || file.Length == 0)
        {
            return BadRequest(new { message = "ID proof file is required." });
        }

        try
        {
            await using var stream = file.OpenReadStream();
            var fileKey = await _fileStorage.SaveIdProofAsync(
                property.OwnerId,
                stream,
                file.FileName,
                file.ContentType,
                file.Length,
                ct);
            var signedUrl = _fileStorage.CreateSignedIdProofUrl(fileKey, property.OwnerId);
            return Ok(new { fileKey, signedUrl });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("my-id-proof")]
    [Authorize(Roles = "Guest")]
    [RequestSizeLimit(8 * 1024 * 1024)]
    public async Task<IActionResult> UploadMyIdProof(
        [FromBody] UploadDataUrlRequest request,
        CancellationToken ct)
    {
        var guestUserId = _tenantContext.CurrentUserId!.Value;
        var stay = await _db.GuestStays
            .AsNoTracking()
            .Where(s => s.GuestUserId == guestUserId && s.IsActive)
            .OrderByDescending(s => s.CheckInDate)
            .FirstOrDefaultAsync(ct);

        var ownerId = stay?.PgOwnerId ?? _tenantContext.EffectiveOwnerId;
        if (!ownerId.HasValue || ownerId.Value <= 0)
        {
            return BadRequest(new { message = "Active stay or owner scope required to upload an ID document." });
        }

        try
        {
            var fileKey = await _fileStorage.SaveIdProofFromDataUrlAsync(ownerId.Value, request.DataUrl, ct);
            var signedUrl = _fileStorage.CreateSignedIdProofUrl(fileKey, ownerId.Value);
            return Ok(new { fileKey, signedUrl });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpGet("id-proof/sign/{stayId:int}")]
    [Authorize(Roles = "SuperAdmin,PgOwner,PgManager,Guest")]
    public async Task<IActionResult> SignStayIdProofUrl(int stayId, CancellationToken ct)
    {
        var stay = await _db.GuestStays
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == stayId, ct);

        if (stay is null)
        {
            return NotFound(new { message = "Guest stay not found in your scope." });
        }

        if (_tenantContext.CurrentRole == UserRole.Guest && stay.GuestUserId != _tenantContext.CurrentUserId)
        {
            return Forbid();
        }

        if (string.IsNullOrWhiteSpace(stay.IdProofFileKey))
        {
            return NotFound(new { message = "No private ID proof file attached for this stay." });
        }

        var signedUrl = _fileStorage.CreateSignedIdProofUrl(stay.IdProofFileKey, stay.PgOwnerId);
        return Ok(new { signedUrl });
    }

    [HttpGet("id-proof")]
    [AllowAnonymous]
    public IActionResult DownloadSignedIdProof(
        [FromQuery] string key,
        [FromQuery] int ownerId,
        [FromQuery] long expires,
        [FromQuery] string sig)
    {
        if (!_fileStorage.TryResolveSignedFile(key, ownerId, expires, sig, out var fullPath, out var contentType))
        {
            return Unauthorized(new { message = "Signed ID file link is invalid or has expired." });
        }

        Response.Headers["Cache-Control"] = "no-store";
        return PhysicalFile(fullPath, contentType);
    }

    [HttpPost("upi-proof")]
    [Authorize(Roles = "SuperAdmin,PgOwner,PgManager,Guest")]
    [RequestSizeLimit(8 * 1024 * 1024)]
    public async Task<IActionResult> UploadUpiProof(
        [FromBody] UploadUpiProofFileRequest request,
        CancellationToken ct)
    {
        var invoice = await _db.RentInvoices
            .AsNoTracking()
            .Include(i => i.Stay)
            .FirstOrDefaultAsync(i => i.Id == request.InvoiceId, ct);

        if (invoice is null)
        {
            return NotFound(new { message = "Rent invoice not found in your scope." });
        }

        if (_tenantContext.CurrentRole == UserRole.Guest && invoice.Stay.GuestUserId != _tenantContext.CurrentUserId)
        {
            return Forbid();
        }

        try
        {
            var fileKey = await _fileStorage.SavePaymentProofFromDataUrlAsync(invoice.PgOwnerId, request.DataUrl, ct);
            var signedUrl = _fileStorage.CreateSignedPaymentProofUrl(fileKey, invoice.PgOwnerId);
            return Ok(new { fileKey, signedUrl });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpGet("upi-proof/sign/{paymentId:int}")]
    [Authorize(Roles = "SuperAdmin,PgOwner,PgManager,Guest")]
    public async Task<IActionResult> SignPaymentProofUrl(int paymentId, CancellationToken ct)
    {
        var payment = await _db.PaymentTransactions
            .AsNoTracking()
            .Include(pt => pt.Invoice)
                .ThenInclude(i => i.Stay)
            .FirstOrDefaultAsync(pt => pt.Id == paymentId, ct);

        if (payment is null)
        {
            return NotFound(new { message = "Payment transaction not found in your scope." });
        }

        if (_tenantContext.CurrentRole == UserRole.Guest && payment.Invoice.Stay.GuestUserId != _tenantContext.CurrentUserId)
        {
            return Forbid();
        }

        const string prefix = "private:";
        if (string.IsNullOrWhiteSpace(payment.ProofScreenshotUrl) ||
            !payment.ProofScreenshotUrl.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            return NotFound(new { message = "No private payment proof file attached for this transaction." });
        }

        var fileKey = payment.ProofScreenshotUrl[prefix.Length..];
        var signedUrl = _fileStorage.CreateSignedPaymentProofUrl(fileKey, payment.PgOwnerId);
        return Ok(new { signedUrl });
    }

    [HttpGet("upi-proof")]
    [AllowAnonymous]
    public IActionResult DownloadSignedPaymentProof(
        [FromQuery] string key,
        [FromQuery] int ownerId,
        [FromQuery] long expires,
        [FromQuery] string sig)
    {
        if (!_fileStorage.TryResolveSignedFile(key, ownerId, expires, sig, out var fullPath, out var contentType))
        {
            return Unauthorized(new { message = "Signed payment proof link is invalid or has expired." });
        }

        Response.Headers["Cache-Control"] = "no-store";
        return PhysicalFile(fullPath, contentType);
    }
}
