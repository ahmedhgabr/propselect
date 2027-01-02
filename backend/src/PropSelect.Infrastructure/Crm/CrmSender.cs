using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using PropSelect.Application.Crm;
using PropSelect.Application.Inquiries;
using PropSelect.Domain.Buildings;
using PropSelect.Domain.Crm;
using PropSelect.Domain.Inquiries;
using PropSelect.Domain.Inventory;
using PropSelect.Domain.Projects;
using PropSelect.Infrastructure.Operations;
using PropSelect.Infrastructure.Persistence;

namespace PropSelect.Infrastructure.Crm;

/// <summary>
/// Sends waiting inquiries in the background. Several servers may run it at once: each inquiry is claimed first,
/// and if a server stops halfway, the claim runs out and another one tries again. Sending twice is harmless.
/// </summary>
internal sealed class CrmSender(IServiceScopeFactory scopes, ICrm crm, ISecretStore secrets, TimeProvider clock, IConfiguration configuration, SenderPulse pulse, ILogger<CrmSender> log) : BackgroundService
{
    /// <summary>Longer than the slowest send.</summary>
    private static readonly TimeSpan Claim = TimeSpan.FromMinutes(2);
    private const int WorkspacesAtOnce = 4, WorkspacesPerRound = 20, InquiriesPerRound = 10;

    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(configuration.GetValue("Crm:PollSeconds", 5.0)));
        while (await timer.WaitForNextTickAsync(ct))
        {
            try
            {
                await SendDueAsync(ct);
                pulse.Beat();
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                log.LogError(e, "Could not read the CRM queue. Trying again shortly.");
            }
        }
    }

    private async Task SendDueAsync(CancellationToken ct)
    {
        List<Guid> workspaces;
        await using (var scope = scopes.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PropSelectDbContext>();
            workspaces = await Due(db).GroupBy(d => d.TenantId).OrderBy(g => g.Min(d => d.NextAttemptAt)).Select(g => g.Key).Take(WorkspacesPerRound).ToListAsync(ct);
        }
        await Parallel.ForEachAsync(workspaces, new ParallelOptions { MaxDegreeOfParallelism = WorkspacesAtOnce, CancellationToken = ct }, async (tenantId, token) =>
        {
            try
            {
                for (var i = 0; i < InquiriesPerRound && await SendNextAsync(tenantId, token); i++) { }
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                // One workspace's trouble must not hold up the others.
                log.LogError(e, "Could not send inquiries of workspace {TenantId}.", tenantId);
            }
        });
    }

    private IQueryable<CrmDelivery> Due(PropSelectDbContext db)
    {
        var now = Now;
        return db.AcrossTenants<CrmDelivery>().Where(d => d.Status == CrmDeliveryStatus.Waiting && d.NextAttemptAt <= now
            && db.AcrossTenants<CrmConnection>().Any(c => c.TenantId == d.TenantId && c.State == CrmConnectionState.Active && (c.NextAttemptAt == null || c.NextAttemptAt <= now)));
    }

    /// <summary>Returns whether to go on with this workspace.</summary>
    private async Task<bool> SendNextAsync(Guid tenantId, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<PropSelectDbContext>();
        var id = await Due(db).Where(d => d.TenantId == tenantId).OrderBy(d => d.NextAttemptAt).Select(d => (Guid?)d.Id).FirstOrDefaultAsync(ct);
        if (id is null) return false;
        var claimed = await Due(db).Where(d => d.Id == id).ExecuteUpdateAsync(s => s.SetProperty(d => d.NextAttemptAt, Now + Claim), ct);
        if (claimed == 0) return true; // Another server was faster.

        var connection = await db.AcrossTenants<CrmConnection>().SingleOrDefaultAsync(c => c.TenantId == tenantId, ct);
        if (connection is null) return false;
        var delivery = await db.AcrossTenants<CrmDelivery>().SingleAsync(d => d.Id == id, ct);
        var lead = LeadText.Write(await ReadAsync(db, delivery, ct), connection.Language, connection.TeamId);
        var goOn = true;
        Action<CrmConnection> outcome;
        try
        {
            var key = secrets.Unprotect(tenantId, connection.ProtectedKey) ?? throw new CrmException(CrmFailure.Access, "keyUnreadable");
            var leadId = await crm.SendAsync(new(connection.Url, connection.Database, connection.Login, key, connection.Protocol), lead, ct);
            delivery.Sent(leadId, crm.LinkTo(connection.Url, leadId), Now);
            outcome = c => c.Sent(Now);
        }
        catch (CrmException e) when (e.Failure == CrmFailure.Rejected)
        {
            delivery.Reject(e.Code, e.Detail, Now);
            outcome = _ => { };
            log.LogWarning("The CRM of workspace {TenantId} refused inquiry {InquiryId}, attempt {Attempt}.", tenantId, delivery.InquiryId, delivery.Attempts);
        }
        catch (CrmException e)
        {
            delivery.Postpone(e.Code, Now);
            outcome = c => { if (e.Failure == CrmFailure.Access) c.Block(e.Code); else c.Unreachable(e.Code, Now); };
            goOn = false;
            log.LogWarning("The CRM of workspace {TenantId} could not be used: {Problem}.", tenantId, e.Code);
        }
        // The result of this inquiry is saved first and by itself: it must survive whatever happens to the connection record.
        await db.SaveChangesAsync(CancellationToken.None);
        try
        {
            outcome(connection);
            await db.SaveChangesAsync(CancellationToken.None);
        }
        catch (DbUpdateConcurrencyException)
        {
            return false; // An administrator changed the connection meanwhile. Theirs counts, and the next round uses it.
        }
        return goOn;
    }

    private static Task<LeadSource> ReadAsync(PropSelectDbContext db, CrmDelivery delivery, CancellationToken ct) => (
        from i in db.AcrossTenants<Inquiry>()
        where i.TenantId == delivery.TenantId && i.Id == delivery.InquiryId
        join p in db.AcrossTenants<Project>() on i.ProjectId equals p.Id
        from b in db.AcrossTenants<Building>().Where(b => b.Id == i.BuildingId).DefaultIfEmpty()
        from u in db.AcrossTenants<Unit>().Where(u => u.Id == i.UnitId).DefaultIfEmpty()
        from t in db.AcrossTenants<UnitType>().Where(t => t.Id == u!.UnitTypeId).DefaultIfEmpty()
        select new LeadSource(i.Id, i.Type, i.FullName, i.Phone, i.Message, i.Language, i.CreatedAt, p.Name, b!.Code, b.Name, Project.ZoneName(p.ZoneWordEn, p.ZoneWordAr, b.Zone),
            u!.Number, t!.Name, u.Area, u.Bedrooms, u.Price, p.CurrencyCode,
            (from x in i.Units
             join own in db.AcrossTenants<Unit>() on x.UnitId equals own.Id
             join of in db.AcrossTenants<Building>() on own.BuildingId equals of.Id
             orderby of.SortOrder, of.Code, own.Number
             select new UnitRef(of.Code, own.Number)).ToList(), i.VisitDay, i.VisitTime,
            db.AcrossTenants<SourceLink>().Where(l => l.Id == i.SourceLinkId).Select(l => l.Name).SingleOrDefault(), db.AcrossTenants<SourceLink>().Any(l => l.Id == i.SourceLinkId && l.BrokerId != null))).AsNoTracking().SingleAsync(ct);
}
