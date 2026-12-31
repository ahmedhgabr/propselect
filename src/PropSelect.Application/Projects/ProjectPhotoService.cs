using Microsoft.EntityFrameworkCore;
using PropSelect.Application.Common;
using PropSelect.Application.Masterplans;
using PropSelect.Domain.Identity;
using PropSelect.Domain.Masterplans;
using PropSelect.Domain.Projects;

namespace PropSelect.Application.Projects;

/// <summary>Photos of a project. There is no draft: buyers of a published project see a change straight away.</summary>
public sealed class ProjectPhotoService(IAppDb db, ITenantContext context, IPlanDrawings drawings)
{
    public async Task<DrawingFile> GetFileAsync(Guid projectId, Guid fileId, CancellationToken ct)
    {
        context.Demand(Permission.View);
        return await db.PlanFiles.AsNoTracking()
            .Where(f => f.Id == fileId && db.ProjectPhotos.Any(p => p.ProjectId == projectId && (p.SmallFileId == f.Id || p.LargeFileId == f.Id)))
            .Select(f => new DrawingFile(f.ContentType, f.Content)).SingleOrDefaultAsync(ct) ?? throw new NotFoundException();
    }

    public async Task AddAsync(Guid projectId, byte[] file, CancellationToken ct)
    {
        var tenantId = context.Demand(Permission.ManageProjects);
        if (!await db.Projects.AnyAsync(p => p.Id == projectId, ct)) throw new NotFoundException();
        var orders = await db.ProjectPhotos.Where(p => p.ProjectId == projectId).Select(p => p.SortOrder).ToListAsync(ct);
        if (orders.Count >= ProjectPhoto.MaxPerProject) throw new ConflictException("tooManyPhotos");
        var photo = drawings.ReadPhoto(file);
        PlanFile small = new(tenantId, PlanFile.Jpeg, photo.SmallJpeg), large = new(tenantId, PlanFile.WebP, photo.LargeWebP);
        db.PlanFiles.AddRange(small, large);
        db.ProjectPhotos.Add(new(tenantId, projectId, small.Id, large.Id, photo.Width, photo.Height, orders.Count == 0 ? 1 : orders.Max() + 1));
        await db.SaveAsync(ct);
    }

    /// <summary>Needs every photo of the project once, so that a change by someone else in the meantime is noticed.</summary>
    public async Task ReorderAsync(Guid projectId, IReadOnlyList<Guid>? ids, CancellationToken ct)
    {
        context.Demand(Permission.ManageProjects);
        if (!await db.Projects.AnyAsync(p => p.Id == projectId, ct)) throw new NotFoundException();
        var photos = await db.ProjectPhotos.Where(p => p.ProjectId == projectId).ToDictionaryAsync(p => p.Id, ct);
        if (ids is null || ids.Count != photos.Count || !photos.Keys.ToHashSet().SetEquals(ids)) throw new ConflictException("changed");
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
}
