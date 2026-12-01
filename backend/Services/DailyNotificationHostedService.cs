using Microsoft.Extensions.Options;

namespace PgManagement.Api.Services;

public class DailyNotificationHostedService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly NotificationWorkerOptions _options;
    private readonly ILogger<DailyNotificationHostedService> _logger;

    private DateOnly? _lastRunDate;

    public DailyNotificationHostedService(
        IServiceScopeFactory scopeFactory,
        IOptions<NotificationWorkerOptions> options,
        ILogger<DailyNotificationHostedService> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(TimeSpan.FromSeconds(15), stoppingToken);

        var interval = TimeSpan.FromMinutes(Math.Max(1, _options.CheckIntervalMinutes));

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await RunDailyCycleAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unhandled error in DailyNotificationHostedService.");
            }

            await Task.Delay(interval, stoppingToken);
        }
    }

    public async Task RunDailyCycleAsync(CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();
        var rentService = scope.ServiceProvider.GetRequiredService<IRentCalculationService>();
        var commService = scope.ServiceProvider.GetRequiredService<ICommunicationService>();

        var today = rentService.GetBillingToday();
        if (_lastRunDate == today)
        {
            return;
        }

        var result = await commService.RunDailyNotificationsAsync(
            asOfDate: today,
            ownerId: null,
            propertyId: null,
            bypassTenantFilters: true,
            cancellationToken: cancellationToken);

        _lastRunDate = today;

        _logger.LogInformation(
            "Daily notifications run for {Date}: T-3={TMinus3}, Overdue={Overdue}, Birthdays={Birthdays}, Failed={Failed}.",
            result.AsOfDate,
            result.TMinus3RemindersSent,
            result.OverdueRemindersSent,
            result.BirthdayWishesSent,
            result.FailedCount);
    }
}
