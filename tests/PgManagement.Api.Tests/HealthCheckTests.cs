using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using PgManagement.Api.Data;
using PgManagement.Api.Services;
using Xunit;

namespace PgManagement.Api.Tests;

public class HealthCheckTests
{
    [Fact]
    public async Task PostgresHealthCheck_ReturnsHealthy_WhenDatabaseIsReachable()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();

        var services = new ServiceCollection();
        services.AddScoped<ITenantContext, TenantContextService>();
        services.AddDbContext<AppDbContext>(options => options.UseSqlite(connection));
        await using var provider = services.BuildServiceProvider();

        var healthCheck = new PostgresHealthCheck(provider.GetRequiredService<IServiceScopeFactory>());
        var result = await healthCheck.CheckHealthAsync(new HealthCheckContext());

        Assert.True(result.Status == HealthStatus.Healthy, result.Exception?.ToString() ?? result.Description);
    }

    [Fact]
    public async Task PostgresHealthCheck_ReturnsUnhealthy_WhenDatabaseCannotConnect()
    {
        var services = new ServiceCollection();
        services.AddScoped<ITenantContext, TenantContextService>();
        services.AddDbContext<AppDbContext>(options =>
            options.UseSqlite("Data Source=Z:\\nonexistent_pgms_dir_2026\\missing.db;Mode=ReadOnly"));
        await using var provider = services.BuildServiceProvider();

        var healthCheck = new PostgresHealthCheck(provider.GetRequiredService<IServiceScopeFactory>());
        var result = await healthCheck.CheckHealthAsync(new HealthCheckContext());

        Assert.Equal(HealthStatus.Unhealthy, result.Status);
    }
}
