using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PgManagement.Api.Data;
using PgManagement.Api.Domain.Entities;
using PgManagement.Api.Domain.Enums;
using PgManagement.Api.DTOs;

namespace PgManagement.Api.Services;

public interface ICommunicationService
{
    Task<DailyNotificationRunResultDto> RunDailyNotificationsAsync(
        DateOnly? asOfDate = null,
        int? ownerId = null,
        int? propertyId = null,
        bool bypassTenantFilters = false,
        CancellationToken cancellationToken = default);

    Task<FestivalBroadcastResultDto> SendFestivalBroadcastAsync(
        FestivalBroadcastRequest request,
        int? resolvedOwnerId,
        CancellationToken cancellationToken = default);
}

public class CommunicationService : ICommunicationService
{
    private readonly AppDbContext _db;
    private readonly IWhatsAppService _whatsAppService;
    private readonly IWhatsAppNotificationService _whatsAppNotificationService;
    private readonly IRentCalculationService _rentService;
    private readonly IOptionsMonitor<WhatsAppOptions> _whatsAppOptions;
    private readonly NotificationWorkerOptions _workerOptions;

    public CommunicationService(
        AppDbContext db,
        IWhatsAppService whatsAppService,
        IWhatsAppNotificationService whatsAppNotificationService,
        IRentCalculationService rentService,
        IOptionsMonitor<WhatsAppOptions> whatsAppOptions,
        IOptions<NotificationWorkerOptions> workerOptions)
    {
        _db = db;
        _whatsAppService = whatsAppService;
        _whatsAppNotificationService = whatsAppNotificationService;
        _rentService = rentService;
        _whatsAppOptions = whatsAppOptions;
        _workerOptions = workerOptions.Value;
    }

    public async Task<DailyNotificationRunResultDto> RunDailyNotificationsAsync(
        DateOnly? asOfDate = null,
        int? ownerId = null,
        int? propertyId = null,
        bool bypassTenantFilters = false,
        CancellationToken cancellationToken = default)
    {
        var today = asOfDate ?? _rentService.GetBillingToday();
        var tMinusDays = Math.Max(1, _workerOptions.ReminderDaysBeforeDue);
        var upcomingDueDate = today.AddDays(tMinusDays);

        var utcTodayStart = DateTime.UtcNow.Date;
        var utcTomorrowStart = utcTodayStart.AddDays(1);

        var tMinus3Sent = 0;
        var overdueSent = 0;
        var birthdaySent = 0;
        var failedCount = 0;

        // 1. Due-date rent reminders (T-2 days, Same-day Due Date, & Overdue)
        IQueryable<RentInvoice> invoiceQuery = bypassTenantFilters
            ? _db.RentInvoices.IgnoreQueryFilters()
            : _db.RentInvoices;

        invoiceQuery = invoiceQuery
            .Include(i => i.Property)
            .Include(i => i.Stay)
                .ThenInclude(s => s.GuestUser)
            .Include(i => i.Stay)
                .ThenInclude(s => s.Bed)
            .Where(i =>
                i.Status != InvoiceStatus.Paid &&
                i.AmountPaid < i.TotalAmount &&
                i.Stay.IsActive &&
                i.Stay.StayStatus == GuestStayStatus.Active &&
                !i.Stay.CheckOutDate.HasValue &&
                (i.DueDate == upcomingDueDate || i.DueDate == today || i.DueDate < today));

        if (ownerId.HasValue)
        {
            invoiceQuery = invoiceQuery.Where(i => i.PgOwnerId == ownerId.Value);
        }

        if (propertyId.HasValue)
        {
            invoiceQuery = invoiceQuery.Where(i => i.PropertyId == propertyId.Value);
        }

        var dueInvoices = await invoiceQuery.ToListAsync(cancellationToken);

        IQueryable<CommunicationLog> logsQuery = bypassTenantFilters
            ? _db.CommunicationLogs.IgnoreQueryFilters()
            : _db.CommunicationLogs;

        var todayReminderLogs = await logsQuery
            .Where(l =>
                l.Type == CommunicationType.RentReminder &&
                l.SentAt >= utcTodayStart &&
                l.SentAt < utcTomorrowStart)
            .Select(l => new { l.GuestId, l.Channel, l.MessageBody })
            .ToListAsync(cancellationToken);

        var channels = new[] { CommunicationChannel.WhatsApp };

        foreach (var invoice in dueInvoices)
        {
            var guest = invoice.Stay.GuestUser;
            if (!guest.IsActive)
            {
                continue;
            }

            var balanceDue = Math.Max(0m, invoice.TotalAmount - invoice.AmountPaid);
            var isPreDue = invoice.DueDate == upcomingDueDate;
            var isDueToday = invoice.DueDate == today;
            var daysOverdue = today.DayNumber - invoice.DueDate.DayNumber;

            var subject = isPreDue
                ? $"Rent Due Reminder ({invoice.BillingMonth}) - {invoice.Property.Name}"
                : isDueToday
                    ? $"Rent Due Today ({invoice.BillingMonth}) - {invoice.Property.Name}"
                    : $"Overdue Rent Alert ({invoice.BillingMonth}) - {invoice.Property.Name}";

            var bedLabel = invoice.Stay.Bed?.BedLabel ?? "Unassigned";
            var body = isPreDue
                ? $"Hi {guest.FullName}, friendly reminder: your rent of INR {balanceDue:F2} for {invoice.BillingMonth} ({invoice.Property.Name}, Bed {bedLabel}) is due in {tMinusDays} days on {invoice.DueDate:dd/MM/yyyy}."
                : isDueToday
                    ? $"Hi {guest.FullName}, your rent of INR {balanceDue:F2} for {invoice.BillingMonth} ({invoice.Property.Name}, Bed {bedLabel}) is due today ({invoice.DueDate:dd/MM/yyyy}). Please complete payment today."
                    : $"Hi {guest.FullName}, your rent of INR {balanceDue:F2} for {invoice.BillingMonth} ({invoice.Property.Name}, Bed {bedLabel}) is overdue by {daysOverdue} day(s) since {invoice.DueDate:dd/MM/yyyy}. Please complete payment at your earliest convenience.";

            foreach (var channel in channels)
            {
                if (channel == CommunicationChannel.WhatsApp)
                {
                    if (isPreDue && invoice.Stay.PreDueReminderSentForDueDate == invoice.DueDate)
                    {
                        continue;
                    }
                    if (isDueToday && invoice.Stay.DueDayReminderSentForDueDate == invoice.DueDate)
                    {
                        continue;
                    }
                }

                var alreadySent = todayReminderLogs.Any(l =>
                    l.GuestId == guest.Id &&
                    l.Channel == channel &&
                    l.MessageBody.Contains(invoice.BillingMonth, StringComparison.Ordinal) &&
                    l.MessageBody.Contains(isDueToday ? "due today" : (isPreDue ? "due in" : "overdue"), StringComparison.OrdinalIgnoreCase));

                if (alreadySent)
                {
                    continue;
                }

                NotificationDeliveryResult result;
                if (channel == CommunicationChannel.WhatsApp && !_whatsAppOptions.CurrentValue.IsWaLinkProvider)
                {
                    var waOpts = _whatsAppOptions.CurrentValue;
                    var buttonSlug = waOpts.PaymentReminderTemplateIncludePortalButton
                        ? invoice.Id.ToString(System.Globalization.CultureInfo.InvariantCulture)
                        : null;

                    result = await _whatsAppNotificationService.SendRentPaymentReminderAsync(
                        guest.Phone,
                        guest.FullName,
                        invoice.Property.Name,
                        balanceDue,
                        invoice.BillingMonth,
                        invoice.DueDate,
                        buttonSlug,
                        cancellationToken);
                }
                else
                {
                    result = await DispatchAsync(channel, guest.Phone, guest.Email, subject, body, cancellationToken);
                }

                var status = result.Success ? CommunicationStatus.Sent : CommunicationStatus.Failed;
                var logBody = body;

                if (channel == CommunicationChannel.WhatsApp)
                {
                    if (result.Success)
                    {
                        invoice.LastReminderSentAt = DateTime.UtcNow;
                        if (isPreDue) invoice.Stay.PreDueReminderSentForDueDate = invoice.DueDate;
                        if (isDueToday) invoice.Stay.DueDayReminderSentForDueDate = invoice.DueDate;

                        if (!_whatsAppOptions.CurrentValue.IsWaLinkProvider && invoice.ElectricityCharges > 0m)
                        {
                            var acMsg =
                                $"⚡ *AC Electricity Bill Breakdown*\n" +
                                $"Property: {invoice.Property.Name}\n" +
                                $"Period: {invoice.BillingMonth}\n" +
                                (!string.IsNullOrWhiteSpace(invoice.AcBillBreakdown) ? $"Meter Reading: {invoice.AcBillBreakdown}\n" : "") +
                                $"Monthly Rent: INR {invoice.BaseRent:N2}\n" +
                                $"Your AC Share: INR {invoice.ElectricityCharges:N2}\n" +
                                $"Total Payable: INR {balanceDue:N2}";

                            var acResult = await _whatsAppService.SendTextMessageAsync(
                                guest.Phone,
                                acMsg,
                                allowTemplateFallback: false,
                                cancellationToken: cancellationToken);

                            _db.CommunicationLogs.Add(new CommunicationLog
                            {
                                PgOwnerId = invoice.PgOwnerId,
                                PropertyId = invoice.PropertyId,
                                GuestId = guest.Id,
                                GuestName = guest.FullName,
                                RecipientPhone = WhatsAppLinkHelper.FormatE164(acResult.NormalizedPhone ?? guest.Phone),
                                ExternalMessageId = acResult.ExternalId,
                                ErrorMessage = acResult.Success ? null : acResult.ErrorMessage,
                                Type = CommunicationType.RentReminder,
                                Channel = CommunicationChannel.WhatsApp,
                                MessageBody = acMsg,
                                Status = acResult.Success ? CommunicationStatus.Sent : CommunicationStatus.Failed,
                                SentAt = DateTime.UtcNow
                            });
                        }
                    }
                    else
                    {
                        var waFallback = WhatsAppLinkHelper.BuildWhatsAppLink(guest.Phone, body);
                        logBody = $"{body} | Error: {result.ErrorMessage ?? "Unknown error"} | Fallback wa.me: {waFallback}";
                    }
                }

                _db.CommunicationLogs.Add(new CommunicationLog
                {
                    PgOwnerId = invoice.PgOwnerId,
                    PropertyId = invoice.PropertyId,
                    GuestId = guest.Id,
                    GuestName = guest.FullName,
                    RecipientPhone = WhatsAppLinkHelper.FormatE164(result.NormalizedPhone ?? guest.Phone),
                    TemplateName = channel == CommunicationChannel.WhatsApp && !_whatsAppOptions.CurrentValue.IsWaLinkProvider
                        ? (_whatsAppOptions.CurrentValue.Templates?.RentPaymentReminder ?? _whatsAppOptions.CurrentValue.RentReminderTemplateName)
                        : null,
                    ExternalMessageId = result.ExternalId,
                    ErrorMessage = result.Success ? null : result.ErrorMessage,
                    Type = CommunicationType.RentReminder,
                    Channel = channel,
                    MessageBody = logBody,
                    Status = status,
                    SentAt = DateTime.UtcNow
                });

                if (result.Success)
                {
                    if (isPreDue || isDueToday) tMinus3Sent++;
                    else overdueSent++;
                }
                else
                {
                    failedCount++;
                }
            }
        }

        // 2. Automated Birthday Wishes
        IQueryable<User> guestQuery = bypassTenantFilters
            ? _db.Users.IgnoreQueryFilters()
            : _db.Users;

        guestQuery = guestQuery
            .Include(u => u.GuestStays.Where(s => s.IsActive))
                .ThenInclude(s => s.Property)
            .Include(u => u.ScopedProperty)
            .Where(u =>
                u.Role == UserRole.Guest &&
                u.IsActive &&
                u.DateOfBirth.HasValue &&
                u.DateOfBirth.Value.Month == today.Month &&
                u.DateOfBirth.Value.Day == today.Day);

        if (ownerId.HasValue)
        {
            guestQuery = guestQuery.Where(u => u.ParentOwnerId == ownerId.Value);
        }

        var birthdayGuests = await guestQuery.ToListAsync(cancellationToken);
        var yearStartUtc = new DateTime(today.Year, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var yearEndUtc = yearStartUtc.AddYears(1);

        var yearlyBirthdayLogs = await logsQuery
            .Where(l =>
                l.Type == CommunicationType.BirthdayWish &&
                l.SentAt >= yearStartUtc &&
                l.SentAt < yearEndUtc)
            .Select(l => new { l.GuestId, l.Channel })
            .ToListAsync(cancellationToken);

        foreach (var guest in birthdayGuests)
        {
            var activeStay = guest.GuestStays.FirstOrDefault(s =>
                s.IsActive &&
                s.StayStatus == GuestStayStatus.Active &&
                !s.CheckOutDate.HasValue);
            if (activeStay is null)
            {
                continue;
            }

            var targetPropertyId = activeStay.PropertyId;
            var targetOwnerId = activeStay.PgOwnerId;
            var propertyName = activeStay.Property.Name;

            if (propertyId.HasValue && targetPropertyId != propertyId.Value)
            {
                continue;
            }

            var subject = $"Happy Birthday, {guest.FullName}! - {propertyName}";
            var body = $"Happy Birthday, {guest.FullName}! Wishing you a joyful and successful year ahead from all of us at {propertyName}.";

            foreach (var channel in channels)
            {
                var alreadySent = yearlyBirthdayLogs.Any(l => l.GuestId == guest.Id && l.Channel == channel);
                if (alreadySent)
                {
                    continue;
                }

                var result = await DispatchAsync(channel, guest.Phone, guest.Email, subject, body, cancellationToken);
                var status = result.Success ? CommunicationStatus.Sent : CommunicationStatus.Failed;

                _db.CommunicationLogs.Add(new CommunicationLog
                {
                    PgOwnerId = targetOwnerId,
                    PropertyId = targetPropertyId,
                    GuestId = guest.Id,
                    GuestName = guest.FullName,
                    RecipientPhone = WhatsAppLinkHelper.FormatE164(result.NormalizedPhone ?? guest.Phone),
                    ExternalMessageId = result.ExternalId,
                    ErrorMessage = result.Success ? null : result.ErrorMessage,
                    Type = CommunicationType.BirthdayWish,
                    Channel = channel,
                    MessageBody = body,
                    Status = status,
                    SentAt = DateTime.UtcNow
                });

                if (result.Success) birthdaySent++;
                else failedCount++;
            }
        }

        await _db.SaveChangesAsync(cancellationToken);

        return new DailyNotificationRunResultDto(
            today,
            tMinus3Sent,
            overdueSent,
            birthdaySent,
            failedCount);
    }

    public async Task<FestivalBroadcastResultDto> SendFestivalBroadcastAsync(
        FestivalBroadcastRequest request,
        int? resolvedOwnerId,
        CancellationToken cancellationToken = default)
    {
        var requestedChannels = new List<CommunicationChannel> { CommunicationChannel.WhatsApp };

        // Resolve target guests via active stays or scoped guest accounts within tenant boundaries
        var staysInScope = await _db.GuestStays
            .AsNoTracking()
            .Include(s => s.Property)
            .Include(s => s.GuestUser)
            .Where(s => s.IsActive && s.StayStatus == GuestStayStatus.Active && !s.CheckOutDate.HasValue && (!request.PropertyId.HasValue || s.PropertyId == request.PropertyId.Value))
            .Where(s => !resolvedOwnerId.HasValue || s.PgOwnerId == resolvedOwnerId.Value)
            .ToListAsync(cancellationToken);

        var targets = new Dictionary<int, (User Guest, int OwnerId, int PropertyId, string PropertyName)>();

        foreach (var stay in staysInScope)
        {
            if (stay.GuestUser.IsActive && !targets.ContainsKey(stay.GuestUserId))
            {
                targets[stay.GuestUserId] = (stay.GuestUser, stay.PgOwnerId, stay.PropertyId, stay.Property.Name);
            }
        }

        if (!request.ActiveGuestsOnly)
        {
            var scopedPropertyIds = await _db.PgProperties
                .AsNoTracking()
                .Where(p => !request.PropertyId.HasValue || p.Id == request.PropertyId.Value)
                .Where(p => !resolvedOwnerId.HasValue || p.OwnerId == resolvedOwnerId.Value)
                .ToDictionaryAsync(p => p.Id, p => p.Name, cancellationToken);

            var propIdsList = scopedPropertyIds.Keys.ToList();

            var extraGuests = await _db.Users
                .AsNoTracking()
                .Where(u =>
                    u.Role == UserRole.Guest &&
                    u.IsActive &&
                    u.PropertyId.HasValue &&
                    propIdsList.Contains(u.PropertyId.Value) &&
                    !u.GuestStays.Any(s => !s.IsActive || s.StayStatus == GuestStayStatus.CheckedOut || s.CheckOutDate.HasValue))
                .ToListAsync(cancellationToken);

            foreach (var g in extraGuests)
            {
                if (!targets.ContainsKey(g.Id) && g.ParentOwnerId.HasValue && g.PropertyId.HasValue)
                {
                    targets[g.Id] = (g, g.ParentOwnerId.Value, g.PropertyId.Value, scopedPropertyIds[g.PropertyId.Value]);
                }
            }
        }

        var sentCount = 0;
        var failedCount = 0;
        var createdLogs = new List<(CommunicationLog Log, string PropertyName, User Guest)>();

        foreach (var (_, target) in targets)
        {
            var renderedMessage = request.MessageBody
                .Replace("{GuestName}", target.Guest.FullName, StringComparison.OrdinalIgnoreCase)
                .Replace("{PropertyName}", target.PropertyName, StringComparison.OrdinalIgnoreCase)
                .Replace("{FestivalName}", request.FestivalName.Trim(), StringComparison.OrdinalIgnoreCase);

            var subject = $"{request.FestivalName.Trim()} Greetings from {target.PropertyName}";

            foreach (var channel in requestedChannels)
            {
                var result = await DispatchAsync(
                    channel,
                    target.Guest.Phone,
                    target.Guest.Email,
                    subject,
                    renderedMessage,
                    cancellationToken);

                var status = result.Success ? CommunicationStatus.Sent : CommunicationStatus.Failed;

                var log = new CommunicationLog
                {
                    PgOwnerId = target.OwnerId,
                    PropertyId = target.PropertyId,
                    GuestId = target.Guest.Id,
                    GuestName = target.Guest.FullName,
                    RecipientPhone = channel == CommunicationChannel.WhatsApp
                        ? WhatsAppLinkHelper.FormatE164(result.NormalizedPhone ?? target.Guest.Phone)
                        : target.Guest.Email,
                    ExternalMessageId = result.ExternalId,
                    ErrorMessage = result.Success ? null : result.ErrorMessage,
                    Type = CommunicationType.FestivalBroadcast,
                    Channel = channel,
                    MessageBody = renderedMessage,
                    Status = status,
                    SentAt = DateTime.UtcNow
                };

                _db.CommunicationLogs.Add(log);
                createdLogs.Add((log, target.PropertyName, target.Guest));

                if (result.Success) sentCount++;
                else failedCount++;
            }
        }

        if (createdLogs.Count > 0)
        {
            await _db.SaveChangesAsync(cancellationToken);
        }

        var logDtos = createdLogs.Select(x => DomainMappers.ToCommunicationLogDto(
            x.Log,
            x.PropertyName,
            x.Guest.FullName,
            x.Guest.Phone,
            x.Guest.Email)).ToList();

        return new FestivalBroadcastResultDto(
            request.FestivalName.Trim(),
            targets.Count,
            createdLogs.Count,
            sentCount,
            failedCount,
            logDtos);
    }

    private Task<NotificationDeliveryResult> DispatchAsync(
        CommunicationChannel channel,
        string phone,
        string email,
        string subject,
        string body,
        CancellationToken cancellationToken) =>
        channel switch
        {
            CommunicationChannel.WhatsApp => _whatsAppService.SendTextMessageAsync(phone, body, cancellationToken),
            _ => Task.FromResult(new NotificationDeliveryResult(false, false, null, $"Unsupported channel {channel}."))
        };
}
