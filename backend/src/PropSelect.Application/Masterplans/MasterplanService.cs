using Microsoft.EntityFrameworkCore;
using PropSelect.Application.Common;
using PropSelect.Domain.Identity;
using PropSelect.Domain.Masterplans;

namespace PropSelect.Application.Masterplans;

public sealed record PlanShape(Guid BuildingId, IReadOnlyList<PlanPoint>? Points);
public sealed record PlanBorder(string? Zone, IReadOnlyList<PlanPoint>? Points);

/// <param name="Borders">Only those that someone adjusted. The others follow the buildings.</param>
/// <param name="RowVersion">Send it back with a change, so two people cannot overwrite each other.</param>
public sealed record PlanDetails(int Version, Guid FileId, bool IsSvg, int Width, int Height, DateTime? PublishedAt, string RowVersion, IReadOnlyList<PlanShape> Shapes, IReadOnlyList<PlanBorder> Borders);
public sealed record PlanVersion(int Version, DateTime PublishedAt);

/// <param name="Published">What buyers see, once the project itself is published.</param>
/// <param name="Earlier">Earlier published versions, newest first.</param>
public sealed record MasterplanAdminView(PlanDetails? Draft, PlanDetails? Published, IReadOnlyList<PlanVersion> Earlier);
public sealed record UploadedPlan(bool PartsLeftOut, bool ShapesRemoved);
public sealed record SavedDraft(string RowVersion);
public sealed record DrawingFile(string ContentType, byte[] Content);

/// <summary>All edits happen on a draft. Buyers see nothing of it until it is published.</summary>
public sealed class MasterplanService(IAppDb db, ITenantContext context, IPlanDrawings drawings, TimeProvider clock)
{
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task<MasterplanAdminView> GetAsync(Guid projectId, CancellationToken ct)
    {
        context.Demand(Permission.View);
        await DemandProjectAsync(projectId, ct);
        var plans = await db.Masterplans.AsNoTracking().Where(m => m.ProjectId == projectId).OrderByDescending(m => m.Version).ToListAsync(ct);
        var published = plans.Where(m => m.PublishedAt is not null).ToList();
        return new(await DetailsAsync(plans.Find(m => m.PublishedAt is null), ct), await DetailsAsync(published.FirstOrDefault(), ct),
            [.. published.Skip(1).Select(m => new PlanVersion(m.Version, m.PublishedAt!.Value))]);
    }

    public async Task<DrawingFile> GetFileAsync(Guid projectId, Guid fileId, CancellationToken ct)
    {
        context.Demand(Permission.View);
        return await db.PlanFiles.AsNoTracking().Where(f => f.Id == fileId && db.Masterplans.Any(m => m.ProjectId == projectId && m.FileId == f.Id))
            .Select(f => new DrawingFile(f.ContentType, f.Content)).SingleOrDefaultAsync(ct) ?? throw new NotFoundException();
    }

    /// <summary>A small version for lists. Drawings made of lines fit any size already.</summary>
    public async Task<DrawingFile> GetThumbnailAsync(Guid projectId, Guid fileId, CancellationToken ct)
    {
        var file = await GetFileAsync(projectId, fileId, ct);
        return file.ContentType == PlanFile.Svg ? file : new(PlanFile.WebP, drawings.Thumbnail(file.Content));
    }

    /// <summary>
    /// Puts a new drawing on the draft, starting one if needed. Shapes are kept when the proportions match,
    /// because a corrected drawing usually has its buildings in the same places.
    /// </summary>
    public async Task<UploadedPlan> UploadAsync(Guid projectId, byte[] file, string? rowVersion, CancellationToken ct)
    {
        var tenantId = context.Demand(Permission.ManageProjects);
        await DemandProjectAsync(projectId, ct);
        var draft = await FindDraftAsync(projectId, ct);
        if (draft is not null) db.ExpectVersion(draft, rowVersion);
        var drawing = drawings.Read(file);
        var stored = new PlanFile(tenantId, drawing.ContentType, drawing.Content);
        db.PlanFiles.Add(stored);

        var before = draft ?? await PublishedAsync(projectId, null, ct);
        var fits = before is not null && Math.Abs((double)before.Width / before.Height / ((double)drawing.Width / drawing.Height) - 1) < 0.02;
        var shapes = before is null ? [] : await db.MasterplanShapes.Where(s => s.MasterplanId == before.Id).ToListAsync(ct);
        var borders = before is null ? [] : await db.MasterplanBorders.Where(s => s.MasterplanId == before.Id).ToListAsync(ct);
        if (draft is null)
        {
            draft = new Masterplan(tenantId, projectId, await NextVersionAsync(projectId, ct), stored.Id, drawing.Width, drawing.Height, Now);
            db.Masterplans.Add(draft);
            if (fits) Copy(shapes, borders, draft);
        }
        else
        {
            draft.SetDrawing(stored.Id, drawing.Width, drawing.Height, Now);
            if (!fits)
            {
                db.MasterplanShapes.RemoveRange(shapes);
                db.MasterplanBorders.RemoveRange(borders);
            }
        }
        await db.SaveAsync(ct);
        await db.DeleteUnusedPlanFilesAsync(ct);
        return new(drawing.PartsLeftOut, !fits && shapes.Count > 0);
    }

    /// <summary>Starts a draft from any published version, to edit it or to bring it back.</summary>
    public async Task StartDraftAsync(Guid projectId, int version, CancellationToken ct)
    {
        var tenantId = context.Demand(Permission.ManageProjects);
        await DemandProjectAsync(projectId, ct);
        if (await FindDraftAsync(projectId, ct) is not null) throw new ConflictException("changed");
        var from = await PublishedAsync(projectId, version, ct) ?? throw new NotFoundException();
        var draft = new Masterplan(tenantId, projectId, await NextVersionAsync(projectId, ct), from.FileId, from.Width, from.Height, Now);
        db.Masterplans.Add(draft);
        Copy(await db.MasterplanShapes.Where(s => s.MasterplanId == from.Id).ToListAsync(ct), await db.MasterplanBorders.Where(b => b.MasterplanId == from.Id).ToListAsync(ct), draft);
        await db.SaveAsync(ct);
    }

    /// <param name="borders">Null leaves them as they are.</param>
    public async Task<SavedDraft> SaveShapesAsync(Guid projectId, string? rowVersion, IReadOnlyList<PlanShape>? shapes, IReadOnlyList<PlanBorder>? borders, CancellationToken ct)
    {
        var tenantId = context.Demand(Permission.ManageProjects);
        var draft = await FindDraftAsync(projectId, ct) ?? throw new NotFoundException();
        db.ExpectVersion(draft, rowVersion);
        var ids = (shapes ?? []).Select(s => s.BuildingId).ToList();
        var known = await db.Buildings.CountAsync(b => b.ProjectId == projectId && ids.Contains(b.Id), ct);
        new Check()
            .That("shapes", shapes is not null, "required")
            .That("shapes", known == ids.Count) // Also catches the same building twice.
            .That("shapes", shapes?.All(s => MasterplanShape.AreValid(s.Points)) ?? false)
            .That("borders", borders?.All(b => MasterplanShape.AreValid(b.Points)) ?? true)
            .That("borders", borders is null || borders.DistinctBy(b => b.Zone?.ToUpperInvariant()).Count() == borders.Count)
            .Throw();

        var existing = await db.MasterplanShapes.Where(s => s.MasterplanId == draft.Id).ToDictionaryAsync(s => s.BuildingId, ct);
        foreach (var shape in shapes!)
            if (existing.Remove(shape.BuildingId, out var old)) old.MoveTo(shape.Points!);
            else db.MasterplanShapes.Add(new MasterplanShape(tenantId, projectId, draft.Id, shape.BuildingId, shape.Points!));
        db.MasterplanShapes.RemoveRange(existing.Values);
        if (borders is not null)
        {
            // A zone can lose its last building while its border is still open in an editor. Such a border is left out.
            var zones = await db.Buildings.Where(b => b.ProjectId == projectId && b.Zone != null).Select(b => b.Zone!).Distinct().ToListAsync(ct);
            var before = await db.MasterplanBorders.Where(b => b.MasterplanId == draft.Id).ToDictionaryAsync(b => b.Zone, StringComparer.OrdinalIgnoreCase, ct);
            foreach (var border in borders.Where(b => zones.Contains(b.Zone!, StringComparer.OrdinalIgnoreCase)))
                if (before.Remove(border.Zone!, out var old)) old.MoveTo(border.Points!);
                else db.MasterplanBorders.Add(new MasterplanBorder(tenantId, projectId, draft.Id, border.Zone!, border.Points!));
            db.MasterplanBorders.RemoveRange(before.Values);
        }
        draft.Touch(Now);
        await db.SaveAsync(ct);
        return new(Convert.ToBase64String(draft.RowVersion));
    }

    public async Task PublishAsync(Guid projectId, string? rowVersion, CancellationToken ct)
    {
        context.Demand(Permission.ManageProjects);
        var draft = await FindDraftAsync(projectId, ct) ?? throw new NotFoundException();
        db.ExpectVersion(draft, rowVersion);
        if (!await db.MasterplanShapes.AnyAsync(s => s.MasterplanId == draft.Id, ct)) throw new ConflictException("noShapes");
        draft.Publish(Now);
        await db.SaveAsync(ct);
    }

    public async Task DiscardAsync(Guid projectId, string? rowVersion, CancellationToken ct)
    {
        context.Demand(Permission.ManageProjects);
        var draft = await FindDraftAsync(projectId, ct) ?? throw new NotFoundException();
        db.ExpectVersion(draft, rowVersion);
        db.MasterplanShapes.RemoveRange(await db.MasterplanShapes.Where(s => s.MasterplanId == draft.Id).ToListAsync(ct));
        db.MasterplanBorders.RemoveRange(await db.MasterplanBorders.Where(b => b.MasterplanId == draft.Id).ToListAsync(ct));
        db.Masterplans.Remove(draft);
        await db.SaveAsync(ct);
        await db.DeleteUnusedPlanFilesAsync(ct);
    }

    private void Copy(IEnumerable<MasterplanShape> shapes, IEnumerable<MasterplanBorder> borders, Masterplan to)
    {
        db.MasterplanShapes.AddRange(shapes.Select(s => new MasterplanShape(s.TenantId, s.ProjectId, to.Id, s.BuildingId, s.Points)));
        db.MasterplanBorders.AddRange(borders.Select(b => new MasterplanBorder(b.TenantId, b.ProjectId, to.Id, b.Zone, b.Points)));
    }

    private async Task<PlanDetails?> DetailsAsync(Masterplan? plan, CancellationToken ct)
    {
        if (plan is null) return null;
        var type = await db.PlanFiles.Where(f => f.Id == plan.FileId).Select(f => f.ContentType).SingleAsync(ct);
        var shapes = await db.MasterplanShapes.AsNoTracking().Where(s => s.MasterplanId == plan.Id).ToListAsync(ct);
        var borders = await db.MasterplanBorders.AsNoTracking().Where(b => b.MasterplanId == plan.Id).ToListAsync(ct);
        return new(plan.Version, plan.FileId, type == PlanFile.Svg, plan.Width, plan.Height, plan.PublishedAt, Convert.ToBase64String(plan.RowVersion),
            [.. shapes.Select(s => new PlanShape(s.BuildingId, s.Points))], [.. borders.Select(b => new PlanBorder(b.Zone, b.Points))]);
    }

    private async Task DemandProjectAsync(Guid id, CancellationToken ct)
    {
        if (!await db.Projects.AnyAsync(p => p.Id == id, ct)) throw new NotFoundException();
    }

    private Task<Masterplan?> FindDraftAsync(Guid projectId, CancellationToken ct) =>
        db.Masterplans.SingleOrDefaultAsync(m => m.ProjectId == projectId && m.PublishedAt == null, ct);

    private Task<Masterplan?> PublishedAsync(Guid projectId, int? version, CancellationToken ct) =>
        db.Masterplans.AsNoTracking().Where(m => m.ProjectId == projectId && m.PublishedAt != null && (version == null || m.Version == version))
            .OrderByDescending(m => m.Version).FirstOrDefaultAsync(ct);

    private async Task<int> NextVersionAsync(Guid projectId, CancellationToken ct) =>
        (await db.Masterplans.Where(m => m.ProjectId == projectId).MaxAsync(m => (int?)m.Version, ct) ?? 0) + 1;
}
