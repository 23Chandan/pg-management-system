using System.Text.RegularExpressions;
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
[Authorize(Roles = "SuperAdmin,PgOwner")]
public partial class StaffController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ITenantContext _tenantContext;

    public StaffController(AppDbContext db, ITenantContext tenantContext)
    {
        _db = db;
        _tenantContext = tenantContext;
    }

    [HttpGet]
    public async Task<ActionResult<List<StaffDto>>> GetStaff(
        [FromQuery] int? propertyId = null,
        [FromQuery] StaffRole? role = null,
        [FromQuery] bool? isActive = null,
        [FromQuery] string? search = null)
    {
        var query = _db.StaffMembers
            .AsNoTracking()
            .Include(s => s.Property)
            .AsQueryable();

        if (propertyId.HasValue)
        {
            query = query.Where(s => s.PropertyId == propertyId.Value);
        }

        if (role.HasValue)
        {
            query = query.Where(s => s.Role == role.Value);
        }

        if (isActive.HasValue)
        {
            query = query.Where(s => s.IsActive == isActive.Value);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            query = query.Where(s =>
                s.FullName.ToLower().Contains(term) ||
                s.Phone.ToLower().Contains(term) ||
                (s.Email != null && s.Email.ToLower().Contains(term)) ||
                (s.IdProofNumber != null && s.IdProofNumber.ToLower().Contains(term)) ||
                s.Property.Name.ToLower().Contains(term));
        }

        var staffList = await query
            .OrderByDescending(s => s.IsActive)
            .ThenBy(s => s.FullName)
            .ToListAsync();

        return Ok(staffList.Select(DomainMappers.ToStaffDto).ToList());
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<StaffDto>> GetStaffById(int id)
    {
        var staff = await _db.StaffMembers
            .AsNoTracking()
            .Include(s => s.Property)
            .FirstOrDefaultAsync(s => s.Id == id);

        if (staff is null)
        {
            return NotFound(new { message = "Staff member not found in your scope." });
        }

        return Ok(DomainMappers.ToStaffDto(staff));
    }

    [HttpPost]
    public async Task<ActionResult<StaffDto>> CreateStaff([FromBody] CreateStaffRequest request)
    {
        if (!TryNormalizeIndianPhone(request.Phone, out var normalizedPhone))
        {
            return BadRequest(new
            {
                message = "Phone number must be a valid 10-digit Indian mobile number (starting with 6-9)."
            });
        }

        var property = await _db.PgProperties
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == request.PropertyId);

        if (property is null)
        {
            return BadRequest(new { message = "Assigned PG property does not exist in your scope." });
        }

        if (_tenantContext.IsSuperAdmin &&
            request.OwnerId.HasValue &&
            property.OwnerId != request.OwnerId.Value)
        {
            return BadRequest(new { message = "Assigned PG property does not belong to the specified owner." });
        }

        var staff = new Staff
        {
            PgOwnerId = property.OwnerId,
            PropertyId = property.Id,
            FullName = request.FullName.Trim(),
            Phone = normalizedPhone,
            Email = TrimToNull(request.Email)?.ToLowerInvariant(),
            Role = request.Role,
            ShiftTimings = TrimToNull(request.ShiftTimings),
            MonthlySalary = Math.Round(request.MonthlySalary, 2, MidpointRounding.AwayFromZero),
            JoiningDate = request.JoiningDate,
            IdProofType = TrimToNull(request.IdProofType),
            IdProofNumber = TrimToNull(request.IdProofNumber),
            IsActive = request.IsActive,
            IsDeleted = false,
            CreatedAt = DateTime.UtcNow
        };

        _db.StaffMembers.Add(staff);
        await _db.SaveChangesAsync();

        staff.Property = property;
        return CreatedAtAction(nameof(GetStaffById), new { id = staff.Id }, DomainMappers.ToStaffDto(staff));
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<StaffDto>> UpdateStaff(int id, [FromBody] UpdateStaffRequest request)
    {
        var staff = await _db.StaffMembers
            .FirstOrDefaultAsync(s => s.Id == id);

        if (staff is null)
        {
            return NotFound(new { message = "Staff member not found in your scope." });
        }

        if (!TryNormalizeIndianPhone(request.Phone, out var normalizedPhone))
        {
            return BadRequest(new
            {
                message = "Phone number must be a valid 10-digit Indian mobile number (starting with 6-9)."
            });
        }

        var property = await _db.PgProperties
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == request.PropertyId && p.OwnerId == staff.PgOwnerId);

        if (property is null)
        {
            return BadRequest(new { message = "Assigned PG property does not exist or belong to this owner." });
        }

        staff.PropertyId = property.Id;
        staff.FullName = request.FullName.Trim();
        staff.Phone = normalizedPhone;
        staff.Email = TrimToNull(request.Email)?.ToLowerInvariant();
        staff.Role = request.Role;
        staff.ShiftTimings = TrimToNull(request.ShiftTimings);
        staff.MonthlySalary = Math.Round(request.MonthlySalary, 2, MidpointRounding.AwayFromZero);
        staff.JoiningDate = request.JoiningDate;
        staff.IdProofType = TrimToNull(request.IdProofType);
        staff.IdProofNumber = TrimToNull(request.IdProofNumber);
        staff.IsActive = request.IsActive;
        staff.UpdatedAt = DateTime.UtcNow;

        await _db.SaveChangesAsync();

        staff.Property = property;
        return Ok(DomainMappers.ToStaffDto(staff));
    }

    [HttpPatch("{id:int}/status")]
    public async Task<ActionResult<StaffDto>> UpdateStaffStatus(
        int id,
        [FromBody] UpdateStaffStatusRequest request)
    {
        var staff = await _db.StaffMembers
            .Include(s => s.Property)
            .FirstOrDefaultAsync(s => s.Id == id);

        if (staff is null)
        {
            return NotFound(new { message = "Staff member not found in your scope." });
        }

        staff.IsActive = request.IsActive;
        staff.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        return Ok(DomainMappers.ToStaffDto(staff));
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> DeleteStaff(int id)
    {
        var staff = await _db.StaffMembers
            .FirstOrDefaultAsync(s => s.Id == id);

        if (staff is null)
        {
            return NotFound(new { message = "Staff member not found in your scope." });
        }

        staff.IsDeleted = true;
        staff.IsActive = false;
        staff.DeletedAt = DateTime.UtcNow;
        staff.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        return Ok(new { message = $"Staff member '{staff.FullName}' removed.", id = staff.Id });
    }

    [HttpGet("salary-payments")]
    public async Task<ActionResult<List<StaffSalaryPaymentDto>>> GetSalaryPayments(
        [FromQuery] int? propertyId = null,
        [FromQuery] int? staffMemberId = null,
        [FromQuery] string? month = null)
    {
        var query = _db.StaffSalaryPayments
            .AsNoTracking()
            .Include(sp => sp.Property)
            .Include(sp => sp.StaffMember)
            .AsQueryable();

        if (propertyId.HasValue)
        {
            query = query.Where(sp => sp.PropertyId == propertyId.Value);
        }

        if (staffMemberId.HasValue)
        {
            query = query.Where(sp => sp.StaffMemberId == staffMemberId.Value);
        }

        if (!string.IsNullOrWhiteSpace(month))
        {
            query = query.Where(sp => sp.Month == month.Trim());
        }

        var payments = await query
            .OrderByDescending(sp => sp.PaidDate)
            .ThenByDescending(sp => sp.Id)
            .ToListAsync();

        return Ok(payments.Select(sp => new StaffSalaryPaymentDto(
            sp.Id,
            sp.PgOwnerId,
            sp.PropertyId,
            sp.Property.Name,
            sp.StaffMemberId,
            sp.StaffMember.FullName,
            sp.StaffMember.Role.ToString(),
            sp.Month,
            sp.AmountPaid,
            sp.PaidDate,
            sp.PaymentMode,
            sp.Notes,
            sp.CreatedAt)).ToList());
    }

    [HttpPost("{id:int}/pay-salary")]
    public async Task<ActionResult<StaffSalaryPaymentDto>> PaySalary(
        int id,
        [FromBody] PayStaffSalaryRequest request)
    {
        var staff = await _db.StaffMembers
            .Include(s => s.Property)
            .FirstOrDefaultAsync(s => s.Id == id);

        if (staff is null)
        {
            return NotFound(new { message = "Staff member not found in your scope." });
        }

        var payment = new StaffSalaryPayment
        {
            PgOwnerId = staff.PgOwnerId,
            PropertyId = staff.PropertyId,
            StaffMemberId = staff.Id,
            Month = request.Month.Trim(),
            AmountPaid = Math.Round(request.AmountPaid, 2, MidpointRounding.AwayFromZero),
            PaidDate = request.PaidDate,
            PaymentMode = request.PaymentMode,
            Notes = TrimToNull(request.Notes),
            CreatedAt = DateTime.UtcNow
        };

        _db.StaffSalaryPayments.Add(payment);
        await _db.SaveChangesAsync();

        return Ok(new StaffSalaryPaymentDto(
            payment.Id,
            payment.PgOwnerId,
            payment.PropertyId,
            staff.Property.Name,
            payment.StaffMemberId,
            staff.FullName,
            staff.Role.ToString(),
            payment.Month,
            payment.AmountPaid,
            payment.PaidDate,
            payment.PaymentMode,
            payment.Notes,
            payment.CreatedAt));
    }

    private static string? TrimToNull(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static bool TryNormalizeIndianPhone(string? rawPhone, out string normalizedPhone)
    {
        normalizedPhone = string.Empty;
        if (string.IsNullOrWhiteSpace(rawPhone))
        {
            return false;
        }

        var cleaned = NonDigitOrPlusRegex().Replace(rawPhone.Trim(), string.Empty);
        if (cleaned.StartsWith("+91", StringComparison.Ordinal))
        {
            cleaned = cleaned[3..];
        }
        else if (cleaned.Length == 12 && cleaned.StartsWith("91", StringComparison.Ordinal))
        {
            cleaned = cleaned[2..];
        }
        else if (cleaned.Length == 11 && cleaned.StartsWith("0", StringComparison.Ordinal))
        {
            cleaned = cleaned[1..];
        }

        if (!IndianTenDigitMobileRegex().IsMatch(cleaned))
        {
            return false;
        }

        normalizedPhone = $"+91{cleaned}";
        return true;
    }

    [GeneratedRegex(@"[^\d+]")]
    private static partial Regex NonDigitOrPlusRegex();

    [GeneratedRegex(@"^[6-9]\d{9}$")]
    private static partial Regex IndianTenDigitMobileRegex();
}
