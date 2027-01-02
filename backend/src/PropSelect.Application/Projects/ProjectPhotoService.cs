using Microsoft.EntityFrameworkCore;
using PropSelect.Application.Common;
using PropSelect.Application.Masterplans;
using PropSelect.Domain.Common;
using PropSelect.Domain.Identity;
using PropSelect.Domain.Masterplans;
using PropSelect.Domain.Projects;

namespace PropSelect.Application.Projects;

public sealed record PhotoInput(
    PhotoKind? Kind, DateOnly? TakenOn, bool IsProgress, Guid? BuildingId, Guid? UnitTypeId, Guid? SpotId, string? NoteEn, string? NoteAr);

public sealed record SpotInput(string? NameEn, string? NameAr, double? X, double? Y, int? Direction);

/// <summary>Pictures of a project. There is no draft: buyers of a published project see a change straight away.</summary>
public sealed class ProjectPhotoService(IAppDb db, ITenantContext context, IPlanDrawings drawings, TimeProvider clock)
{
    public async Task<DrawingFile> GetFileAsync(Guid projectId, Guid fileId, CancellationToken ct)
    {
        context.Demand(Permission.View);
        return await db.PlanFiles.AsNoTracking()
            .Where(f => f.Id == fileId && db.ProjectPhotos.Any(p => p.ProjectId == projectId && (p.SmallFileId == f.Id || p.LargeFileId == f.Id)))
            .Select(f => new DrawingFile(f.ContentType, f.Content)).SingleOrDefaultAsync(ct) ?? throw new NotFoundException();
    }

    public async Task AddAsync(Guid projectId, byte[] file, PhotoInput input, CancellationToken ct)
    {
        var tenantId = context.Demand(Permission.ManageProjects);
        if (!await db.Projects.AnyAsync(p => p.Id == projectId, ct)) throw new NotFoundException();
        var details = await ValidateAsync(projectId, input, ct);
        var order = await NextAsync(projectId, details, ct);
        var photo = drawings.ReadPhoto(file);
        PlanFile small = new(tenantId, PlanFile.Jpeg, photo.SmallJpeg), large = new(tenantId, PlanFile.WebP, photo.LargeWebP);
        db.PlanFiles.AddRange(small, large);
        db.ProjectPhotos.Add(new(tenantId, projectId, small.Id, large.Id, photo.Width, photo.Height, order, details));
        await db.SaveAsync(ct);
    }

    public async Task DescribeAsync(Guid projectId, Guid id, PhotoInput input, CancellationToken ct)
    {
        context.Demand(Permission.ManageProjects);
        var photo = await db.ProjectPhotos.SingleOrDefaultAsync(p => p.ProjectId == projectId && p.Id == id, ct) ?? throw new NotFoundException();
        var details = await ValidateAsync(projectId, input, ct);
        if ((photo.IsProgress, photo.BuildingId, photo.UnitTypeId) != (details.IsProgress, details.BuildingId, details.UnitTypeId)) photo.MoveTo(await NextAsync(projectId, details, ct));
        photo.Describe(details);
        await db.SaveAsync(ct);
    }

    /// <summary>Needs every photo that is shown together once, so that a change by someone else in the meantime is noticed.</summary>
    public async Task ReorderAsync(Guid projectId, IReadOnlyList<Guid>? ids, CancellationToken ct)
    {
        context.Demand(Permission.ManageProjects);
        if (!await db.Projects.AnyAsync(p => p.Id == projectId, ct)) throw new NotFoundException();
        if (ids is null or []) throw new ConflictException("changed");
        var first = await db.ProjectPhotos.AsNoTracking().SingleOrDefaultAsync(p => p.ProjectId == projectId && p.Id == ids[0], ct) ?? throw new ConflictException("changed");
        var photos = await Together(projectId, first.IsProgress, first.BuildingId, first.UnitTypeId).ToDictionaryAsync(p => p.Id, ct);
        if (ids.Count != photos.Count || !photos.Keys.ToHashSet().SetEquals(ids)) throw new ConflictException("changed");
        for (var i = 0; i < ids.Count; i++) photos[ids[i]].MoveTo(i + 1);
        await db.SaveAsync(ct);
    }

    public async Task DeleteAsync(Guid projectId, Guid id, CancellationToken ct)
    {
        context.Demand(Permission.ManageProjects);
        db.ProjectPhotos.Remove(await db.ProjectPhotos.SingleOrDefaultAsync(p => p.ProjectId == projectId && p.Id == id, ct) ?? throw new NotFoundException());
        await db.SaveAsync(ct);
        await db.DeleteUnusedPlanFilesAsync(ct);
    }

    public async Task<Guid> AddSpotAsync(Guid projectId, SpotInput input, CancellationToken ct)
    {
        var tenantId = context.Demand(Permission.ManageProjects);
        Validate(input);
        if (!await db.Projects.AnyAsync(p => p.Id == projectId, ct)) throw new NotFoundException();
        if (await db.PhotoSpots.CountAsync(s => s.ProjectId == projectId, ct) >= PhotoSpot.MaxPerProject) throw new ConflictException("tooManySpots");
        var spot = new PhotoSpot(tenantId, projectId, new(input.NameEn!, input.NameAr!), input.X, input.Y, input.Direction);
        db.PhotoSpots.Add(spot);
        await db.SaveAsync(ct);
        return spot.Id;
    }

    public async Task ChangeSpotAsync(Guid id, SpotInput input, CancellationToken ct)
    {
        context.Demand(Permission.ManageProjects);
        Validate(input);
        var spot = await db.PhotoSpots.SingleOrDefaultAsync(s => s.Id == id, ct) ?? throw new NotFoundException();
        spot.Update(new(input.NameEn!, input.NameAr!), input.X, input.Y, input.Direction);
        await db.SaveAsync(ct);
    }

    /// <summary>Its pictures stay.</summary>
    public async Task DeleteSpotAsync(Guid id, CancellationToken ct)
    {
        context.Demand(Permission.ManageProjects);
        var spot = await db.PhotoSpots.SingleOrDefaultAsync(s => s.Id == id, ct) ?? throw new NotFoundException();
        foreach (var photo in await db.ProjectPhotos.Where(p => p.SpotId == id).ToListAsync(ct)) photo.LeaveSpot();
        db.PhotoSpots.Remove(spot);
        await db.SaveAsync(ct);
    }

    private static void Validate(SpotInput input) => new Check().Text("nameEn", input.NameEn).Text("nameAr", input.NameAr)
        .That("x", input.X is null == input.Y is null && input.X is null or >= 0 and <= 1 && input.Y is null or >= 0 and <= 1)
        .That("direction", input.Direction is null or >= 0 and <= 359).Throw();

    private IQueryable<ProjectPhoto> Together(Guid projectId, bool progress, Guid? buildingId, Guid? unitTypeId) =>
        db.ProjectPhotos.Where(p => p.ProjectId == projectId && p.IsProgress == progress && (progress || p.BuildingId == buildingId && p.UnitTypeId == unitTypeId));

    private async Task<int> NextAsync(Guid projectId, PhotoDetails d, CancellationToken ct)
    {
        var orders = await Together(projectId, d.IsProgress, d.BuildingId, d.UnitTypeId).Select(p => p.SortOrder).ToListAsync(ct);
        if (orders.Count >= (d.IsProgress ? ProjectPhoto.MaxProgress : ProjectPhoto.MaxTogether)) throw new ConflictException("tooManyPhotos");
        return orders.Count == 0 ? 1 : orders.Max() + 1;
    }

    private async Task<PhotoDetails> ValidateAsync(Guid projectId, PhotoInput x, CancellationToken ct)
    {
        var real = x.Kind == PhotoKind.Real;
        // A day ahead, because it can be tomorrow already where the photo was taken.
        var latest = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime).AddDays(1);
        var check = new Check()
            .That("kind", x.Kind is not null, "required")
            .That("kind", !x.IsProgress || real, "progressReal")
            .That("takenOn", !real || x.TakenOn is not null, "required")
            .That("takenOn", x.TakenOn is null || x.TakenOn.Value.Year >= 1990 && x.TakenOn <= latest, "date")
            .That("buildingId", x.BuildingId is null || await db.Buildings.AnyAsync(b => b.Id == x.BuildingId && b.ProjectId == projectId, ct))
            .That("unitTypeId", x.UnitTypeId is null || !x.IsProgress && x.BuildingId is null && await db.UnitTypes.AnyAsync(t => t.Id == x.UnitTypeId && t.ProjectId == projectId, ct))
            .That("spotId", x.SpotId is null || await db.PhotoSpots.AnyAsync(s => s.Id == x.SpotId && s.ProjectId == projectId, ct));
        if (!string.IsNullOrWhiteSpace(x.NoteEn) || !string.IsNullOrWhiteSpace(x.NoteAr)) check.Text("noteEn", x.NoteEn, ProjectPhoto.MaxNote).Text("noteAr", x.NoteAr, ProjectPhoto.MaxNote);
        check.Throw();
        return new(x.Kind, real ? x.TakenOn : null, x.IsProgress, x.BuildingId, x.UnitTypeId, x.SpotId, x.NoteEn, x.NoteAr);
    }
}
