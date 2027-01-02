using Microsoft.EntityFrameworkCore;
using PropSelect.Application.Common;
using PropSelect.Domain.Common;
using PropSelect.Domain.Identity;
using PropSelect.Domain.Inquiries;
using PropSelect.Domain.Inventory;

namespace PropSelect.Application.Inventory;

public sealed record OverviewProject(Guid Id, LocalizedText Name, string Currency);
public sealed record OverviewBuilding(Guid Id, Guid ProjectId, string Code, LocalizedText Name);
public sealed record OverviewType(Guid Id, LocalizedText Name);

/// <summary>Units of one building, type and status together.</summary>
/// <param name="Value">Sum of their main prices.</param>
/// <param name="Unpriced">How many have no price, and so are missing from the value.</param>
public sealed record StockGroup(Guid ProjectId, Guid BuildingId, Guid UnitTypeId, UnitStatus Status, int Units, decimal Value, int Unpriced);

/// <param name="Source">The name of a link. Empty for requests without one.</param>
/// <param name="Weeks">Requests in each week, the oldest first.</param>
public sealed record RequestSource(Guid ProjectId, string? Source, bool ByBroker, IReadOnlyList<int> Weeks);
public sealed record AskedUnit(Guid UnitId, Guid ProjectId, Guid BuildingId, string BuildingCode, string Number, UnitStatus Status, int Requests);

/// <param name="Weeks">The Sundays on which the weeks start. The last week is still running.</param>
public sealed record RequestOverview(IReadOnlyList<DateOnly> Weeks, IReadOnlyList<RequestSource> Sources, IReadOnlyList<AskedUnit> MostAsked);

/// <param name="Requests">Empty for roles that can't open inquiries.</param>
public sealed record Overview(IReadOnlyList<OverviewProject> Projects, IReadOnlyList<OverviewBuilding> Buildings, IReadOnlyList<OverviewType> Types, IReadOnlyList<StockGroup> Stock, RequestOverview? Requests);

/// <summary>Where sales stand. Uses list prices, because the price a unit was finally sold for isn't recorded.</summary>
public sealed class OverviewService(IAppDb db, ITenantContext context, TimeProvider clock)
{
    private const int Weeks = 12;
    private const int MostAsked = 10;

    public async Task<Overview> GetAsync(CancellationToken ct)
    {
        context.Demand(Permission.View);
        var projects = await db.Projects.AsNoTracking().OrderBy(p => p.Code).Select(p => new OverviewProject(p.Id, p.Name, p.CurrencyCode)).ToListAsync(ct);
        var buildings = await db.Buildings.AsNoTracking().OrderBy(b => b.SortOrder).ThenBy(b => b.Code).Select(b => new OverviewBuilding(b.Id, b.ProjectId, b.Code, b.Name)).ToListAsync(ct);
        var types = await db.UnitTypes.AsNoTracking().Select(t => new OverviewType(t.Id, t.Name)).ToListAsync(ct);
        var stock = await db.Units.GroupBy(u => new { u.ProjectId, u.BuildingId, u.UnitTypeId, u.Status })
            .Select(g => new StockGroup(g.Key.ProjectId, g.Key.BuildingId, g.Key.UnitTypeId, g.Key.Status, g.Count(), g.Sum(u => u.Price ?? 0), g.Count(u => u.Price == null))).ToListAsync(ct);
        return new(projects, buildings, types, stock, context.Role?.Allows(Permission.HandleInquiries) == true ? await RequestsAsync(ct) : null);
    }

    /// <summary>Counts only. No buyer's details are read.</summary>
    private async Task<RequestOverview> RequestsAsync(CancellationToken ct)
    {
        var today = clock.Today();
        var first = today.AddDays(-(int)today.DayOfWeek - 7 * (Weeks - 1)); // The working week starts on Sunday.
        var since = first.AddDays(-1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc); // A little early. The day in Cairo is checked below.
        var rows = (await db.Inquiries.AsNoTracking().Where(i => i.CreatedAt >= since)
            .Select(i => new { i.ProjectId, i.SourceLinkId, i.CreatedAt, i.UnitId, Listed = i.Units.Select(u => u.UnitId).ToList() }).ToListAsync(ct))
            .Select(i => new { i.ProjectId, i.SourceLinkId, i.UnitId, i.Listed, Day = DateOnly.FromDateTime(CairoTime.Of(i.CreatedAt)) }).Where(i => i.Day >= first).ToList();
        var links = await db.SourceLinks.AsNoTracking().Select(l => new { l.Id, l.Name, IsBroker = l.BrokerId != null }).ToDictionaryAsync(l => l.Id, ct);
        var sources = rows.GroupBy(r => (r.ProjectId, r.SourceLinkId)).Select(g =>
        {
            var weeks = new int[Weeks];
            foreach (var r in g) weeks[(r.Day.DayNumber - first.DayNumber) / 7]++;
            var link = g.Key.SourceLinkId is { } id ? links[id] : null;
            return new RequestSource(g.Key.ProjectId, link?.Name, link?.IsBroker ?? false, weeks);
        }).OrderByDescending(s => s.Weeks.Sum()).ThenBy(s => s.Source, StringComparer.CurrentCulture).ToList();

        // A unit counts once for each request that names it, directly or on the buyer's list. Per project, so one busy project doesn't hide another's.
        var asked = rows.SelectMany(r => r.Listed.Concat(r.UnitId is { } u ? [u] : Array.Empty<Guid>()).Distinct().Select(u => (r.ProjectId, Unit: u)))
            .GroupBy(x => x).Select(g => (g.Key.ProjectId, g.Key.Unit, Count: g.Count()))
            .GroupBy(x => x.ProjectId).SelectMany(p => p.OrderByDescending(x => x.Count).ThenBy(x => x.Unit).Take(MostAsked)).ToDictionary(x => x.Unit, x => x.Count);
        var units = await (from u in db.Units.AsNoTracking() where asked.Keys.Contains(u.Id) join b in db.Buildings on u.BuildingId equals b.Id select new { u.Id, u.ProjectId, u.BuildingId, b.Code, u.Number, u.Status }).ToListAsync(ct);
        return new([.. Enumerable.Range(0, Weeks).Select(w => first.AddDays(7 * w))], sources,
            [.. units.Select(u => new AskedUnit(u.Id, u.ProjectId, u.BuildingId, u.Code, u.Number, u.Status, asked[u.Id])).OrderByDescending(u => u.Requests).ThenBy(u => u.BuildingCode, StringComparer.Ordinal).ThenBy(u => u.Number, StringComparer.Ordinal)]);
    }
}
