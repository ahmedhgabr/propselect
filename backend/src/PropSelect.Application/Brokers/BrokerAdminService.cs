using Microsoft.EntityFrameworkCore;
using PropSelect.Application.Common;
using PropSelect.Application.Team;
using PropSelect.Domain.Brokers;
using PropSelect.Domain.Common;
using PropSelect.Domain.Identity;
using PropSelect.Domain.Inquiries;
using PropSelect.Domain.Projects;

namespace PropSelect.Application.Brokers;

public sealed record BrokerInvitationInput(string? Email, IReadOnlyList<BrokerGrant>? Projects, string? Language = null);
public sealed record WhatsAppInput(string? WhatsApp);

/// <param name="LinkWorks">Their own link opens the project with their number. It needs the switch and a WhatsApp number.</param>
public sealed record BrokerProject(Guid ProjectId, BrokerSwitches Switches, bool LinkWorks, int Requests, int Presses);
public sealed record BrokerItem(Guid Id, string FullName, string Email, string? WhatsApp, IReadOnlyList<BrokerProject> Projects);
public sealed record BrokerInvitationItem(Guid Id, string Email, DateTime ExpiresAt, IReadOnlyList<Guid> ProjectIds);
public sealed record ProjectName(Guid Id, LocalizedText Name);
public sealed record BrokersView(IReadOnlyList<BrokerItem> Brokers, IReadOnlyList<BrokerInvitationItem> Invitations, IReadOnlyList<ProjectName> Projects);

/// <summary>Where the developer decides which brokers see which projects, and what each of them may do there.</summary>
public sealed class BrokerAdminService(IAppDb db, ITenantContext context, IUserDirectory users, TeamService team, TimeProvider clock)
{
    public async Task<BrokersView> GetAsync(CancellationToken ct)
    {
        context.Demand(Permission.ManageTeam);
        var now = clock.GetUtcNow().UtcDateTime;
        var brokers = await db.Memberships.AsNoTracking().Where(m => m.Role == MemberRole.Broker).ToListAsync(ct);
        var names = await users.FindAsync([.. brokers.Select(m => m.UserId)], ct);
        var access = (await db.BrokerAccesses.AsNoTracking().ToListAsync(ct)).ToLookup(a => a.BrokerId);
        var links = await db.BrokerLinksAsync(null, ct);
        var invitations = await db.Invitations.AsNoTracking().Where(i => i.Role == MemberRole.Broker && i.ExpiresAt > now).OrderBy(i => i.Email).ToListAsync(ct);
        return new(
            [.. brokers.Select(m => new BrokerItem(m.Id, names[m.UserId].FullName, names[m.UserId].Email, m.WhatsApp,
                [.. access[m.UserId].Select(a => links.GetValueOrDefault((a.ProjectId, a.BrokerId)) is { } l
                    ? new BrokerProject(a.ProjectId, a.Switches, l.Link.IsActive, l.Requests, l.Link.Presses) : new(a.ProjectId, a.Switches, false, 0, 0))])).OrderBy(b => b.FullName, StringComparer.CurrentCulture)],
            [.. invitations.Select(i => new BrokerInvitationItem(i.Id, i.Email, i.ExpiresAt, [.. i.Grants.Select(g => g.ProjectId)]))],
            await db.Projects.OrderBy(p => p.Name.En).Select(p => new ProjectName(p.Id, p.Name)).ToListAsync(ct));
    }

    /// <summary>As with the team, returns the link's secret only where no mail server can send it.</summary>
    public async Task<string?> InviteAsync(BrokerInvitationInput input, CancellationToken ct)
    {
        context.Demand(Permission.ManageTeam);
        var grants = input.Projects ?? [];
        var ids = grants.Select(g => g.ProjectId).ToList();
        new Check()
            .That("projects", grants.Count > 0, "required")
            .That("projects", grants.All(g => g.Switches is not null) && ids.Distinct().Count() == ids.Count && await db.Projects.CountAsync(p => ids.Contains(p.Id), ct) == ids.Count)
            .Throw();
        return await team.InviteAsync(input.Email, MemberRole.Broker, input.Language, grants, ct);
    }

    /// <summary>Opens a project to a broker, or changes what they may do in it. Takes effect with their next click.</summary>
    public async Task SetAccessAsync(Guid id, Guid projectId, BrokerSwitches switches, CancellationToken ct)
    {
        var tenantId = context.Demand(Permission.ManageTeam);
        var broker = await FindAsync(id, ct);
        var project = await db.Projects.SingleOrDefaultAsync(p => p.Id == projectId, ct) ?? throw new NotFoundException();
        var access = await db.BrokerAccesses.SingleOrDefaultAsync(a => a.BrokerId == broker.UserId && a.ProjectId == projectId, ct);
        if (access is null) db.BrokerAccesses.Add(access = new(tenantId, projectId, broker.UserId, switches));
        access.AuditLabel = $"{await NameAsync(broker, ct)}, {project.Code}";
        access.Change(switches);
        await db.SyncLinkAsync(broker, access, await NameAsync(broker, ct), clock, ct);
        await db.SaveAsync(ct);
    }

    public async Task CloseProjectAsync(Guid id, Guid projectId, CancellationToken ct)
    {
        context.Demand(Permission.ManageTeam);
        var broker = await FindAsync(id, ct);
        var access = await db.BrokerAccesses.SingleOrDefaultAsync(a => a.BrokerId == broker.UserId && a.ProjectId == projectId, ct) ?? throw new NotFoundException();
        access.AuditLabel = $"{await NameAsync(broker, ct)}, {await db.Projects.Where(p => p.Id == projectId).Select(p => p.Code).SingleAsync(ct)}";
        db.BrokerAccesses.Remove(access);
        db.ReservationAsks.RemoveRange(await db.ReservationAsks.Where(a => a.BrokerId == broker.UserId && a.ProjectId == projectId).ToListAsync(ct));
        await SwitchOffAsync(l => l.ProjectId == projectId, broker, ct);
        await db.SaveAsync(ct);
    }

    public async Task SetWhatsAppAsync(Guid id, string? number, CancellationToken ct)
    {
        context.Demand(Permission.ManageTeam);
        var broker = await FindAsync(id, ct);
        await db.SetBrokerWhatsAppAsync(broker, number, await NameAsync(broker, ct), clock, ct);
    }

    /// <summary>Their links keep opening the projects, with the sales team's number.</summary>
    public async Task RemoveAsync(Guid id, CancellationToken ct)
    {
        context.Demand(Permission.ManageTeam);
        var broker = await FindAsync(id, ct);
        await SwitchOffAsync(_ => true, broker, ct);
        db.Memberships.Remove(broker); // Their access goes with it.
        await db.SaveAsync(ct);
    }

    private async Task SwitchOffAsync(System.Linq.Expressions.Expression<Func<SourceLink, bool>> which, Membership broker, CancellationToken ct)
    {
        foreach (var link in await db.SourceLinks.Where(l => l.BrokerId == broker.UserId).Where(which).ToListAsync(ct)) link.Change(link.Name, null, isActive: false);
    }

    private async Task<Membership> FindAsync(Guid id, CancellationToken ct) =>
        await db.Memberships.SingleOrDefaultAsync(m => m.Id == id && m.Role == MemberRole.Broker, ct) ?? throw new NotFoundException();

    private async Task<string> NameAsync(Membership broker, CancellationToken ct) => (await users.FindAsync([broker.UserId], ct))[broker.UserId].FullName;
}

internal sealed record BrokerLink(SourceLink Link, int Requests);

internal static class BrokerLinks
{
    public static async Task<Dictionary<(Guid ProjectId, Guid BrokerId), BrokerLink>> BrokerLinksAsync(this IAppDb db, Guid? brokerId, CancellationToken ct) =>
        (await db.SourceLinks.AsNoTracking().Where(l => l.BrokerId != null && (brokerId == null || l.BrokerId == brokerId))
            .Select(l => new { Link = l, Requests = db.Inquiries.Count(i => i.SourceLinkId == l.Id) }).ToListAsync(ct))
        .ToDictionary(x => (x.Link.ProjectId, x.Link.BrokerId!.Value), x => new BrokerLink(x.Link, x.Requests));

    /// <summary>Makes the broker's link fit their access and number. The first time both allow it, the link is made.</summary>
    public static async Task SyncLinkAsync(this IAppDb db, Membership broker, BrokerAccess access, string name, TimeProvider clock, CancellationToken ct)
    {
        var works = access.ShareLink && broker.WhatsApp is not null;
        var link = await db.SourceLinks.SingleOrDefaultAsync(l => l.ProjectId == access.ProjectId && l.BrokerId == access.BrokerId, ct);
        name = name.Length > SourceLink.MaxName ? name[..SourceLink.MaxName] : name;
        if (link is not null) link.Change(name, broker.WhatsApp, works);
        else if (works) db.SourceLinks.Add(new(access.TenantId, access.ProjectId, name, broker.WhatsApp, clock.GetUtcNow().UtcDateTime, access.BrokerId));
    }

    public static async Task SetBrokerWhatsAppAsync(this IAppDb db, Membership broker, string? number, string name, TimeProvider clock, CancellationToken ct)
    {
        new Check().That("whatsApp", string.IsNullOrWhiteSpace(number) || PhoneNumber.TryNormalize(number, out _), "phone").Throw();
        broker.SetWhatsApp(number);
        foreach (var access in await db.BrokerAccesses.Where(a => a.BrokerId == broker.UserId).ToListAsync(ct)) await db.SyncLinkAsync(broker, access, name, clock, ct);
        await db.SaveAsync(ct);
    }
}
