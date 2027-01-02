using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using PropSelect.Application.Common;
using PropSelect.Domain.Buildings;
using PropSelect.Domain.Common;
using PropSelect.Domain.Identity;

namespace PropSelect.Application.Masterplans;

/// <param name="From">A marked unit's number in the copied building.</param>
/// <param name="To">The number of the unit in the same place in the other building.</param>
public sealed record NumberPair(string From, string To);

/// <param name="Marked">Units marked on the copied building's drawings.</param>
/// <param name="Matched">How many of them have a unit in the same place here.</param>
/// <param name="OtherType">Matched units of another unit type, a sign that the building is not the same.</param>
/// <param name="Replaces">Floors whose own drawing would be replaced.</param>
/// <param name="ByOrder">Examples of units that were matched by their order on a floor, because the numbers say nothing.</param>
/// <param name="Token">Send it back to copy exactly these matches.</param>
public sealed record BuildingMatch(Guid Id, string Code, LocalizedText Name, int Marked, int Matched, int OtherType, int Replaces, IReadOnlyList<NumberPair> ByOrder, string Token);

public sealed record BuildingCopy(Guid Id, string? Token);

/// <summary>Gives other buildings of the project all floor drawings of one building.</summary>
public sealed partial class BuildingCopyService(IAppDb db, ITenantContext context, TimeProvider clock)
{
    private const int Examples = 4;

    private sealed record Place(Guid Id, Guid BuildingId, int Floor, string Number, Guid TypeId);
    private sealed record Pair(Place From, Place To, bool ByOrder);
    private sealed record Target(BuildingMatch Match, IReadOnlyList<Pair> Pairs);
    private sealed record Plan(Guid TenantId, IReadOnlyList<FloorLayout> Source, IReadOnlyDictionary<Guid, FloorLayoutShape> Shapes, IReadOnlyList<Target> Targets);

    public async Task<IReadOnlyList<BuildingMatch>> ListAsync(Guid buildingId, CancellationToken ct) =>
        [.. (await PlanAsync(buildingId, ct)).Targets.Select(t => t.Match)];

    /// <summary>All buildings or none. Floors of a building without a matching unit stay as they are.</summary>
    public async Task CopyAsync(Guid buildingId, IReadOnlyList<BuildingCopy>? buildings, bool visible, CancellationToken ct)
    {
        var plan = await PlanAsync(buildingId, ct);
        new Check()
            .That("buildings", buildings is { Count: > 0 }, "required")
            .That("buildings", buildings is null || buildings.DistinctBy(b => b.Id).Count() == buildings.Count && buildings.All(b => b.Id != buildingId))
            .Throw();
        var targets = plan.Targets.ToDictionary(t => t.Match.Id);
        var chosen = buildings!.Select(b => (Asked: b, Target: targets.GetValueOrDefault(b.Id) ?? throw new NotFoundException())).ToList();
        // A person confirmed the matches as they were shown. Any change since is a reason to look again.
        if (chosen.Any(x => x.Asked.Token != x.Target.Match.Token || x.Target.Pairs.Count == 0)) throw new ConflictException("changed");

        var now = clock.GetUtcNow().UtcDateTime;
        var ids = chosen.ConvertAll(x => x.Target.Match.Id);
        var existing = (await db.FloorLayouts.Where(l => ids.Contains(l.BuildingId)).ToListAsync(ct)).ToDictionary(l => (l.BuildingId, l.Floor));
        var source = plan.Source.ToDictionary(l => l.Floor);
        var replaced = new List<Guid>();
        foreach (var (_, target) in chosen)
            foreach (var floor in target.Pairs.GroupBy(p => p.From.Floor))
            {
                var from = source[floor.Key];
                if (existing.TryGetValue((target.Match.Id, floor.Key), out var layout))
                {
                    replaced.Add(layout.Id);
                    layout.SetDrawing(from.FileId, from.Width, from.Height, now);
                }
                else
                {
                    layout = new FloorLayout(plan.TenantId, target.Match.Id, floor.Key, from.FileId, from.Width, from.Height, now);
                    db.FloorLayouts.Add(layout);
                }
                layout.Show(visible, now);
                db.FloorLayoutShapes.AddRange(floor.Select(p => new FloorLayoutShape(plan.TenantId, target.Match.Id, layout.Id, p.To.Id, plan.Shapes[p.From.Id].Points)));
            }
        if (replaced.Count > 0) db.FloorLayoutShapes.RemoveRange(await db.FloorLayoutShapes.Where(s => replaced.Contains(s.FloorLayoutId)).ToListAsync(ct));
        await db.SaveAsync(ct);
        await db.DeleteUnusedPlanFilesAsync(ct);
    }

    private async Task<Plan> PlanAsync(Guid buildingId, CancellationToken ct)
    {
        var tenantId = context.Demand(Permission.ManageProjects);
        var own = await db.Buildings.AsNoTracking().SingleOrDefaultAsync(b => b.Id == buildingId, ct) ?? throw new NotFoundException();
        var others = await db.Buildings.AsNoTracking().Where(b => b.ProjectId == own.ProjectId && b.Id != buildingId).OrderBy(b => b.SortOrder).ThenBy(b => b.Code).ToListAsync(ct);
        var units = (await (
            from u in db.Units
            join f in db.Floors on u.FloorId equals f.Id
            where u.ProjectId == own.ProjectId
            select new Place(u.Id, u.BuildingId, f.Number, u.Number, u.UnitTypeId)).ToListAsync(ct)).ToLookup(u => (u.BuildingId, u.Floor));
        var layouts = await (
            from l in db.FloorLayouts.AsNoTracking()
            join b in db.Buildings on l.BuildingId equals b.Id
            where b.ProjectId == own.ProjectId
            orderby l.Floor
            select l).ToListAsync(ct);
        var source = layouts.Where(l => l.BuildingId == buildingId).ToList();
        var stored = (await db.FloorLayoutShapes.AsNoTracking().Where(s => s.BuildingId == buildingId).ToListAsync(ct)).ToDictionary(s => (s.FloorLayoutId, s.UnitId));
        // A unit that moved to another floor keeps its shape stored, but it is not on the drawing any more.
        var marked = source.ToDictionary(l => l.Floor, l => units[(buildingId, l.Floor)].Where(u => stored.ContainsKey((l.Id, u.Id))).ToList());
        var shapes = source.SelectMany(l => marked[l.Floor].Select(u => stored[(l.Id, u.Id)])).ToDictionary(s => s.UnitId);
        var drawn = layouts.ToLookup(l => l.BuildingId);

        var targets = others.ConvertAll(b =>
        {
            var pairs = source.SelectMany(l => MatchFloor(marked[l.Floor], [.. units[(buildingId, l.Floor)]], own.Code, [.. units[(b.Id, l.Floor)]], b.Code)).ToList();
            var floors = pairs.Select(p => p.From.Floor).ToHashSet();
            var replaced = drawn[b.Id].Where(l => floors.Contains(l.Floor)).ToList();
            var token = Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
            {
                Source = source.Select(l => l.RowVersion), Replaced = replaced.Select(l => l.RowVersion), Pairs = pairs.Select(p => new[] { p.From.Id, p.To.Id }).OrderBy(p => p[0]),
            })));
            return new Target(new(b.Id, b.Code, b.Name, shapes.Count, pairs.Count, pairs.Count(p => p.From.TypeId != p.To.TypeId), replaced.Count,
                [.. pairs.Where(p => p.ByOrder).OrderBy(p => p.From.Floor).ThenBy(p => InOrder(p.From.Number), StringComparer.Ordinal).Take(Examples).Select(p => new NumberPair(p.From.Number, p.To.Number))], token), pairs);
        });
        return new(tenantId, source, shapes, targets);
    }

    /// <summary>101 is 101, and B1-101 is B2-101. Numbers that run on through the project show in the order only.</summary>
    private static IEnumerable<Pair> MatchFloor(List<Place> marked, List<Place> from, string fromCode, List<Place> to, string toCode)
    {
        var byNumber = to.ToLookup(u => WithoutCode(u.Number, toCode));
        var pairs = new List<Pair>();
        foreach (var u in marked)
            if (byNumber[WithoutCode(u.Number, fromCode)].Take(2).ToList() is [var same]) pairs.Add(new(u, same, false));
        if (pairs.Count > marked.Count / 2 || from.Count != to.Count) return pairs;
        var (a, b) = (from.OrderBy(u => InOrder(u.Number), StringComparer.Ordinal).ToList(), to.OrderBy(u => InOrder(u.Number), StringComparer.Ordinal).ToList());
        return marked.Select(u => new Pair(u, b[a.IndexOf(u)], true));
    }

    private static string WithoutCode(string number, string code)
    {
        var plain = number.ToUpperInvariant();
        return plain.Length > code.Length + 1 && plain.StartsWith(code.ToUpperInvariant(), StringComparison.Ordinal) && !char.IsLetterOrDigit(plain[code.Length]) ? plain[(code.Length + 1)..] : plain;
    }

    /// <summary>So that 9 comes before 10.</summary>
    private static string InOrder(string number) => Digits().Replace(number.ToUpperInvariant(), m => m.Value.PadLeft(40, '0'));

    [GeneratedRegex(@"\d+")]
    private static partial Regex Digits();
}
