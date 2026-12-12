using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PgManagement.Api.Data;
using PgManagement.Api.Services;

namespace PgManagement.Api.Controllers;

[ApiController]
[Route("api/files")]
public class FilesController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IPrivateFileStorageService _fileStorage;

    public FilesController(AppDbContext db, IPrivateFileStorageService fileStorage)
    {
        _db = db;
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

    [HttpGet("id-proof/sign/{stayId:int}")]
    [Authorize(Roles = "SuperAdmin,PgOwner,PgManager")]
    public async Task<IActionResult> SignStayIdProofUrl(int stayId, CancellationToken ct)
    {
        var stay = await _db.GuestStays
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == stayId, ct);

        if (stay is null)
        {
            return NotFound(new { message = "Guest stay not found in your scope." });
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
}
