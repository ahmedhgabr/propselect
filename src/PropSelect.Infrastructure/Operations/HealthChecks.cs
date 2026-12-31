using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using PropSelect.Infrastructure.Persistence;

namespace PropSelect.Infrastructure.Operations;

/// <summary>When the CRM sender last looked at its queue. A sender that stopped would otherwise go unnoticed.</summary>
public sealed class SenderPulse(TimeProvider clock)
{
    private long _last = clock.GetUtcNow().UtcTicks;

    public void Beat() => Interlocked.Exchange(ref _last, clock.GetUtcNow().UtcTicks);
    public TimeSpan Age => TimeSpan.FromTicks(clock.GetUtcNow().UtcTicks - Interlocked.Read(ref _last));
}

internal sealed class DatabaseCheck(PropSelectDbContext db) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken ct = default)
    {
        try
        {
            return (await db.Database.GetPendingMigrationsAsync(ct)).Any() ? HealthCheckResult.Unhealthy() : HealthCheckResult.Healthy();
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            return HealthCheckResult.Unhealthy(exception: e);
        }
    }
}

internal sealed class SenderCheck(SenderPulse pulse) : IHealthCheck
{
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken ct = default) =>
        Task.FromResult(pulse.Age < TimeSpan.FromMinutes(10) ? HealthCheckResult.Healthy() : HealthCheckResult.Unhealthy());
}

/// <summary>The backup job touches a file after each success. A backup that quietly stopped is found when it is needed.</summary>
internal sealed class BackupCheck(IConfiguration configuration, TimeProvider clock) : IHealthCheck
{
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken ct = default) =>
        Task.FromResult(configuration["Backups:SuccessFile"] is not { Length: > 0 } file
            || (File.Exists(file) && clock.GetUtcNow() - File.GetLastWriteTimeUtc(file) < TimeSpan.FromHours(26))
            ? HealthCheckResult.Healthy() : HealthCheckResult.Unhealthy());
}
