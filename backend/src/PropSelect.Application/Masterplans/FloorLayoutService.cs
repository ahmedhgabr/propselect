using Microsoft.EntityFrameworkCore;
using PropSelect.Application.Common;
using PropSelect.Domain.Buildings;
using PropSelect.Domain.Identity;
using PropSelect.Domain.Masterplans;

namespace PropSelect.Application.Masterplans;

public sealed record FloorShape(Guid UnitId, IReadOnlyList<PlanPoint>? Points);

/// <param name="RowVersion">Send it back with a change, so two people cannot overwrite each other.</param>
public sealed record FloorDrawing(int Floor, Guid FileId, bool IsSvg, int Width, int Height, bool IsVisible, string RowVersion, IReadOnlyList<FloorShape> Shapes);

/// <param name="From">A unit marked on the floor that is copied.</param>
/// <param name="To">The unit in the same place on the other floor.</param>
public sealed record UnitMatch(Guid From, Guid To);

/// <param name="RowVersion">Of the drawing that is replaced, if the floor has one.</param>
public sealed record FloorCopy(int Floor, string? RowVersion, IReadOnlyList<UnitMatch>? Units);

/// <summary>Drawings of whole floors. A unit that moved to another floor keeps its shape stored, but it is no longer shown.</summary>
public sealed class FloorLayoutService(IAppDb db, ITenantContext context, IPlanDrawings drawings, TimeProvider clock)
{
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task<IReadOnlyList<FloorDrawing>> ListAsync(Guid buildingId, CancellationToken ct)
    {
        context.Demand(Permission.View);
        await DemandBuildingAsync(buildingId, ct);
        var layouts = await (
            from l in db.FloorLayouts.AsNoTracking()
            join f in db.PlanFiles on l.FileId equals f.Id
            where l.BuildingId == buildingId
            orderby l.Floor
            select new { Layout = l, IsSvg = f.ContentType == PlanFile.Svg }).ToListAsync(ct);
        var shapes = (await ShapesOf(buildingId).AsNoTracking().ToListAsync(ct)).ToLookup(s => s.FloorLayoutId);
        return layouts.ConvertAll(x => new FloorDrawing(x.Layout.Floor, x.Layout.FileId, x.IsSvg, x.Layout.Width, x.Layout.Height, x.Layout.IsVisible,
            Convert.ToBase64String(x.Layout.RowVersion), [.. shapes[x.Layout.Id].Select(s => new FloorShape(s.UnitId, s.Points))]));
    }

    public async Task<DrawingFile> GetFileAsync(Guid buildingId, Guid fileId, CancellationToken ct)
    {
        context.Demand(Permission.View);
        return await db.PlanFiles.AsNoTracking().Where(f => f.Id == fileId && db.FloorLayouts.Any(l => l.BuildingId == buildingId && l.FileId == f.Id))
            .Select(f => new DrawingFile(f.ContentType, f.Content)).SingleOrDefaultAsync(ct) ?? throw new NotFoundException();
    }

    /// <summary>Shapes are kept when the proportions match. Otherwise the floor is also hidden, because it has nothing to pick.</summary>
    public async Task<UploadedPlan> UploadAsync(Guid buildingId, int floor, byte[] file, string? rowVersion, CancellationToken ct)
    {
        var tenantId = context.Demand(Permission.ManageProjects);
        if (!await db.Floors.AnyAsync(f => f.BuildingId == buildingId && f.Number == floor, ct)) throw new NotFoundException();
        var layout = await db.FloorLayouts.SingleOrDefaultAsync(l => l.BuildingId == buildingId && l.Floor == floor, ct);
        if (layout is not null) db.ExpectVersion(layout, rowVersion);
        var drawing = drawings.Read(file);
        var stored = new PlanFile(tenantId, drawing.ContentType, drawing.Content);
        db.PlanFiles.Add(stored);

        var removed = false;
        if (layout is null) db.FloorLayouts.Add(new FloorLayout(tenantId, buildingId, floor, stored.Id, drawing.Width, drawing.Height, Now));
        else
        {
            if (Math.Abs((double)layout.Width / layout.Height / ((double)drawing.Width / drawing.Height) - 1) >= 0.02)
            {
                removed = await RemoveShapesAsync(layout.Id, ct);
                layout.Show(false, Now);
            }
            layout.SetDrawing(stored.Id, drawing.Width, drawing.Height, Now);
        }
        await db.SaveAsync(ct);
        await db.DeleteUnusedPlanFilesAsync(ct);
        return new(drawing.PartsLeftOut, removed);
    }

    public async Task<SavedDraft> SaveShapesAsync(Guid buildingId, int floor, string? rowVersion, IReadOnlyList<FloorShape>? shapes, CancellationToken ct)
    {
        var tenantId = context.Demand(Permission.ManageProjects);
        var layout = await FindAsync(buildingId, floor, ct);
        db.ExpectVersion(layout, rowVersion);
        new Check()
            .That("shapes", shapes is not null, "required")
            .That("shapes", shapes?.All(s => MasterplanShape.AreValid(s.Points)) ?? false)
            .That("shapes", shapes is null || shapes.DistinctBy(s => s.UnitId).Count() == shapes.Count)
            .Throw();

        // A unit can be deleted or moved to another floor while the editor is open. Its shape is left out.
        var units = await UnitsOnAsync(buildingId, floor, ct);
        var existing = await db.FloorLayoutShapes.Where(s => s.FloorLayoutId == layout.Id).ToDictionaryAsync(s => s.UnitId, ct);
        foreach (var shape in shapes!.Where(s => units.Contains(s.UnitId)))
            if (existing.Remove(shape.UnitId, out var old)) old.MoveTo(shape.Points!);
            else db.FloorLayoutShapes.Add(new FloorLayoutShape(tenantId, buildingId, layout.Id, shape.UnitId, shape.Points!));
        db.FloorLayoutShapes.RemoveRange(existing.Values);
        layout.Touch(Now);
        await db.SaveAsync(ct);
        return new(Convert.ToBase64String(layout.RowVersion));
    }

    public async Task ShowAsync(Guid buildingId, int floor, string? rowVersion, bool visible, CancellationToken ct)
    {
        context.Demand(Permission.ManageProjects);
        var layout = await FindAsync(buildingId, floor, ct);
        db.ExpectVersion(layout, rowVersion);
        if (visible && !await ShapesOf(buildingId).AnyAsync(s => s.FloorLayoutId == layout.Id, ct)) throw new ConflictException("noUnitShapes");
        layout.Show(visible, Now);
        await db.SaveAsync(ct);
    }

    public async Task RemoveAsync(Guid buildingId, int floor, string? rowVersion, CancellationToken ct)
    {
        context.Demand(Permission.ManageProjects);
        var layout = await FindAsync(buildingId, floor, ct);
        db.ExpectVersion(layout, rowVersion);
        await RemoveShapesAsync(layout.Id, ct);
        db.FloorLayouts.Remove(layout);
        await db.SaveAsync(ct);
        await db.DeleteUnusedPlanFilesAsync(ct);
    }

    /// <summary>Gives other floors this floor's drawing and shapes, each shape for the unit the person matched. All floors or none.</summary>
    public async Task CopyAsync(Guid buildingId, int floor, string? rowVersion, IReadOnlyList<FloorCopy>? targets, bool visible, CancellationToken ct)
    {
        var tenantId = context.Demand(Permission.ManageProjects);
        var source = await FindAsync(buildingId, floor, ct);
        // The matches were made for the shapes as they were shown.
        if (Convert.ToBase64String(source.RowVersion) != rowVersion) throw new ConflictException("changed");
        new Check()
            .That("floors", targets is { Count: > 0 }, "required")
            .That("floors", targets is null || targets.DistinctBy(t => t.Floor).Count() == targets.Count && targets.All(t => t.Floor != floor))
            .That("floors", targets is null || targets.All(t => t.Units is { Count: > 0 } u && u.DistinctBy(m => m.To).Count() == u.Count && u.DistinctBy(m => m.From).Count() == u.Count))
            .Throw();

        var shapes = await ShapesOf(buildingId).AsNoTracking().Where(s => s.FloorLayoutId == source.Id).ToDictionaryAsync(s => s.UnitId, ct);
        var wanted = targets!.Select(t => t.Floor).ToList();
        var floors = await db.Floors.Where(f => f.BuildingId == buildingId && wanted.Contains(f.Number)).Select(f => f.Number).ToListAsync(ct);
        var units = (await (
            from u in db.Units
            join f in db.Floors on u.FloorId equals f.Id
            where u.BuildingId == buildingId && wanted.Contains(f.Number)
            select new { u.Id, f.Number }).ToListAsync(ct)).ToDictionary(u => u.Id, u => u.Number);
        var existing = await db.FloorLayouts.Where(l => l.BuildingId == buildingId && wanted.Contains(l.Floor)).ToDictionaryAsync(l => l.Floor, ct);
        foreach (var target in targets!)
        {
            if (!floors.Contains(target.Floor)) throw new NotFoundException();
            // Units that changed since the page was opened are a reason to look again, not to guess.
            if (target.Units!.Any(m => !shapes.ContainsKey(m.From) || !units.TryGetValue(m.To, out var on) || on != target.Floor)) throw new ConflictException("changed");
            if (existing.TryGetValue(target.Floor, out var layout))
            {
                // Without a version the page showed no drawing here, so someone added one since.
                db.ExpectVersion(layout, target.RowVersion ?? throw new ConflictException("changed"));
                await RemoveShapesAsync(layout.Id, ct);
                layout.SetDrawing(source.FileId, source.Width, source.Height, Now);
            }
            else
            {
                layout = new FloorLayout(tenantId, buildingId, target.Floor, source.FileId, source.Width, source.Height, Now);
                db.FloorLayouts.Add(layout);
            }
            layout.Show(visible, Now);
            db.FloorLayoutShapes.AddRange(target.Units!.Select(m => new FloorLayoutShape(tenantId, buildingId, layout.Id, m.To, shapes[m.From].Points)));
        }
        await db.SaveAsync(ct);
        await db.DeleteUnusedPlanFilesAsync(ct);
    }

    /// <summary>Only shapes of units that are on the drawing's floor now.</summary>
    private IQueryable<FloorLayoutShape> ShapesOf(Guid buildingId) =>
        from s in db.FloorLayoutShapes
        join l in db.FloorLayouts on s.FloorLayoutId equals l.Id
        join u in db.Units on s.UnitId equals u.Id
        join f in db.Floors on u.FloorId equals f.Id
        where l.BuildingId == buildingId && f.Number == l.Floor
        select s;

    private async Task<HashSet<Guid>> UnitsOnAsync(Guid buildingId, int floor, CancellationToken ct) =>
        [.. await db.Units.Where(u => u.BuildingId == buildingId && db.Floors.Any(f => f.Id == u.FloorId && f.Number == floor)).Select(u => u.Id).ToListAsync(ct)];

    private async Task<bool> RemoveShapesAsync(Guid layoutId, CancellationToken ct)
    {
        var shapes = await db.FloorLayoutShapes.Where(s => s.FloorLayoutId == layoutId).ToListAsync(ct);
        db.FloorLayoutShapes.RemoveRange(shapes);
        return shapes.Count > 0;
    }

    private async Task<FloorLayout> FindAsync(Guid buildingId, int floor, CancellationToken ct) =>
        await db.FloorLayouts.SingleOrDefaultAsync(l => l.BuildingId == buildingId && l.Floor == floor, ct) ?? throw new NotFoundException();

    private async Task DemandBuildingAsync(Guid id, CancellationToken ct)
    {
        if (!await db.Buildings.AnyAsync(b => b.Id == id, ct)) throw new NotFoundException();
    }
}
