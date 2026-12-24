using System.Globalization;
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
public class ExpensesController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ITenantContext _tenantContext;

    public ExpensesController(AppDbContext db, ITenantContext tenantContext)
    {
        _db = db;
        _tenantContext = tenantContext;
    }

    [HttpGet]
    public async Task<ActionResult<List<PropertyExpenseDto>>> GetExpenses(
        [FromQuery] int? propertyId = null,
        [FromQuery] ExpenseCategory? category = null,
        [FromQuery] string? month = null)
    {
        if (propertyId.HasValue &&
            _tenantContext.RestrictToAssignedProperties &&
            !_tenantContext.AssignedPropertyIds.Contains(propertyId.Value))
        {
            return Forbid();
        }

        var query = _db.PropertyExpenses
            .AsNoTracking()
            .Include(e => e.Property)
            .Include(e => e.RecordedByUser)
            .AsQueryable();

        if (propertyId.HasValue)
        {
            query = query.Where(e => e.PropertyId == propertyId.Value);
        }

        if (category.HasValue)
        {
            query = query.Where(e => e.Category == category.Value);
        }

        if (!string.IsNullOrWhiteSpace(month))
        {
            if (!TryParseMonthRange(month, out var startDate, out var endDate))
            {
                return BadRequest(new { message = "Month must be in YYYY-MM format." });
            }

            query = query.Where(e => e.ExpenseDate >= startDate && e.ExpenseDate <= endDate);
        }

        var expenses = await query
            .OrderByDescending(e => e.ExpenseDate)
            .ThenByDescending(e => e.Id)
            .ToListAsync();

        return Ok(expenses.Select(e => new PropertyExpenseDto(
            e.Id,
            e.PgOwnerId,
            e.PropertyId,
            e.Property.Name,
            e.Category,
            e.Amount,
            e.ExpenseDate,
            e.Notes,
            e.RecordedByUserId,
            e.RecordedByUser.FullName,
            e.CreatedAt)).ToList());
    }

    [HttpPost]
    public async Task<ActionResult<PropertyExpenseDto>> CreateExpense([FromBody] CreatePropertyExpenseRequest request)
    {
        if (_tenantContext.RestrictToAssignedProperties &&
            !_tenantContext.AssignedPropertyIds.Contains(request.PropertyId))
        {
            return Forbid();
        }

        var property = await _db.PgProperties
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == request.PropertyId);

        if (property is null)
        {
            return NotFound(new { message = "Property not found in your scope." });
        }

        var userId = _tenantContext.CurrentUserId!.Value;
        var user = await _db.Users.AsNoTracking().FirstAsync(u => u.Id == userId);

        var expense = new PropertyExpense
        {
            PgOwnerId = property.OwnerId,
            PropertyId = property.Id,
            Category = request.Category,
            Amount = Math.Round(request.Amount, 2, MidpointRounding.AwayFromZero),
            ExpenseDate = request.ExpenseDate,
            Notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim(),
            RecordedByUserId = userId,
            CreatedAt = DateTime.UtcNow
        };

        _db.PropertyExpenses.Add(expense);
        await _db.SaveChangesAsync();

        return Ok(new PropertyExpenseDto(
            expense.Id,
            expense.PgOwnerId,
            expense.PropertyId,
            property.Name,
            expense.Category,
            expense.Amount,
            expense.ExpenseDate,
            expense.Notes,
            expense.RecordedByUserId,
            user.FullName,
            expense.CreatedAt));
    }

    [HttpDelete("{id:int}")]
    [Authorize(Roles = "SuperAdmin,PgOwner")]
    public async Task<IActionResult> DeleteExpense(int id)
    {
        var expense = await _db.PropertyExpenses.FirstOrDefaultAsync(e => e.Id == id);
        if (expense is null)
        {
            return NotFound(new { message = "Expense record not found in your scope." });
        }

        _db.PropertyExpenses.Remove(expense);
        await _db.SaveChangesAsync();
        return Ok(new { message = "Expense record deleted.", id });
    }

    [HttpGet("profit-ledger")]
    public async Task<ActionResult<ProfitLedgerDto>> GetProfitLedger(
        [FromQuery] int? propertyId = null,
        [FromQuery] string? month = null)
    {
        if (propertyId.HasValue &&
            _tenantContext.RestrictToAssignedProperties &&
            !_tenantContext.AssignedPropertyIds.Contains(propertyId.Value))
        {
            return Forbid();
        }

        DateOnly? startDate = null;
        DateOnly? endDate = null;
        string? normalizedMonth = null;

        if (!string.IsNullOrWhiteSpace(month))
        {
            if (!TryParseMonthRange(month, out var s, out var e))
            {
                return BadRequest(new { message = "Month must be in YYYY-MM format." });
            }
            startDate = s;
            endDate = e;
            normalizedMonth = month.Trim();
        }

        var propertiesQuery = _db.PgProperties.AsNoTracking().AsQueryable();
        if (propertyId.HasValue)
        {
            propertiesQuery = propertiesQuery.Where(p => p.Id == propertyId.Value);
        }
        var properties = await propertiesQuery.OrderBy(p => p.Name).ToListAsync();

        // 1. Approved rent payments
        var rentTxQuery = _db.PaymentTransactions
            .AsNoTracking()
            .Where(pt => pt.ApprovalStatus == PaymentApprovalStatus.Approved);
        if (propertyId.HasValue)
        {
            rentTxQuery = rentTxQuery.Where(pt => pt.PropertyId == propertyId.Value);
        }
        if (startDate.HasValue && endDate.HasValue)
        {
            var startUtc = DateTime.SpecifyKind(startDate.Value.ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc);
            var endUtc = DateTime.SpecifyKind(endDate.Value.ToDateTime(TimeOnly.MaxValue), DateTimeKind.Utc);
            rentTxQuery = rentTxQuery.Where(pt => pt.PaidAt >= startUtc && pt.PaidAt <= endUtc);
        }
        var rentTransactions = await rentTxQuery
            .Select(pt => new { pt.PropertyId, pt.Amount })
            .ToListAsync();

        // 2. Paid onboarding payments
        var onboardingQuery = _db.OnboardingPayments
            .AsNoTracking()
            .Where(op => op.PaymentStatus == OnboardingPaymentStatus.Paid);
        if (propertyId.HasValue)
        {
            onboardingQuery = onboardingQuery.Where(op => op.PropertyId == propertyId.Value);
        }
        if (startDate.HasValue && endDate.HasValue)
        {
            var startUtc = DateTime.SpecifyKind(startDate.Value.ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc);
            var endUtc = DateTime.SpecifyKind(endDate.Value.ToDateTime(TimeOnly.MaxValue), DateTimeKind.Utc);
            onboardingQuery = onboardingQuery.Where(op => (op.PaidDate ?? op.CreatedAt) >= startUtc && (op.PaidDate ?? op.CreatedAt) <= endUtc);
        }
        var onboardingPayments = await onboardingQuery
            .Select(op => new { op.PropertyId, op.Amount })
            .ToListAsync();

        // 3. Property Expenses
        var expenseQuery = _db.PropertyExpenses.AsNoTracking().AsQueryable();
        if (propertyId.HasValue)
        {
            expenseQuery = expenseQuery.Where(e => e.PropertyId == propertyId.Value);
        }
        if (startDate.HasValue && endDate.HasValue)
        {
            expenseQuery = expenseQuery.Where(e => e.ExpenseDate >= startDate.Value && e.ExpenseDate <= endDate.Value);
        }
        var expenses = await expenseQuery
            .Select(e => new { e.PropertyId, e.Category, e.Amount })
            .ToListAsync();

        // 4. Staff Salary Payments
        var salaryQuery = _db.StaffSalaryPayments.AsNoTracking().AsQueryable();
        if (propertyId.HasValue)
        {
            salaryQuery = salaryQuery.Where(sp => sp.PropertyId == propertyId.Value);
        }
        if (!string.IsNullOrWhiteSpace(normalizedMonth))
        {
            salaryQuery = salaryQuery.Where(sp => sp.Month == normalizedMonth);
        }
        var salaryPayments = await salaryQuery
            .Select(sp => new { sp.PropertyId, sp.AmountPaid })
            .ToListAsync();

        var rentRevenue = rentTransactions.Sum(pt => pt.Amount);
        var onboardingRevenue = onboardingPayments.Sum(op => op.Amount);
        var totalRevenue = rentRevenue + onboardingRevenue;
        var propertyExpensesTotal = expenses.Sum(e => e.Amount);
        var staffSalaryTotal = salaryPayments.Sum(sp => sp.AmountPaid);
        var totalExpenses = propertyExpensesTotal + staffSalaryTotal;
        var netProfit = totalRevenue - totalExpenses;
        var profitMarginPercent = totalRevenue > 0m
            ? Math.Round((netProfit / totalRevenue) * 100m, 2, MidpointRounding.AwayFromZero)
            : 0m;

        var categoryMap = Enum.GetValues<ExpenseCategory>()
            .ToDictionary(c => c.ToString(), c => expenses.Where(e => e.Category == c).Sum(e => e.Amount));
        categoryMap[ExpenseCategory.Salary.ToString()] += staffSalaryTotal;

        var categoryBreakdown = categoryMap
            .Select(kvp => new ExpenseCategorySummaryDto(kvp.Key, kvp.Value))
            .OrderByDescending(c => c.TotalAmount)
            .ToList();

        var propertyBreakdown = properties.Select(p =>
        {
            var rev = rentTransactions.Where(pt => pt.PropertyId == p.Id).Sum(pt => pt.Amount)
                    + onboardingPayments.Where(op => op.PropertyId == p.Id).Sum(op => op.Amount);
            var exp = expenses.Where(e => e.PropertyId == p.Id).Sum(e => e.Amount)
                    + salaryPayments.Where(sp => sp.PropertyId == p.Id).Sum(sp => sp.AmountPaid);
            return new PropertyProfitSummaryDto(p.Id, p.Name, rev, exp, rev - exp);
        }).ToList();

        return Ok(new ProfitLedgerDto(
            normalizedMonth,
            propertyId,
            rentRevenue,
            onboardingRevenue,
            totalRevenue,
            propertyExpensesTotal,
            staffSalaryTotal,
            totalExpenses,
            netProfit,
            profitMarginPercent,
            categoryBreakdown,
            propertyBreakdown));
    }

    private static bool TryParseMonthRange(string month, out DateOnly startDate, out DateOnly endDate)
    {
        startDate = default;
        endDate = default;
        if (!DateTime.TryParseExact(month.Trim(), "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
        {
            return false;
        }
        var days = DateTime.DaysInMonth(parsed.Year, parsed.Month);
        startDate = new DateOnly(parsed.Year, parsed.Month, 1);
        endDate = new DateOnly(parsed.Year, parsed.Month, days);
        return true;
    }
}
