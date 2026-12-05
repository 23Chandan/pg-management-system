using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PgManagement.Api.Data;
using PgManagement.Api.Domain.Entities;
using PgManagement.Api.Domain.Enums;
using PgManagement.Api.DTOs;

namespace PgManagement.Api.Services;

public interface IRentCalculationService
{
    DateOnly GetBillingToday();
    string FormatBillingMonth(int year, int month);
    bool TryParseBillingMonth(string billingMonth, out int year, out int month);

    RentCalculationBreakdownDto CalculateProRataRent(
        decimal agreedMonthlyRent,
        DateOnly checkInDate,
        DateOnly? checkOutDate,
        int year,
        int month);

    decimal CalculateInvoiceTotal(
        decimal baseRent,
        decimal electricityCharges,
        decimal otherCharges,
        decimal lateFee,
        decimal discount);

    InvoiceStatus ComputeInvoiceStatus(
        decimal totalAmount,
        decimal amountPaid,
        DateOnly dueDate,
        DateOnly asOfDate);

    Task<MonthlyBillingBatchResultDto> GenerateMonthlyInvoicesAsync(
        int year,
        int month,
        int? ownerId = null,
        int? propertyId = null,
        bool bypassTenantFilters = false,
        CancellationToken cancellationToken = default);

    Task<RentInvoiceDto> GenerateInvoiceForStayAsync(
        int stayId,
        int year,
        int month,
        decimal electricityCharges = 0m,
        decimal otherCharges = 0m,
        decimal discount = 0m,
        CancellationToken cancellationToken = default);

    Task<LateFeeRunResultDto> ApplyLateFeesAsync(
        DateOnly? asOfDate = null,
        int? ownerId = null,
        int? propertyId = null,
        bool bypassTenantFilters = false,
        CancellationToken cancellationToken = default);
}

public class RentCalculationService : IRentCalculationService
{
    private readonly AppDbContext _db;
    private readonly BillingOptions _options;

    public RentCalculationService(AppDbContext db, IOptions<BillingOptions> options)
    {
        _db = db;
        _options = options.Value;
    }

    public DateOnly GetBillingToday()
    {
        try
        {
            var tz = TimeZoneInfo.FindSystemTimeZoneById(_options.TimeZoneId);
            var localNow = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, tz);
            return DateOnly.FromDateTime(localNow);
        }
        catch (TimeZoneNotFoundException)
        {
            return DateOnly.FromDateTime(DateTime.UtcNow);
        }
    }

    public string FormatBillingMonth(int year, int month) => $"{year:D4}-{month:D2}";

    public bool TryParseBillingMonth(string billingMonth, out int year, out int month)
    {
        year = 0;
        month = 0;
        if (string.IsNullOrWhiteSpace(billingMonth))
        {
            return false;
        }

        if (!DateTime.TryParseExact(
            billingMonth.Trim(),
            "yyyy-MM",
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out var parsed))
        {
            return false;
        }

        year = parsed.Year;
        month = parsed.Month;
        return true;
    }

    public RentCalculationBreakdownDto CalculateProRataRent(
        decimal agreedMonthlyRent,
        DateOnly checkInDate,
        DateOnly? checkOutDate,
        int year,
        int month)
    {
        var daysInMonth = DateTime.DaysInMonth(year, month);
        var monthStart = new DateOnly(year, month, 1);
        var monthEnd = new DateOnly(year, month, daysInMonth);

        var periodStart = checkInDate > monthStart ? checkInDate : monthStart;
        var periodEnd = checkOutDate.HasValue && checkOutDate.Value < monthEnd
            ? checkOutDate.Value
            : monthEnd;

        var billingMonth = FormatBillingMonth(year, month);

        if (periodStart > periodEnd)
        {
            return new RentCalculationBreakdownDto(
                billingMonth,
                agreedMonthlyRent,
                daysInMonth,
                0,
                false,
                periodStart,
                periodEnd,
                0m);
        }

        var billableDays = periodEnd.DayNumber - periodStart.DayNumber + 1;
        var isProRata = billableDays < daysInMonth;

        var calculatedBaseRent = isProRata
            ? Math.Round((agreedMonthlyRent / daysInMonth) * billableDays, 2, MidpointRounding.AwayFromZero)
            : Math.Round(agreedMonthlyRent, 2, MidpointRounding.AwayFromZero);

        return new RentCalculationBreakdownDto(
            billingMonth,
            agreedMonthlyRent,
            daysInMonth,
            billableDays,
            isProRata,
            periodStart,
            periodEnd,
            calculatedBaseRent);
    }

    public decimal CalculateInvoiceTotal(
        decimal baseRent,
        decimal electricityCharges,
        decimal otherCharges,
        decimal lateFee,
        decimal discount)
    {
        var total = baseRent + electricityCharges + otherCharges + lateFee - discount;
        return Math.Max(0m, Math.Round(total, 2, MidpointRounding.AwayFromZero));
    }

    public InvoiceStatus ComputeInvoiceStatus(
        decimal totalAmount,
        decimal amountPaid,
        DateOnly dueDate,
        DateOnly asOfDate)
    {
        if (totalAmount <= 0m || amountPaid >= totalAmount)
        {
            return InvoiceStatus.Paid;
        }

        if (amountPaid > 0m)
        {
            return InvoiceStatus.Partial;
        }

        if (asOfDate > dueDate)
        {
            return InvoiceStatus.Overdue;
        }

        return InvoiceStatus.Unpaid;
    }

    public async Task<MonthlyBillingBatchResultDto> GenerateMonthlyInvoicesAsync(
        int year,
        int month,
        int? ownerId = null,
        int? propertyId = null,
        bool bypassTenantFilters = false,
        CancellationToken cancellationToken = default)
    {
        var billingMonth = FormatBillingMonth(year, month);
        var daysInMonth = DateTime.DaysInMonth(year, month);
        var monthStart = new DateOnly(year, month, 1);
        var monthEnd = new DateOnly(year, month, daysInMonth);
        var dueDay = Math.Clamp(_options.DueDayOfMonth, 1, daysInMonth);
        var dueDate = new DateOnly(year, month, dueDay);
        var today = GetBillingToday();

        IQueryable<GuestStay> staysQuery = bypassTenantFilters
            ? _db.GuestStays.IgnoreQueryFilters()
            : _db.GuestStays;

        staysQuery = staysQuery
            .Include(s => s.Property)
            .Include(s => s.GuestUser)
            .Include(s => s.Bed)
                .ThenInclude(b => b.Room)
            .Where(s =>
                s.CheckInDate <= monthEnd &&
                (s.IsActive || (s.CheckOutDate.HasValue && s.CheckOutDate.Value >= monthStart)));

        if (ownerId.HasValue)
        {
            staysQuery = staysQuery.Where(s => s.PgOwnerId == ownerId.Value);
        }

        if (propertyId.HasValue)
        {
            staysQuery = staysQuery.Where(s => s.PropertyId == propertyId.Value);
        }

        var candidateStays = await staysQuery.ToListAsync(cancellationToken);
        if (candidateStays.Count == 0)
        {
            return new MonthlyBillingBatchResultDto(billingMonth, 0, 0, new List<RentInvoiceDto>());
        }

        var stayIds = candidateStays.Select(s => s.Id).ToList();
        var roomIds = candidateStays
            .Where(s => s.Bed != null)
            .Select(s => s.Bed!.RoomId)
            .Distinct()
            .ToList();

        IQueryable<ElectricityReading> readingsQuery = bypassTenantFilters
            ? _db.ElectricityReadings.IgnoreQueryFilters()
            : _db.ElectricityReadings;

        var roomElectricityMap = roomIds.Count == 0
            ? new Dictionary<int, decimal>()
            : await readingsQuery
                .Where(er => er.BillingMonth == billingMonth && roomIds.Contains(er.RoomId))
                .ToDictionaryAsync(er => er.RoomId, er => er.SplitPerTenant, cancellationToken);

        IQueryable<RentInvoice> existingQuery = bypassTenantFilters
            ? _db.RentInvoices.IgnoreQueryFilters()
            : _db.RentInvoices;

        var existingStayIds = await existingQuery
            .Where(i => i.BillingMonth == billingMonth && stayIds.Contains(i.StayId))
            .Select(i => i.StayId)
            .ToHashSetAsync(cancellationToken);

        var createdInvoices = new List<RentInvoice>();
        var skippedCount = 0;

        foreach (var stay in candidateStays)
        {
            if (existingStayIds.Contains(stay.Id))
            {
                skippedCount++;
                continue;
            }

            var breakdown = CalculateProRataRent(
                stay.AgreedMonthlyRent,
                stay.CheckInDate,
                stay.CheckOutDate,
                year,
                month);

            if (breakdown.BillableDays <= 0)
            {
                continue;
            }

            var electricityShare = stay.Bed != null && roomElectricityMap.TryGetValue(stay.Bed.RoomId, out var share)
                ? share
                : 0m;

            var total = CalculateInvoiceTotal(breakdown.CalculatedBaseRent, electricityShare, 0m, 0m, 0m);
            var status = ComputeInvoiceStatus(total, 0m, dueDate, today);

            var invoice = new RentInvoice
            {
                PgOwnerId = stay.PgOwnerId,
                PropertyId = stay.PropertyId,
                StayId = stay.Id,
                BillingMonth = billingMonth,
                BaseRent = breakdown.CalculatedBaseRent,
                ElectricityCharges = electricityShare,
                OtherCharges = 0m,
                LateFee = 0m,
                Discount = 0m,
                TotalAmount = total,
                AmountPaid = 0m,
                DueDate = dueDate,
                Status = status,
                Property = stay.Property,
                Stay = stay
            };

            _db.RentInvoices.Add(invoice);
            createdInvoices.Add(invoice);
        }

        if (createdInvoices.Count > 0)
        {
            await _db.SaveChangesAsync(cancellationToken);
        }

        return new MonthlyBillingBatchResultDto(
            billingMonth,
            createdInvoices.Count,
            skippedCount,
            createdInvoices.Select(DomainMappers.ToRentInvoiceDto).ToList());
    }

    public async Task<RentInvoiceDto> GenerateInvoiceForStayAsync(
        int stayId,
        int year,
        int month,
        decimal electricityCharges = 0m,
        decimal otherCharges = 0m,
        decimal discount = 0m,
        CancellationToken cancellationToken = default)
    {
        var stay = await _db.GuestStays
            .Include(s => s.Property)
            .Include(s => s.GuestUser)
            .Include(s => s.Bed)
                .ThenInclude(b => b.Room)
            .FirstOrDefaultAsync(s => s.Id == stayId, cancellationToken)
            ?? throw new KeyNotFoundException("Guest stay not found in your scope.");

        var billingMonth = FormatBillingMonth(year, month);

        var alreadyExists = await _db.RentInvoices
            .AnyAsync(i => i.StayId == stay.Id && i.BillingMonth == billingMonth, cancellationToken);

        if (alreadyExists)
        {
            throw new InvalidOperationException($"An invoice for stay {stay.Id} in billing month {billingMonth} already exists.");
        }

        var breakdown = CalculateProRataRent(
            stay.AgreedMonthlyRent,
            stay.CheckInDate,
            stay.CheckOutDate,
            year,
            month);

        if (breakdown.BillableDays <= 0)
        {
            throw new InvalidOperationException($"Stay {stay.Id} has no billable days in {billingMonth}.");
        }

        var daysInMonth = DateTime.DaysInMonth(year, month);
        var dueDay = Math.Clamp(_options.DueDayOfMonth, 1, daysInMonth);
        var dueDate = new DateOnly(year, month, dueDay);
        if (dueDate < breakdown.PeriodStart)
        {
            dueDate = breakdown.PeriodStart.AddDays(Math.Max(1, _options.DueDayOfMonth));
            if (dueDate.Month != month)
            {
                dueDate = new DateOnly(year, month, daysInMonth);
            }
        }

        var effectiveElectricity = electricityCharges;
        if (effectiveElectricity == 0m && stay.Bed != null)
        {
            var reading = await _db.ElectricityReadings
                .AsNoTracking()
                .FirstOrDefaultAsync(er => er.RoomId == stay.Bed.RoomId && er.BillingMonth == billingMonth, cancellationToken);
            if (reading is not null)
            {
                effectiveElectricity = reading.SplitPerTenant;
            }
        }

        var today = GetBillingToday();
        var total = CalculateInvoiceTotal(
            breakdown.CalculatedBaseRent,
            effectiveElectricity,
            otherCharges,
            0m,
            discount);

        var invoice = new RentInvoice
        {
            PgOwnerId = stay.PgOwnerId,
            PropertyId = stay.PropertyId,
            StayId = stay.Id,
            BillingMonth = billingMonth,
            BaseRent = breakdown.CalculatedBaseRent,
            ElectricityCharges = Math.Round(effectiveElectricity, 2),
            OtherCharges = Math.Round(otherCharges, 2),
            LateFee = 0m,
            Discount = Math.Round(discount, 2),
            TotalAmount = total,
            AmountPaid = 0m,
            DueDate = dueDate,
            Status = ComputeInvoiceStatus(total, 0m, dueDate, today),
            Property = stay.Property,
            Stay = stay
        };

        _db.RentInvoices.Add(invoice);
        await _db.SaveChangesAsync(cancellationToken);

        return DomainMappers.ToRentInvoiceDto(invoice);
    }

    public async Task<LateFeeRunResultDto> ApplyLateFeesAsync(
        DateOnly? asOfDate = null,
        int? ownerId = null,
        int? propertyId = null,
        bool bypassTenantFilters = false,
        CancellationToken cancellationToken = default)
    {
        var effectiveDate = asOfDate ?? GetBillingToday();
        var graceDays = Math.Max(0, _options.GraceDays);
        var lateFeePerDay = Math.Max(0m, _options.LateFeePerDay);
        var maxLateFee = Math.Max(0m, _options.MaxLateFee);

        IQueryable<RentInvoice> query = bypassTenantFilters
            ? _db.RentInvoices.IgnoreQueryFilters()
            : _db.RentInvoices;

        query = query.Where(i =>
            i.Status != InvoiceStatus.Paid &&
            i.AmountPaid < i.TotalAmount &&
            effectiveDate > i.DueDate);

        if (ownerId.HasValue)
        {
            query = query.Where(i => i.PgOwnerId == ownerId.Value);
        }

        if (propertyId.HasValue)
        {
            query = query.Where(i => i.PropertyId == propertyId.Value);
        }

        var candidates = await query.ToListAsync(cancellationToken);
        var updatedCount = 0;
        var totalFeesAdded = 0m;

        foreach (var invoice in candidates)
        {
            var changed = false;

            if (invoice.AmountPaid == 0m && invoice.Status != InvoiceStatus.Overdue)
            {
                invoice.Status = InvoiceStatus.Overdue;
                changed = true;
            }

            var graceDeadline = invoice.DueDate.AddDays(graceDays);
            if (effectiveDate > graceDeadline && lateFeePerDay > 0m)
            {
                var overdueDays = effectiveDate.DayNumber - graceDeadline.DayNumber;
                var computedLateFee = Math.Min(maxLateFee, Math.Round(overdueDays * lateFeePerDay, 2));

                if (computedLateFee > invoice.LateFee)
                {
                    var delta = computedLateFee - invoice.LateFee;
                    invoice.LateFee = computedLateFee;
                    invoice.TotalAmount = CalculateInvoiceTotal(
                        invoice.BaseRent,
                        invoice.ElectricityCharges,
                        invoice.OtherCharges,
                        invoice.LateFee,
                        invoice.Discount);
                    invoice.Status = ComputeInvoiceStatus(invoice.TotalAmount, invoice.AmountPaid, invoice.DueDate, effectiveDate);
                    totalFeesAdded += delta;
                    changed = true;
                }
            }

            if (changed)
            {
                updatedCount++;
            }
        }

        if (updatedCount > 0)
        {
            await _db.SaveChangesAsync(cancellationToken);
        }

        return new LateFeeRunResultDto(effectiveDate, updatedCount, totalFeesAdded);
    }
}
