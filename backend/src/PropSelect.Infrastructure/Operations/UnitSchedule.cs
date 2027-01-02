using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using PropSelect.Application.Common;
using PropSelect.Application.Crm;
using PropSelect.Application.Inventory;
using PropSelect.Domain.Crm;
using PropSelect.Domain.Identity;
using PropSelect.Domain.Projects;
using PropSelect.Infrastructure.Mail;
using PropSelect.Infrastructure.Persistence;

namespace PropSelect.Infrastructure.Operations;

/// <summary>Reads units from Odoo and online sheets when they are due, notices when another system has gone silent, and makes planned price changes on their day.</summary>
public sealed class UnitSchedule(IServiceScopeFactory scopes, TeamMail mail, TimeProvider clock, ILogger<UnitSchedule> log) : BackgroundService
{
    /// <summary>A reading that was cut off, by a restart for example, starts again after this.</summary>
    private static readonly TimeSpan Claim = TimeSpan.FromMinutes(20);

    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        while (await timer.WaitForNextTickAsync(ct))
        {
            try
            {
                await ChangePricesAsync(ct);
                await ReadUnitsAsync(ct);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                log.LogError(e, "Could not look for scheduled unit changes. Trying again in a minute.");
            }
        }
    }

    public async Task ChangePricesAsync(CancellationToken ct)
    {
        var today = clock.Today();
        var due = await QueryAsync(db => (from c in db.AcrossTenants<PriceChange>() where c.DoneAt == null && c.StartsOn <= today join t in db.Tenants on c.TenantId equals t.Id where t.IsActive
            orderby c.StartsOn, c.CreatedAt select new { c.Id, c.TenantId, c.CreatedBy }).ToListAsync(ct));
        foreach (var c in due)
            await TryAsync("change prices", c.TenantId, () => InWorkspaceAsync(c.TenantId, c.CreatedBy, s => s.GetRequiredService<PriceChangeService>().CarryOutAsync(c.Id, ct)));
    }

    public async Task ReadUnitsAsync(CancellationToken ct)
    {
        var now = Now;
        var due = await QueryAsync(db => (from f in db.AcrossTenants<UnitFeed>() where f.NextReadAt <= now join t in db.Tenants on f.TenantId equals t.Id where t.IsActive
            orderby f.NextReadAt select new { f.Id, f.TenantId, f.ProjectId }).ToListAsync(ct));
        await Parallel.ForEachAsync(due, new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = ct }, async (f, _) => await TryAsync("read units", f.TenantId, async () =>
        {
            if (await QueryAsync(db => db.AcrossTenants<UnitFeed>().Where(x => x.Id == f.Id && x.NextReadAt <= now).ExecuteUpdateAsync(s => s.SetProperty(x => x.NextReadAt, now + Claim), ct)) == 0) return; // Another server was faster.
            try
            {
                await InWorkspaceAsync(f.TenantId, null, s => s.GetRequiredService<UnitFeedService>().FollowAsync(f.ProjectId, ct));
            }
            catch (Exception e) when (e is ConflictException { Code: "previewOutdated" } or NotFoundException)
            {
                // Someone changed a unit, or the matching itself, in the same moment. The claim runs out and it is read again.
            }
            catch (Exception e) when (e is ConflictException or InvalidInputException)
            {
                // What the source said, or a list that can't be read as units, for example an empty one.
                await FailAsync(f.Id, f.TenantId, f.ProjectId, e is ConflictException c ? c.Code : ((InvalidInputException)e).Errors.Values.First()[0] == "noRows" ? "emptyList" : "sourceChanged", ct);
            }
        }));
    }

    private async Task FailAsync(Guid id, Guid tenantId, Guid projectId, string problem, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<PropSelectDbContext>();
        var feed = await db.AcrossTenants<UnitFeed>().SingleOrDefaultAsync(f => f.Id == id, ct);
        if (feed is null) return;
        var tell = feed.Fail(problem, Now);
        await db.SaveChangesAsync(ct);
        log.LogWarning("Units of project {ProjectId} could not be read from {Kind}: {Problem}.", projectId, feed.Kind, problem);
        if (!tell || !mail.Enabled) return;
        var project = await db.AcrossTenants<Project>().AsNoTracking().SingleAsync(p => p.Id == projectId, ct);
        var workspace = await db.Tenants.Where(t => t.Id == tenantId).Select(t => t.Slug).SingleAsync(ct);
        var people = await (from m in db.AcrossTenants<Membership>() where m.TenantId == tenantId join u in db.Users on m.UserId equals u.Id select new { m.Role, u.Email }).ToListAsync(ct);
        var (en, ar) = feed.Kind switch { FeedKind.Odoo => ("Odoo", "Odoo"), FeedKind.Sheet => ("your online sheet", "الجدول الإلكتروني"), _ => (feed.Model, feed.Model) };
        foreach (var x in people.Where(x => x.Role.Allows(Permission.ManageIntegrations)))
            mail.Queue("unit source", x.Email!, new($"We get no units from {en}", $"لا تصلنا وحدات من {ar}"),
                new($"We can’t read the units of {project.Name.En} from {en}. Buyers still see the last prices and statuses, with their date. We keep trying.",
                    $"لا يمكننا قراءة وحدات {project.Name.Ar} من {ar}. ما زال المشترون يرون آخر الأسعار والحالات مع تاريخها. سنواصل المحاولة."),
                new("See the problem", "عرض المشكلة"), $"/w/{workspace}/projects/{projectId}/source",
                new("You get this because you manage the connections to other systems.", "تصلك هذه الرسالة لأنك تدير الربط مع الأنظمة الأخرى."));
    }

    private async Task InWorkspaceAsync(Guid tenantId, Guid? userId, Func<IServiceProvider, Task> work)
    {
        await using var scope = scopes.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().EnterInBackground(tenantId, userId);
        await work(scope.ServiceProvider);
    }

    private async Task<T> QueryAsync<T>(Func<PropSelectDbContext, Task<T>> query)
    {
        await using var scope = scopes.CreateAsyncScope();
        return await query(scope.ServiceProvider.GetRequiredService<PropSelectDbContext>());
    }

    /// <summary>One workspace's trouble must not hold up the others.</summary>
    private async Task TryAsync(string what, Guid tenantId, Func<Task> work)
    {
        try
        {
            await work();
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            log.LogError(e, "Could not {What} for workspace {TenantId}.", what, tenantId);
        }
    }
}
