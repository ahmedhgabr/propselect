using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using PropSelect.Domain.Crm;
using PropSelect.Domain.Identity;
using PropSelect.Domain.Inquiries;
using PropSelect.Domain.Privacy;
using PropSelect.Infrastructure.Persistence;

namespace PropSelect.Infrastructure.Operations;

/// <summary>Deletes personal details whose time is up: old inquiries, where a workspace asked for it, and expired invitations.</summary>
public sealed class Cleaner(IServiceScopeFactory scopes, TimeProvider clock, ILogger<Cleaner> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        await Task.Delay(TimeSpan.FromMinutes(1), ct); // Let a starting server settle.
        using var timer = new PeriodicTimer(TimeSpan.FromHours(1));
        do
        {
            try
            {
                await CleanAsync(ct);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                log.LogError(e, "Could not delete expired details. Trying again in an hour.");
            }
        } while (await timer.WaitForNextTickAsync(ct));
    }

    public async Task CleanAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<PropSelectDbContext>();
        var now = clock.GetUtcNow().UtcDateTime;
        await db.AcrossTenants<Invitation>().Where(i => i.ExpiresAt < now).ExecuteDeleteAsync(ct);

        foreach (var s in await db.AcrossTenants<PrivacySettings>().AsNoTracking().Where(p => p.KeepInquiriesMonths != null).ToListAsync(ct))
        {
            var oldest = now.AddMonths(-s.KeepInquiriesMonths!.Value);
            var deleted = await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
            {
                await using var transaction = await db.Database.BeginTransactionAsync(ct);
                var old = db.AcrossTenants<Inquiry>().Where(i => i.TenantId == s.TenantId && i.CreatedAt < oldest);
                await db.AcrossTenants<CrmDelivery>().Where(d => d.TenantId == s.TenantId && old.Any(i => i.Id == d.InquiryId)).ExecuteDeleteAsync(ct);
                var count = await old.ExecuteDeleteAsync(ct);
                await transaction.CommitAsync(ct);
                return count;
            });
            if (deleted > 0) log.LogInformation("Deleted {Count} inquiries of workspace {TenantId} older than {Months} months.", deleted, s.TenantId, s.KeepInquiriesMonths);
        }
    }
}
