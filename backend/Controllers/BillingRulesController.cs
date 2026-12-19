using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PgManagement.Api.Data;
using PgManagement.Api.Domain.Entities;
using PgManagement.Api.Domain.Enums;
using PgManagement.Api.DTOs;
using PgManagement.Api.Services;

namespace PgManagement.Api.Controllers;

[ApiController]
[Route("api/billing-rules")]
[Authorize(Roles = "SuperAdmin,PgOwner,PgManager")]
public partial class BillingRulesController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ITenantContext _tenantContext;
    private readonly IWhatsAppNotificationService _whatsAppNotificationService;
    private readonly IOptionsMonitor<WhatsAppOptions> _whatsAppOptions;
    private readonly ILogger<BillingRulesController> _logger;

    public BillingRulesController(
        AppDbContext db,
        ITenantContext tenantContext,
        IWhatsAppNotificationService whatsAppNotificationService,
        IOptionsMonitor<WhatsAppOptions> whatsAppOptions,
        ILogger<BillingRulesController> logger)
    {
        _db = db;
        _tenantContext = tenantContext;
        _whatsAppNotificationService = whatsAppNotificationService;
        _whatsAppOptions = whatsAppOptions;
        _logger = logger;
    }

    [HttpGet]
    public async Task<ActionResult<List<BillingRuleDto>>> GetRules([FromQuery] int? propertyId = null)
    {
        if (propertyId.HasValue &&
            _tenantContext.RestrictToAssignedProperties &&
            !_tenantContext.AssignedPropertyIds.Contains(propertyId.Value))
        {
            return Forbid();
        }

        var query = _db.BillingRules
            .AsNoTracking()
            .Include(r => r.Property)
            .Include(r => r.Room)
            .AsQueryable();

        if (propertyId.HasValue)
        {
            query = query.Where(r => r.PropertyId == propertyId.Value);
        }

        var rules = await query
            .OrderByDescending(r => r.IsActive)
            .ThenByDescending(r => r.CreatedAtUtc)
            .ToListAsync();

        return Ok(rules.Select(ToDto).ToList());
    }

    [HttpPost]
    public async Task<ActionResult<BillingRuleDto>> CreateRule([FromBody] CreateBillingRuleRequest request)
    {
        var property = await _db.PgProperties
            .FirstOrDefaultAsync(p => p.Id == request.PropertyId);
        if (property is null)
        {
            return NotFound(new { message = "Property not found in your scope." });
        }

        Unit? room = null;
        if (request.RoomId.HasValue)
        {
            room = await _db.Units
                .FirstOrDefaultAsync(u => u.Id == request.RoomId.Value && u.PropertyId == property.Id);
            if (room is null)
            {
                return BadRequest(new { message = "Selected room does not belong to this property." });
            }
        }

        var ruleType = (request.RuleType ?? string.Empty).Trim();
        if (!string.Equals(ruleType, "RentIncrease", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(ruleType, "LateFee", StringComparison.OrdinalIgnoreCase))
        {
            return BadRequest(new { message = "RuleType must be 'RentIncrease' or 'LateFee'." });
        }

        var normalizedRuleType = string.Equals(ruleType, "LateFee", StringComparison.OrdinalIgnoreCase)
            ? "LateFee"
            : "RentIncrease";

        var rule = new BillingRule
        {
            PgOwnerId = property.OwnerId,
            PropertyId = property.Id,
            RoomId = room?.Id,
            RuleType = normalizedRuleType,
            Note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim(),
            IsActive = true,
            CreatedAtUtc = DateTime.UtcNow,
            Property = property,
            Room = room
        };

        if (normalizedRuleType == "RentIncrease")
        {
            if (!request.RentDeltaAmount.HasValue || request.RentDeltaAmount.Value <= 0m)
            {
                return BadRequest(new { message = "Rent increase amount must be greater than 0." });
            }

            var month = (request.EffectiveMonth ?? string.Empty).Trim();
            if (!YearMonthRegex().IsMatch(month))
            {
                return BadRequest(new { message = "EffectiveMonth must be in YYYY-MM format." });
            }

            rule.RentDeltaAmount = Math.Round(request.RentDeltaAmount.Value, 2, MidpointRounding.AwayFromZero);
            rule.EffectiveMonth = month;
        }
        else
        {
            var feeType = (request.LateFeeType ?? "Fixed").Trim();
            var normalizedFeeType = string.Equals(feeType, "PerDay", StringComparison.OrdinalIgnoreCase)
                ? "PerDay"
                : "Fixed";

            if (!request.LateFeeAmount.HasValue || request.LateFeeAmount.Value <= 0m)
            {
                return BadRequest(new { message = "Late fee amount must be greater than 0." });
            }

            if (request.GraceDays < 0 || request.GraceDays > 60)
            {
                return BadRequest(new { message = "Grace days must be between 0 and 60." });
            }

            if (request.MaxLateFeeCap.HasValue && request.MaxLateFeeCap.Value <= 0m)
            {
                return BadRequest(new { message = "Max late fee cap must be greater than 0 when provided." });
            }

            rule.LateFeeType = normalizedFeeType;
            rule.LateFeeAmount = Math.Round(request.LateFeeAmount.Value, 2, MidpointRounding.AwayFromZero);
            rule.GraceDays = request.GraceDays;
            rule.MaxLateFeeCap = request.MaxLateFeeCap.HasValue
                ? Math.Round(request.MaxLateFeeCap.Value, 2, MidpointRounding.AwayFromZero)
                : null;

            // Deactivate previous active LateFee rules of the exact same scope so policy is unambiguous
            var existingLateRules = await _db.BillingRules
                .Where(r => r.PropertyId == property.Id && r.RoomId == rule.RoomId && r.RuleType == "LateFee" && r.IsActive)
                .ToListAsync();
            foreach (var old in existingLateRules)
            {
                old.IsActive = false;
            }
        }

        _db.BillingRules.Add(rule);
        await _db.SaveChangesAsync();

        return CreatedAtAction(nameof(GetRules), new { propertyId = rule.PropertyId }, ToDto(rule));
    }

    [HttpPatch("{id:int}/toggle")]
    public async Task<ActionResult<BillingRuleDto>> ToggleRule(int id)
    {
        var rule = await _db.BillingRules
            .Include(r => r.Property)
            .Include(r => r.Room)
            .FirstOrDefaultAsync(r => r.Id == id);
        if (rule is null)
        {
            return NotFound(new { message = "Billing rule not found in your scope." });
        }

        rule.IsActive = !rule.IsActive;
        await _db.SaveChangesAsync();
        return Ok(ToDto(rule));
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> DeleteRule(int id)
    {
        var rule = await _db.BillingRules.FirstOrDefaultAsync(r => r.Id == id);
        if (rule is null)
        {
            return NotFound(new { message = "Billing rule not found in your scope." });
        }

        _db.BillingRules.Remove(rule);
        await _db.SaveChangesAsync();
        return NoContent();
    }

    [HttpPost("{id:int}/notify-guests")]
    public async Task<ActionResult<NotifyBillingRuleResponseDto>> NotifyAffectedGuests(
        int id,
        CancellationToken cancellationToken = default)
    {
        var rule = await _db.BillingRules
            .Include(r => r.Property)
            .Include(r => r.Room)
            .FirstOrDefaultAsync(r => r.Id == id, cancellationToken);
        if (rule is null)
        {
            return NotFound(new { message = "Billing rule not found in your scope." });
        }

        var staysQuery = _db.GuestStays
            .Include(s => s.GuestUser)
            .Include(s => s.Bed)
                .ThenInclude(b => b!.Unit)
            .Where(s =>
                s.PropertyId == rule.PropertyId &&
                s.IsActive &&
                s.StayStatus == GuestStayStatus.Active);

        if (rule.RoomId.HasValue)
        {
            staysQuery = staysQuery.Where(s => s.Bed != null && s.Bed.UnitId == rule.RoomId.Value);
        }

        var stays = await staysQuery
            .OrderBy(s => s.Bed != null ? s.Bed.Unit.Name : "")
            .ThenBy(s => s.GuestUser.FullName)
            .ToListAsync(cancellationToken);

        var waOpts = _whatsAppOptions.CurrentValue;
        var templateName = !string.IsNullOrWhiteSpace(waOpts.Templates?.RentRuleNotice)
            ? waOpts.Templates.RentRuleNotice.Trim()
            : "pg_rent_rule_notice";
        var language = string.IsNullOrWhiteSpace(waOpts.TemplateLanguage) ? "en" : waOpts.TemplateLanguage.Trim();

        var updateType = rule.RuleType == "LateFee" ? "Late Fee Policy Update" : "Monthly Rent Update";
        var details = BuildRuleDetailsText(rule);
        var effectiveDate = rule.RuleType == "RentIncrease"
            ? FormatMonthLabel(rule.EffectiveMonth)
            : "Effective Immediately";

        var guests = new List<NotifiedGuestShareDto>(stays.Count);
        var sentViaApiCount = 0;

        foreach (var stay in stays)
        {
            var guest = stay.GuestUser;
            if (guest is null || string.IsNullOrWhiteSpace(guest.Phone))
            {
                continue;
            }

            var roomLabel = stay.Bed is not null
                ? $"{stay.Bed.Unit.Name} - Bed {stay.Bed.BedLabel}"
                : "Assigned Room";

            var message =
                $"Hello {guest.FullName},\n\n" +
                $"Important notice from {rule.Property.Name} ({roomLabel}):\n" +
                $"• {updateType}: {details}\n" +
                $"• Effective: {effectiveDate}" +
                (!string.IsNullOrWhiteSpace(rule.Note) ? $"\n• Note: {rule.Note}" : string.Empty) +
                "\n\nPlease contact PG management if you have any questions.";

            var shareUrl = WhatsAppLinkHelper.BuildWhatsAppLink(guest.Phone, message);
            var sentViaApi = false;
            string? err = null;

            if (!waOpts.IsWaLinkProvider)
            {
                try
                {
                    var bodyParams = new[]
                    {
                        guest.FullName,
                        rule.Property.Name,
                        roomLabel,
                        updateType,
                        details,
                        effectiveDate
                    };
                    var delivery = await _whatsAppNotificationService.SendTemplateMessageAsync(
                        guest.Phone,
                        templateName,
                        language,
                        bodyParams,
                        buttonUrlParameter: null,
                        cancellationToken);

                    sentViaApi = delivery.Success;
                    err = delivery.Success ? null : delivery.ErrorMessage;
                    if (delivery.Success)
                    {
                        sentViaApiCount++;
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Non-blocking WhatsApp rule notice failure for Guest #{GuestId} on Rule #{RuleId}.", guest.Id, rule.Id);
                    err = ex.Message;
                }
            }

            _db.CommunicationLogs.Add(new CommunicationLog
            {
                PgOwnerId = rule.PgOwnerId,
                PropertyId = rule.PropertyId,
                GuestId = guest.Id,
                Type = CommunicationType.Notice,
                Channel = CommunicationChannel.WhatsApp,
                MessageBody = message,
                Status = sentViaApi || waOpts.IsWaLinkProvider ? CommunicationStatus.Sent : CommunicationStatus.Failed,
                SentAt = DateTime.UtcNow
            });

            guests.Add(new NotifiedGuestShareDto(
                guest.Id,
                guest.FullName,
                guest.Phone,
                roomLabel,
                shareUrl,
                sentViaApi,
                err));
        }

        rule.LastNotifiedAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync(cancellationToken);

        return Ok(new NotifyBillingRuleResponseDto(
            rule.Id,
            guests.Count,
            sentViaApiCount,
            waOpts.IsWaLinkProvider ? "WaLink" : "MetaCloudApi",
            rule.LastNotifiedAtUtc,
            guests));
    }

    private static BillingRuleDto ToDto(BillingRule r) =>
        new(
            r.Id,
            r.PropertyId,
            r.Property?.Name ?? string.Empty,
            r.RoomId,
            r.Room?.Name,
            r.RuleType,
            r.RentDeltaAmount,
            r.EffectiveMonth,
            r.LateFeeType,
            r.LateFeeAmount,
            r.GraceDays,
            r.MaxLateFeeCap,
            r.Note,
            r.IsActive,
            r.CreatedAtUtc,
            r.LastNotifiedAtUtc);

    private static string BuildRuleDetailsText(BillingRule rule)
    {
        if (rule.RuleType == "LateFee")
        {
            var feeLabel = string.Equals(rule.LateFeeType, "PerDay", StringComparison.OrdinalIgnoreCase)
                ? $"INR {rule.LateFeeAmount:N0}/day after {rule.GraceDays} grace day(s)"
                : $"Flat INR {rule.LateFeeAmount:N0} after {rule.GraceDays} grace day(s)";
            return rule.MaxLateFeeCap.HasValue ? $"{feeLabel} (max INR {rule.MaxLateFeeCap:N0})" : feeLabel;
        }

        return $"Monthly rent increase of INR {rule.RentDeltaAmount:N0}";
    }

    private static string FormatMonthLabel(string? yyyyMm)
    {
        if (!string.IsNullOrWhiteSpace(yyyyMm) &&
            DateOnly.TryParseExact($"{yyyyMm.Trim()}-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
        {
            return parsed.ToString("MMMM yyyy", CultureInfo.InvariantCulture);
        }

        return yyyyMm ?? "-";
    }

    [GeneratedRegex(@"^\d{4}-(0[1-9]|1[0-2])$")]
    private static partial Regex YearMonthRegex();
}
