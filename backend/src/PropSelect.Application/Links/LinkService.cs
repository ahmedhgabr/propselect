using Microsoft.EntityFrameworkCore;
using PropSelect.Application.Common;
using PropSelect.Domain.Identity;
using PropSelect.Domain.Inquiries;
using PropSelect.Domain.Projects;

namespace PropSelect.Application.Links;

public sealed record LinkInput(string? Name, string? WhatsApp, bool IsActive = true);

/// <param name="Requests">How many requests came through it.</param>
/// <param name="Presses">How often WhatsApp was pressed after coming through it.</param>
public sealed record LinkItem(Guid Id, string Code, string Name, string? WhatsApp, bool IsActive, int Requests, int Presses);

/// <summary>Addresses for ads, channels and people, so the team knows where requests come from. Brokers' own links follow their access instead.</summary>
public sealed class LinkService(IAppDb db, ITenantContext context, TimeProvider clock)
{
    private const int MostPerProject = 200;

    public async Task<IReadOnlyList<LinkItem>> ListAsync(Guid projectId, CancellationToken ct)
    {
        context.Demand(Permission.ChangeOffers);
        if (!await db.Projects.AnyAsync(p => p.Id == projectId, ct)) throw new NotFoundException();
        return await db.SourceLinks.AsNoTracking().Where(l => l.ProjectId == projectId && l.BrokerId == null).OrderByDescending(l => l.IsActive).ThenBy(l => l.Name)
            .Select(l => new LinkItem(l.Id, l.Code, l.Name, l.WhatsApp, l.IsActive, db.Inquiries.Count(i => i.SourceLinkId == l.Id), l.Presses)).ToListAsync(ct);
    }

    public async Task<Guid> CreateAsync(Guid projectId, LinkInput input, CancellationToken ct)
    {
        var tenantId = context.Demand(Permission.ChangeOffers);
        Validate(input);
        if (!await db.Projects.AnyAsync(p => p.Id == projectId, ct)) throw new NotFoundException();
        if (await db.SourceLinks.CountAsync(l => l.ProjectId == projectId && l.BrokerId == null, ct) >= MostPerProject) throw new ConflictException("tooManyLinks");
        var link = new SourceLink(tenantId, projectId, input.Name!, input.WhatsApp, clock.GetUtcNow().UtcDateTime);
        db.SourceLinks.Add(link);
        await db.SaveAsync(ct);
        return link.Id;
    }

    public async Task ChangeAsync(Guid id, LinkInput input, CancellationToken ct)
    {
        context.Demand(Permission.ChangeOffers);
        Validate(input);
        (await FindAsync(id, ct)).Change(input.Name!, input.WhatsApp, input.IsActive);
        await db.SaveAsync(ct);
    }

    /// <summary>A link that brought requests can only be switched off, so they keep their source.</summary>
    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        context.Demand(Permission.ChangeOffers);
        db.SourceLinks.Remove(await FindAsync(id, ct));
        await db.SaveAsync(ct);
    }

    private async Task<SourceLink> FindAsync(Guid id, CancellationToken ct) => await db.SourceLinks.SingleOrDefaultAsync(l => l.Id == id && l.BrokerId == null, ct) ?? throw new NotFoundException();

    private static void Validate(LinkInput input) => new Check()
        .Text("name", input.Name, SourceLink.MaxName)
        .That("whatsApp", string.IsNullOrWhiteSpace(input.WhatsApp) || PhoneNumber.TryNormalize(input.WhatsApp, out _), "phone")
        .Throw();
}
