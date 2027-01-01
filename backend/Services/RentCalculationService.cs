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

    public static string NormalizeBillingCycleType(string? billingCycleType) =>
        string.Equals(billingCycleType?.Trim(), "CalendarFirst", StringComparison.OrdinalIgnoreCase)
            ? "CalendarFirst"
            : "Anniversary";

    public static (string BillingCycleType, decimal InitialRent, DateOnly NextDueDate, int? ProrataDays, decimal? ProrataAmount)
        ComputeBillingCycleTerms(DateOnly checkInDate, decimal monthlyRent, string? billingCycleType)
    {
        var normalized = NormalizeBillingCycleType(billingCycleType);
        var roundedMonthly = Math.Round(Math.Max(0m, monthlyRent), 2, MidpointRounding.AwayFromZero);

        if (normalized == "CalendarFirst")
        {
            var firstOfCurrent = new DateOnly(checkInDate.Year, checkInDate.Month, 1);
            if (checkInDate.Day == 1)
            {
                return (normalized, roundedMonthly, firstOfCurrent.AddMonths(1), null, null);
            }

            var daysInMonth = DateTime.DaysInMonth(checkInDate.Year, checkInDate.Month);
            var remainingDays = daysInMonth - checkInDate.Day + 1;
            var prorata = Math.Round((roundedMonthly / daysInMonth) * remainingDays, 0, MidpointRounding.AwayFromZero);
            var initialPlusNextMonth = prorata + roundedMonthly;
            var nextDueAfterIncludedMonth = firstOfCurrent.AddMonths(2);
            return (normalized, initialPlusNextMonth, nextDueAfterIncludedMonth, remainingDays, prorata);
        }

        // Anniversary: same day next month (DateOnly.AddMonths clamps month-end cleanly, e.g. Jan 31 -> Feb 28/29)
        var nextAnniversary = checkInDate.AddMonths(1);
        return (normalized, roundedMonthly, nextAnniversary, null, null);
    }

    public static DateOnly ComputeMonthlyDueDate(DateOnly checkInDate, int year, int month, string? billingCycleType = "Anniversary")
    {
        var normalized = NormalizeBillingCycleType(billingCycleType);
        if (normalized == "CalendarFirst")
        {
            if (year == checkInDate.Year && month == checkInDate.Month)
            {
                var firstOfCurrent = new DateOnly(checkInDate.Year, checkInDate.Month, 1);
                return checkInDate.Day == 1 ? firstOfCurrent.AddMonths(1) : firstOfCurrent.AddMonths(2);
            }

            return new DateOnly(year, month, 1);
        }

        if (year == checkInDate.Year && month == checkInDate.Month)
        {
            // DateOnly.AddMonths(1) clamps safely (e.g., Jan 31 -> Feb 28/29)
            return checkInDate.AddMonths(1);
        }

        var daysInMonth = DateTime.DaysInMonth(year, month);
        var anchoredDay = Math.Min(checkInDate.Day, daysInMonth);
        return new DateOnly(year, month, anchoredDay);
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
        var today = GetBillingToday();

        IQueryable<GuestStay> staysQuery = bypassTenantFilters
            ? _db.GuestStays.IgnoreQueryFilters()
            : _db.GuestStays;

        staysQuery = staysQuery
            .Include(s => s.Property)
            .Include(s => s.GuestUser)
            .Include(s => s.Bed)
                .ThenInclude(b => b.Unit)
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
            .Select(s => s.Bed!.UnitId)
            .Distinct()
            .ToList();

        IQueryable<ElectricityReading> readingsQuery = bypassTenantFilters
            ? _db.ElectricityReadings.IgnoreQueryFilters()
            : _db.ElectricityReadings;

        var roomElectricityMap = roomIds.Count == 0
            ? new Dictionary<int, decimal>()
            : await readingsQuery
                .Where(er => er.BillingMonth == billingMonth && roomIds.Contains(er.UnitId))
                .ToDictionaryAsync(er => er.UnitId, er => er.SplitPerTenant, cancellationToken);

        IQueryable<AcMeterReading> acReadingsQuery = bypassTenantFilters
            ? _db.AcMeterReadings.IgnoreQueryFilters()
            : _db.AcMeterReadings;

        var acWindowStart = monthStart.AddMonths(-1);
        var acReadingsByRoom = roomIds.Count == 0
            ? new Dictionary<int, List<AcMeterReading>>()
            : (await acReadingsQuery
                .AsNoTracking()
                .Where(r => roomIds.Contains(r.RoomId) && r.ReadingDate >= acWindowStart && r.ReadingDate <= monthEnd)
                .OrderBy(r => r.ReadingDate)
                .ThenBy(r => r.CreatedAt)
                .ToListAsync(cancellationToken))
                .GroupBy(r => r.RoomId)
                .ToDictionary(g => g.Key, g => g.ToList());

        var staysByRoom = candidateStays
            .Where(s => s.Bed != null)
            .GroupBy(s => s.Bed!.UnitId)
            .ToDictionary(g => g.Key, g => g.ToList());

        IQueryable<RentInvoice> existingQuery = bypassTenantFilters
            ? _db.RentInvoices.IgnoreQueryFilters()
            : _db.RentInvoices;

        var existingStayIds = await existingQuery
            .Where(i => i.BillingMonth == billingMonth && stayIds.Contains(i.StayId))
            .Select(i => i.StayId)
            .ToHashSetAsync(cancellationToken);

        var createdInvoices = new List<RentInvoice>();
        var skippedCount = 0;

        var propertyIds = candidateStays.Select(s => s.PropertyId).Distinct().ToList();
        IQueryable<BillingRule> rulesQuery = bypassTenantFilters
            ? _db.BillingRules.IgnoreQueryFilters()
            : _db.BillingRules;
        var rentIncreaseRules = propertyIds.Count == 0
            ? new List<BillingRule>()
            : await rulesQuery
                .AsNoTracking()
                .Where(r => r.IsActive &&
                            r.RuleType == "RentIncrease" &&
                            propertyIds.Contains(r.PropertyId) &&
                            r.EffectiveMonth != null &&
                            string.Compare(r.EffectiveMonth, billingMonth) <= 0)
                .OrderByDescending(r => r.EffectiveMonth)
                .ThenByDescending(r => r.CreatedAtUtc)
                .ToListAsync(cancellationToken);

        foreach (var stay in candidateStays)
        {
            if (existingStayIds.Contains(stay.Id))
            {
                skippedCount++;
                continue;
            }

            // Precedence: Room-level RentIncrease rule overrides PG-level rule
            var stayRoomId = stay.Bed?.UnitId;
            var matchingIncrease = rentIncreaseRules.FirstOrDefault(r => r.PropertyId == stay.PropertyId && stayRoomId.HasValue && r.RoomId == stayRoomId.Value)
                ?? rentIncreaseRules.FirstOrDefault(r => r.PropertyId == stay.PropertyId && r.RoomId == null);
            var effectiveMonthlyRent = matchingIncrease?.RentDeltaAmount is > 0m
                ? stay.AgreedMonthlyRent + matchingIncrease.RentDeltaAmount.Value
                : stay.AgreedMonthlyRent;

            var breakdown = CalculateProRataRent(
                effectiveMonthlyRent,
                stay.CheckInDate,
                stay.CheckOutDate,
                year,
                month);

            if (breakdown.BillableDays <= 0)
            {
                continue;
            }

            var stayDueDate = ComputeMonthlyDueDate(stay.CheckInDate, year, month, stay.BillingCycleType);

            decimal electricityShare = 0m;
            string? acBillBreakdown = null;
            if (stay.Bed?.Unit?.HasAcMeter == true)
            {
                var (periodStart, periodEnd) = ResolveStayAcPeriod(stay, year, month, monthStart, monthEnd, stayDueDate);
                var roomReadings = acReadingsByRoom.TryGetValue(stay.Bed.UnitId, out var rList)
                    ? rList
                    : new List<AcMeterReading>();
                var roomStays = staysByRoom.TryGetValue(stay.Bed.UnitId, out var sList)
                    ? sList
                    : new List<GuestStay> { stay };
                (electricityShare, acBillBreakdown) = CalculateAcElectricityShareForStay(
                    stay, roomReadings, roomStays, periodStart, periodEnd);
            }
            else if (stay.Bed != null && roomElectricityMap.TryGetValue(stay.Bed.UnitId, out var share))
            {
                electricityShare = share;
            }

            var total = CalculateInvoiceTotal(breakdown.CalculatedBaseRent, electricityShare, 0m, 0m, 0m);
            var status = ComputeInvoiceStatus(total, 0m, stayDueDate, today);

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
                DueDate = stayDueDate,
                Status = status,
                AcBillBreakdown = acBillBreakdown,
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
            createdInvoices.Select(i => DomainMappers.ToRentInvoiceDto(i)).ToList());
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
                .ThenInclude(b => b.Unit)
            .FirstOrDefaultAsync(s => s.Id == stayId, cancellationToken)
            ?? throw new KeyNotFoundException("Guest stay not found in your scope.");

        var billingMonth = FormatBillingMonth(year, month);

        var alreadyExists = await _db.RentInvoices
            .AnyAsync(i => i.StayId == stay.Id && i.BillingMonth == billingMonth, cancellationToken);

        if (alreadyExists)
        {
            throw new InvalidOperationException($"An invoice for stay {stay.Id} in billing month {billingMonth} already exists.");
        }

        var stayRoomId = stay.Bed?.UnitId;
        var rentIncreaseRules = await _db.BillingRules
            .AsNoTracking()
            .Where(r => r.IsActive &&
                        r.RuleType == "RentIncrease" &&
                        r.PropertyId == stay.PropertyId &&
                        r.EffectiveMonth != null &&
                        string.Compare(r.EffectiveMonth, billingMonth) <= 0)
            .OrderByDescending(r => r.EffectiveMonth)
            .ThenByDescending(r => r.CreatedAtUtc)
            .ToListAsync(cancellationToken);

        var matchingIncrease = rentIncreaseRules.FirstOrDefault(r => stayRoomId.HasValue && r.RoomId == stayRoomId.Value)
            ?? rentIncreaseRules.FirstOrDefault(r => r.RoomId == null);
        var effectiveMonthlyRent = matchingIncrease?.RentDeltaAmount is > 0m
            ? stay.AgreedMonthlyRent + matchingIncrease.RentDeltaAmount.Value
            : stay.AgreedMonthlyRent;

        var breakdown = CalculateProRataRent(
            effectiveMonthlyRent,
            stay.CheckInDate,
            stay.CheckOutDate,
            year,
            month);

        if (breakdown.BillableDays <= 0)
        {
            throw new InvalidOperationException($"Stay {stay.Id} has no billable days in {billingMonth}.");
        }

        var dueDate = ComputeMonthlyDueDate(stay.CheckInDate, year, month, stay.BillingCycleType);

        var effectiveElectricity = electricityCharges;
        string? acBillBreakdown = null;
        if (effectiveElectricity == 0m && stay.Bed != null)
        {
            if (stay.Bed.Unit?.HasAcMeter == true)
            {
                var daysInMonth = DateTime.DaysInMonth(year, month);
                var monthStart = new DateOnly(year, month, 1);
                var monthEnd = new DateOnly(year, month, daysInMonth);
                var (periodStart, periodEnd) = ResolveStayAcPeriod(stay, year, month, monthStart, monthEnd, dueDate);

                var roomReadings = await _db.AcMeterReadings
                    .AsNoTracking()
                    .Where(r => r.RoomId == stay.Bed.UnitId && r.ReadingDate >= periodStart.AddMonths(-1) && r.ReadingDate <= periodEnd)
                    .OrderBy(r => r.ReadingDate)
                    .ThenBy(r => r.CreatedAt)
                    .ToListAsync(cancellationToken);

                var roomStays = await _db.GuestStays
                    .AsNoTracking()
                    .Include(s => s.Bed)
                    .Where(s => s.Bed != null && s.Bed.UnitId == stay.Bed.UnitId &&
                                s.CheckInDate <= periodEnd &&
                                (s.IsActive || (s.CheckOutDate.HasValue && s.CheckOutDate.Value >= periodStart)))
                    .ToListAsync(cancellationToken);

                (effectiveElectricity, acBillBreakdown) = CalculateAcElectricityShareForStay(
                    stay, roomReadings, roomStays, periodStart, periodEnd);
            }
            else
            {
                var reading = await _db.ElectricityReadings
                    .AsNoTracking()
                    .FirstOrDefaultAsync(er => er.UnitId == stay.Bed.UnitId && er.BillingMonth == billingMonth, cancellationToken);
                if (reading is not null)
                {
                    effectiveElectricity = reading.SplitPerTenant;
                }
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
            AcBillBreakdown = acBillBreakdown,
            Property = stay.Property,
            Stay = stay
        };

        _db.RentInvoices.Add(invoice);
        await _db.SaveChangesAsync(cancellationToken);

        return DomainMappers.ToRentInvoiceDto(invoice);
    }

    private static (DateOnly PeriodStart, DateOnly PeriodEnd) ResolveStayAcPeriod(
        GuestStay stay,
        int year,
        int month,
        DateOnly monthStart,
        DateOnly monthEnd,
        DateOnly dueDate)
    {
        if (NormalizeBillingCycleType(stay.BillingCycleType) == "Anniversary")
        {
            var end = dueDate;
            var start = end.AddMonths(-1).AddDays(1);
            return (start, end);
        }

        return (monthStart, monthEnd);
    }

    private static (decimal TotalShare, string? Breakdown) CalculateAcElectricityShareForStay(
        GuestStay targetStay,
        IReadOnlyList<AcMeterReading> roomReadings,
        IReadOnlyList<GuestStay> roomStays,
        DateOnly periodStart,
        DateOnly periodEnd)
    {
        if (roomReadings.Count == 0)
        {
            return (0m, null);
        }

        var periodReadings = roomReadings
            .Where(r => r.ReadingDate >= periodStart && r.ReadingDate <= periodEnd && r.ConsumedUnits > 0m && r.TotalBillAmount > 0m)
            .OrderBy(r => r.ReadingDate)
            .ThenBy(r => r.CreatedAt)
            .ToList();

        if (periodReadings.Count == 0)
        {
            return (0m, null);
        }

        decimal totalShare = 0m;
        var breakdownParts = new List<string>();
        DateOnly? previousSlabEnd = null;

        foreach (var reading in periodReadings)
        {
            var priorReading = roomReadings
                .Where(r => r.Id != reading.Id && (r.ReadingDate < reading.ReadingDate || (r.ReadingDate == reading.ReadingDate && r.CreatedAt < reading.CreatedAt)))
                .OrderByDescending(r => r.ReadingDate)
                .ThenByDescending(r => r.CreatedAt)
                .FirstOrDefault();

            var slabStart = previousSlabEnd.HasValue
                ? previousSlabEnd.Value.AddDays(1)
                : (priorReading != null && priorReading.ReadingDate >= periodStart ? priorReading.ReadingDate.AddDays(1) : periodStart);
            if (slabStart > reading.ReadingDate)
            {
                slabStart = reading.ReadingDate;
            }
            var slabEnd = reading.ReadingDate;
            previousSlabEnd = slabEnd;

            var totalGuestDays = 0;
            var targetStayDays = 0;

            foreach (var s in roomStays)
            {
                if (s.CheckInDate > slabEnd || (s.CheckOutDate.HasValue && s.CheckOutDate.Value < slabStart))
                {
                    continue;
                }

                var overlapStart = s.CheckInDate > slabStart ? s.CheckInDate : slabStart;
                var overlapEnd = s.CheckOutDate.HasValue && s.CheckOutDate.Value < slabEnd ? s.CheckOutDate.Value : slabEnd;
                var days = overlapEnd.DayNumber - overlapStart.DayNumber + 1;
                if (days <= 0)
                {
                    continue;
                }

                totalGuestDays += days;
                if (s.Id == targetStay.Id)
                {
                    targetStayDays = days;
                }
            }

            if (totalGuestDays > 0 && targetStayDays > 0)
            {
                var share = Math.Round(reading.TotalBillAmount * targetStayDays / totalGuestDays, 2, MidpointRounding.AwayFromZero);
                if (share > 0m)
                {
                    totalShare += share;
                    breakdownParts.Add(
                        $"{slabStart:dd MMM}-{slabEnd:dd MMM}: {reading.PreviousReading:0.##}->{reading.CurrentReading:0.##} ({reading.ConsumedUnits:0.##}u @ INR {reading.RatePerUnit:0.##}), {targetStayDays}/{totalGuestDays}d = INR {share:N2}");
                }
            }
        }

        if (totalShare <= 0m)
        {
            return (0m, null);
        }

        var combinedBreakdown = string.Join("; ", breakdownParts);
        if (combinedBreakdown.Length > 980)
        {
            combinedBreakdown = combinedBreakdown[..977] + "...";
        }

        return (Math.Round(totalShare, 2, MidpointRounding.AwayFromZero), combinedBreakdown);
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

        query = query
            .Include(i => i.Stay)
                .ThenInclude(s => s.Bed)
            .Where(i =>
                i.Status != InvoiceStatus.Paid &&
                i.AmountPaid < i.TotalAmount &&
                effectiveDate > i.DueDate &&
                i.Stay.StayStatus != GuestStayStatus.PendingVerification);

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

        var candidatePropertyIds = candidates.Select(i => i.PropertyId).Distinct().ToList();
        IQueryable<BillingRule> lateRulesQuery = bypassTenantFilters
            ? _db.BillingRules.IgnoreQueryFilters()
            : _db.BillingRules;
        var activeLateRules = candidatePropertyIds.Count == 0
            ? new List<BillingRule>()
            : await lateRulesQuery
                .AsNoTracking()
                .Where(r => r.IsActive && r.RuleType == "LateFee" && candidatePropertyIds.Contains(r.PropertyId))
                .OrderByDescending(r => r.CreatedAtUtc)
                .ToListAsync(cancellationToken);

        foreach (var invoice in candidates)
        {
            var changed = false;

            if (invoice.AmountPaid == 0m && invoice.Status != InvoiceStatus.Overdue)
            {
                invoice.Status = InvoiceStatus.Overdue;
                changed = true;
            }

            // Precedence: Room-level LateFee rule overrides PG-level rule, else global Billing options
            var roomId = invoice.Stay?.Bed?.UnitId;
            var rule = activeLateRules.FirstOrDefault(r => r.PropertyId == invoice.PropertyId && roomId.HasValue && r.RoomId == roomId.Value)
                ?? activeLateRules.FirstOrDefault(r => r.PropertyId == invoice.PropertyId && r.RoomId == null);

            var effGraceDays = rule is not null ? Math.Max(0, rule.GraceDays) : graceDays;
            var graceDeadline = invoice.DueDate.AddDays(effGraceDays);

            if (effectiveDate > graceDeadline)
            {
                decimal computedLateFee = 0m;
                if (rule is not null && rule.LateFeeAmount is > 0m)
                {
                    if (string.Equals(rule.LateFeeType, "Fixed", StringComparison.OrdinalIgnoreCase))
                    {
                        computedLateFee = Math.Round(rule.LateFeeAmount.Value, 2, MidpointRounding.AwayFromZero);
                    }
                    else
                    {
                        var overdueDays = effectiveDate.DayNumber - graceDeadline.DayNumber;
                        computedLateFee = Math.Round(overdueDays * rule.LateFeeAmount.Value, 2, MidpointRounding.AwayFromZero);
                    }

                    if (rule.MaxLateFeeCap.HasValue && rule.MaxLateFeeCap.Value > 0m)
                    {
                        computedLateFee = Math.Min(rule.MaxLateFeeCap.Value, computedLateFee);
                    }
                }
                else if (lateFeePerDay > 0m)
                {
                    var overdueDays = effectiveDate.DayNumber - graceDeadline.DayNumber;
                    computedLateFee = Math.Min(maxLateFee, Math.Round(overdueDays * lateFeePerDay, 2));
                }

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
