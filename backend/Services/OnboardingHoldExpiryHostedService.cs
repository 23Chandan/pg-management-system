using Microsoft.Extensions.Options;

namespace PgManagement.Api.Services;

public class OnboardingHoldExpiryHostedService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IOptionsMonitor<OnboardingOptions> _options;
    private readonly ILogger<OnboardingHoldExpiryHostedService> _logger;

    public OnboardingHoldExpiryHostedService(
        IServiceScopeFactory scopeFactory,
        IOptionsMonitor<OnboardingOptions> options,
        ILogger<OnboardingHoldExpiryHostedService> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var onboarding = scope.ServiceProvider.GetRequiredService<IGuestOnboardingService>();
                var expiredCount = await onboarding.ExpireOverdueHoldsAsync(stoppingToken);
                if (expiredCount > 0)
                {
                    _logger.LogInformation("Expired {Count} overdue guest onboarding bed hold(s).", expiredCount);
                }
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                _logger.LogWarning(ex, "Error running onboarding hold expiry check.");
            }

            var intervalMinutes = Math.Max(1, _options.CurrentValue.HoldExpiryCheckIntervalMinutes);
            await Task.Delay(TimeSpan.FromMinutes(intervalMinutes), stoppingToken);
        }
    }
}
