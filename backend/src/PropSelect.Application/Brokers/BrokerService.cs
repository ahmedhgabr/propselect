using Microsoft.EntityFrameworkCore;
using PropSelect.Application.Common;
using PropSelect.Application.Inventory;
using PropSelect.Application.Masterplans;
using PropSelect.Application.Projects;
using PropSelect.Domain.Brokers;
using PropSelect.Domain.Common;
using PropSelect.Domain.Identity;
using PropSelect.Domain.Inquiries;
using PropSelect.Domain.Inventory;
using PropSelect.Domain.Projects;

namespace PropSelect.Application.Brokers;

/// <param name="LinkCode">Empty until the link works.</param>
public sealed record BrokerProjectItem(Guid Id, string Slug, LocalizedText Name, LocalizedText Location, BrokerSwitches Switches, string? LinkCode, int Requests, int Presses, string? Domain);

public enum AskState { Waiting, Reserved, Declined, Ended }

/// <param name="EndsOn">Until when it is reserved.</param>
public sealed record BrokerAsk(Guid Id, LocalizedText ProjectName, string BuildingCode, string UnitNumber, AskState State, DateOnly? EndsOn, DateTime CreatedAt);
public sealed record BrokerHome(string? WhatsApp, IReadOnlyList<BrokerProjectItem> Projects, IReadOnlyList<BrokerAsk> Asks);

/// <param name="Status">Empty without the right to see availability.</param>
/// <param name="Price">Empty without the right to see prices, for sold units and for prices on request.</param>
/// <param name="PlanPrices">As buyers get them: one for each plan with its own prices.</param>
public sealed record BrokerUnit(Guid Id, string Building, string Number, int? Floor, int Type, decimal Area, int Bedrooms, int Bathrooms, Finishing? Finishing,
    UnitStatus? Status, decimal? Price, IReadOnlyList<decimal?>? PlanPrices, bool Asked);
public sealed record BrokerInventory(BrokerProjectItem Project, string Currency, MasterplanView? Masterplan, IReadOnlyList<BuildingSummary> Buildings, DescriptionText? ZoneWord,
    IReadOnlyList<LocalizedText> Types, IReadOnlyList<PlanTerms> Plans, IReadOnlyList<BrokerUnit> Units);

public sealed record BrokerBuyer(Guid Id, InquiryType Type, string FullName, string Phone, string? Message, string Language, LocalizedText ProjectName, string? BuildingCode, string? UnitNumber, DateTime CreatedAt);
public sealed record BrokerBuyers(IReadOnlyList<BrokerBuyer> Items, bool HasMore);
public sealed record AskInput(string? Note);

/// <summary>Emails about a broker asking for a unit. Never fails the request itself.</summary>
public interface IReservationMail
{
    Task AskedAsync(ReservationAsk ask, CancellationToken ct);
    /// <param name="endsOn">Empty when the answer is no.</param>
    Task AnsweredAsync(ReservationAsk ask, DateOnly? endsOn, CancellationToken ct);
}

/// <summary>What a broker sees and does. Every answer starts from the access records, so a switch counts from the next click on.</summary>
public sealed class BrokerService(IAppDb db, ITenantContext context, IUserDirectory users, IReservationMail mail, TimeProvider clock)
{
    private const int PageSize = 25;

    private Guid Me => context.UserId!.Value;

    public async Task<BrokerHome> GetAsync(CancellationToken ct)
    {
        context.Demand(Permission.WorkAsBroker);
        var whatsApp = await db.Memberships.Where(m => m.UserId == Me).Select(m => m.WhatsApp).SingleAsync(ct);
        var asks = await (
            from a in db.ReservationAsks.AsNoTracking()
            where a.BrokerId == Me && Mine().Any(x => x.ProjectId == a.ProjectId && x.AskReservations)
            join u in db.Units on a.UnitId equals u.Id
            join b in db.Buildings on u.BuildingId equals b.Id
            join p in db.Projects on a.ProjectId equals p.Id
            orderby a.CreatedAt descending
            select new { a, u.Number, b.Code, p.Name, EndsOn = db.Reservations.Where(r => r.UnitId == a.UnitId && r.BrokerId == Me).Select(r => (DateOnly?)r.EndsOn).SingleOrDefault() }).Take(100).ToListAsync(ct);
        return new(whatsApp, await ProjectsAsync(null, ct), [.. asks.Select(x => new BrokerAsk(x.a.Id, x.Name, x.Code, x.Number,
            x.a.Answer switch { AskAnswer.Waiting => AskState.Waiting, AskAnswer.Declined => AskState.Declined, _ => x.EndsOn is null ? AskState.Ended : AskState.Reserved },
            x.a.Answer == AskAnswer.Approved ? x.EndsOn : null, x.a.CreatedAt))]);
    }

    public async Task SetWhatsAppAsync(string? number, CancellationToken ct)
    {
        context.Demand(Permission.WorkAsBroker);
        var me = await db.Memberships.SingleAsync(m => m.UserId == Me, ct);
        await db.SetBrokerWhatsAppAsync(me, number, (await users.FindAsync([Me], ct))[Me].FullName, clock, ct);
    }

    /// <summary>The project's units, with only the columns that the broker may see.</summary>
    public async Task<BrokerInventory> GetProjectAsync(Guid id, CancellationToken ct)
    {
        context.Demand(Permission.WorkAsBroker);
        var item = (await ProjectsAsync(id, ct)).SingleOrDefault() ?? throw new NotFoundException();
        var may = item.Switches;
        if (!may.SeePlan && !may.SeePrices && !may.AskReservations) throw new ForbiddenException();
        var project = await db.Projects.AsNoTracking().SingleAsync(p => p.Id == id, ct);
        var buildings = await db.Buildings.AsNoTracking().Where(b => b.ProjectId == id).OrderBy(b => b.SortOrder).ThenBy(b => b.Code).ToListAsync(ct);
        var floors = await db.Floors.AsNoTracking().Where(f => db.Buildings.Any(b => b.Id == f.BuildingId && b.ProjectId == id)).ToDictionaryAsync(f => f.Id, f => f.Number, ct);
        var units = (await db.Units.AsNoTracking().Where(u => u.ProjectId == id && u.Status != UnitStatus.NotForSale).ToListAsync(ct)).ToLookup(u => u.BuildingId);
        var typeIds = units.SelectMany(g => g).Select(u => u.UnitTypeId).Distinct().ToList();
        var typeNames = await db.UnitTypes.Where(t => t.ProjectId == id).Select(t => new { t.Id, t.Name }).ToDictionaryAsync(t => t.Id, t => t.Name, ct);
        var position = typeIds.Index().ToDictionary(x => x.Item, x => x.Index);
        var plans = may.SeePrices ? await db.PaymentPlans.AsNoTracking().Where(p => p.ProjectId == id).OrderBy(p => p.SortOrder).ToListAsync(ct) : [];
        var priced = plans.Where(p => p.HasOwnPrices).ToList();
        var own = priced.Count == 0 ? [] : await db.PaymentPlanPrices.AsNoTracking().Where(p => p.ProjectId == id).ToDictionaryAsync(p => (p.UnitId, p.PaymentPlanId), p => p.Price, ct);
        var asked = (await db.ReservationAsks.Where(a => a.ProjectId == id && a.BrokerId == Me && a.Answer == AskAnswer.Waiting).Select(a => a.UnitId).ToListAsync(ct)).ToHashSet();
        bool Priced(Unit u) => may.SeePrices && !(may.SeePlan && u.Status == UnitStatus.Sold);
        return new(item, project.CurrencyCode, may.SeePlan ? await PlanAsync(project, buildings.ToDictionary(b => b.Id, b => b.Code), ct) : null,
            [.. buildings.Select(b => new BuildingSummary(b.Code, b.Name, units[b.Id].Count(), may.SeePlan ? units[b.Id].Count(u => u.Status == UnitStatus.Available) : 0, null, project.ZoneWordEn is null ? null : b.Zone, null))],
            DescriptionText.ZoneWordOf(project), [.. typeIds.Select(t => typeNames[t])],
            [.. plans.Select(PlanTerms.Of)],
            [.. from b in buildings
                from u in units[b.Id].OrderBy(u => u.FloorId is { } f ? floors[f] : 0).ThenBy(u => u.Number, StringComparer.Ordinal)
                select new BrokerUnit(u.Id, b.Code, u.Number, u.FloorId is { } f ? floors[f] : null, position[u.UnitTypeId], u.Area, u.Bedrooms, u.Bathrooms, u.Finishing,
                    may.SeePlan ? u.Status : null, Priced(u) ? u.Price : null,
                    priced.Count == 0 || !Priced(u) ? null : [.. priced.Select(p => own.TryGetValue((u.Id, p.Id), out var price) ? price : (decimal?)null)], asked.Contains(u.Id))]);
    }

    public async Task<DrawingFile> GetPlanFileAsync(Guid projectId, Guid fileId, CancellationToken ct)
    {
        context.Demand(Permission.WorkAsBroker);
        if (!await Mine().AnyAsync(a => a.ProjectId == projectId && a.SeePlan, ct) || await CurrentPlan(projectId).Select(m => (Guid?)m.FileId).FirstOrDefaultAsync(ct) != fileId) throw new NotFoundException();
        return await db.PlanFiles.Where(f => f.Id == fileId).Select(f => new DrawingFile(f.ContentType, f.Content)).SingleAsync(ct);
    }

    /// <summary>Buyers from the broker's own links, if they were told that the broker sees their details.</summary>
    public async Task<BrokerBuyers> GetBuyersAsync(int page, CancellationToken ct)
    {
        context.Demand(Permission.WorkAsBroker);
        var items = await db.Inquiries.AsNoTracking()
            .Where(i => i.SharedWithBroker && db.SourceLinks.Any(l => l.Id == i.SourceLinkId && l.BrokerId == Me) && Mine().Any(a => a.ProjectId == i.ProjectId && a.SeeBuyers))
            .OrderByDescending(i => i.CreatedAt).ThenBy(i => i.Id).Skip((Math.Clamp(page, 1, 100_000) - 1) * PageSize).Take(PageSize + 1)
            .Select(i => new BrokerBuyer(i.Id, i.Type, i.FullName, i.Phone, i.Message, i.Language, db.Projects.Single(p => p.Id == i.ProjectId).Name,
                db.Buildings.Where(b => b.Id == i.BuildingId).Select(b => b.Code).SingleOrDefault(), db.Units.Where(u => u.Id == i.UnitId).Select(u => u.Number).SingleOrDefault(), i.CreatedAt)).ToListAsync(ct);
        return new([.. items.Take(PageSize)], items.Count > PageSize);
    }

    public async Task AskAsync(Guid unitId, string? note, CancellationToken ct)
    {
        var tenantId = context.Demand(Permission.WorkAsBroker);
        var unit = await db.Units.AsNoTracking().SingleOrDefaultAsync(u => u.Id == unitId && u.Status != UnitStatus.NotForSale && Mine().Any(a => a.ProjectId == u.ProjectId), ct) ?? throw new NotFoundException();
        if (!await Mine().AnyAsync(a => a.ProjectId == unit.ProjectId && a.AskReservations, ct)) throw new ForbiddenException();
        new Check().That("note", note is null || note.Trim().Length <= ReservationAsk.MaxNote, "tooLong").Throw();
        if (unit.Status != UnitStatus.Available) throw new ConflictException("notAvailable");
        var ask = new ReservationAsk(tenantId, unit.ProjectId, unitId, Me, note, clock.GetUtcNow().UtcDateTime);
        db.ReservationAsks.Add(ask);
        await db.SaveAsync(ct);
        await mail.AskedAsync(ask, ct);
    }

    /// <summary>Takes back a question that nobody answered yet.</summary>
    public async Task WithdrawAsync(Guid askId, CancellationToken ct)
    {
        context.Demand(Permission.WorkAsBroker);
        db.ReservationAsks.Remove(await db.ReservationAsks.SingleOrDefaultAsync(a => a.Id == askId && a.BrokerId == Me && a.Answer == AskAnswer.Waiting, ct) ?? throw new NotFoundException());
        await db.SaveAsync(ct);
    }

    /// <summary>Projects that are online. A draft is the team's own business.</summary>
    private IQueryable<BrokerAccess> Mine() => db.BrokerAccesses.Where(a => a.BrokerId == context.UserId && db.Projects.Any(p => p.Id == a.ProjectId && p.Status == ProjectStatus.Published));

    private async Task<List<BrokerProjectItem>> ProjectsAsync(Guid? id, CancellationToken ct)
    {
        var rows = await (from a in Mine() where id == null || a.ProjectId == id join p in db.Projects on a.ProjectId equals p.Id orderby p.Name.En select new { Access = a, p.Id, p.Slug, p.Name, p.Location, Domain = p.DomainCheckedAt == null ? null : p.Domain }).AsNoTracking().ToListAsync(ct);
        var links = await db.BrokerLinksAsync(Me, ct);
        return rows.ConvertAll(r =>
        {
            var link = links.GetValueOrDefault((r.Id, Me));
            return new BrokerProjectItem(r.Id, r.Slug, r.Name, r.Location, r.Access.Switches, link is { Link.IsActive: true } ? link.Link.Code : null, link?.Requests ?? 0, link?.Link.Presses ?? 0, r.Domain);
        });
    }

    private IQueryable<Domain.Masterplans.Masterplan> CurrentPlan(Guid projectId) =>
        db.Masterplans.AsNoTracking().Where(m => m.ProjectId == projectId && m.PublishedAt != null).OrderByDescending(m => m.Version);

    private async Task<MasterplanView?> PlanAsync(Project project, Dictionary<Guid, string> codes, CancellationToken ct)
    {
        if (await CurrentPlan(project.Id).FirstOrDefaultAsync(ct) is not { } plan) return null;
        var shapes = await db.MasterplanShapes.AsNoTracking().Where(s => s.MasterplanId == plan.Id).ToListAsync(ct);
        return new($"projects/{project.Id}/plan/{plan.FileId}", plan.Width, plan.Height, [.. shapes.Select(s => new ShapeView(codes[s.BuildingId], s.Points)).OrderBy(s => s.BuildingCode)], []);
    }
}
