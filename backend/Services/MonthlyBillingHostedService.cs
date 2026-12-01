using Microsoft.Extensions.Options;

namespace PgManagement.Api.Services;

public class MonthlyBillingHostedService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly BillingOptions _options;
    private readonly ILogger<MonthlyBillingHostedService> _logger;

    private string? _lastGeneratedBillingMonth;
    private DateOnly? _lastLateFeeRunDate;

    public MonthlyBillingHostedService(
        IServiceScopeFactory scopeFactory,
        IOptions<BillingOptions> options,
        ILogger<MonthlyBillingHostedService> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Brief startup delay so HTTP pipeline initializes cleanly before first background cycle
        await Task.Delay(TimeSpan.FromSeconds(10), stoppingToken);

        var interval = TimeSpan.FromMinutes(Math.Max(1, _options.CheckIntervalMinutes));

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await RunBillingCycleAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unhandled error occurred during scheduled monthly billing cycle.");
            }

            await Task.Delay(interval, stoppingToken);
        }
    }

    public async Task RunBillingCycleAsync(CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();
        var rentService = scope.ServiceProvider.GetRequiredService<IRentCalculationService>();

        var today = rentService.GetBillingToday();
        var currentBillingMonth = rentService.FormatBillingMonth(today.Year, today.Month);

        // 1st-of-month invoice generation (idempotent even across restarts)
        if (today.Day == 1 && _lastGeneratedBillingMonth != currentBillingMonth)
        {
            var batchResult = await rentService.GenerateMonthlyInvoicesAsync(
                today.Year,
                today.Month,
                ownerId: null,
                propertyId: null,
                bypassTenantFilters: true,
                cancellationToken: cancellationToken);

            _lastGeneratedBillingMonth = currentBillingMonth;

            _logger.LogInformation(
                "Scheduled 1st-of-month billing for {BillingMonth}: created {CreatedCount}, skipped {SkippedCount}.",
                batchResult.BillingMonth,
                batchResult.CreatedCount,
                batchResult.SkippedExistingCount);
        }

        // Daily overdue status & late fee evaluation
        if (_lastLateFeeRunDate != today)
        {
            var lateFeeResult = await rentService.ApplyLateFeesAsync(
                asOfDate: today,
                ownerId: null,
                propertyId: null,
                bypassTenantFilters: true,
                cancellationToken: cancellationToken);

            _lastLateFeeRunDate = today;

            if (lateFeeResult.UpdatedInvoicesCount > 0)
            {
                _logger.LogInformation(
                    "Scheduled late fee check for {Date}: updated {UpdatedCount} invoices, added {FeesAdded} total late fees.",
                    lateFeeResult.AsOfDate,
                    lateFeeResult.UpdatedInvoicesCount,
                    lateFeeResult.TotalLateFeesAdded);
            }
        }
    }
}
