using Microsoft.EntityFrameworkCore;
using PropSelect.Application.Common;
using PropSelect.Application.Masterplans;
using PropSelect.Domain.Identity;
using PropSelect.Domain.Masterplans;

namespace PropSelect.Application.Inventory;

public sealed record UploadedFloorPlan(bool PartsLeftOut);

/// <summary>One floor plan per unit type. There is no draft: buyers see a change straight away.</summary>
public sealed class FloorPlanService(IAppDb db, ITenantContext context, IPlanDrawings drawings)
{
    public async Task<DrawingFile> GetFileAsync(Guid unitTypeId, Guid fileId, CancellationToken ct)
    {
        context.Demand(Permission.View);
        return await db.PlanFiles.AsNoTracking().Where(f => f.Id == fileId && db.UnitTypes.Any(t => t.Id == unitTypeId && t.FloorPlanFileId == f.Id))
            .Select(f => new DrawingFile(f.ContentType, f.Content)).SingleOrDefaultAsync(ct) ?? throw new NotFoundException();
    }

    public async Task<UploadedFloorPlan> UploadAsync(Guid unitTypeId, byte[] file, CancellationToken ct)
    {
        var tenantId = context.Demand(Permission.ManageProjects);
        var type = await db.UnitTypes.SingleOrDefaultAsync(t => t.Id == unitTypeId, ct) ?? throw new NotFoundException();
        var drawing = drawings.Read(file);
        var stored = new PlanFile(tenantId, drawing.ContentType, drawing.Content);
        db.PlanFiles.Add(stored);
        type.SetFloorPlan(stored.Id);
        await db.SaveAsync(ct);
        await db.DeleteUnusedPlanFilesAsync(ct);
        return new(drawing.PartsLeftOut);
    }

    public async Task RemoveAsync(Guid unitTypeId, CancellationToken ct)
    {
        context.Demand(Permission.ManageProjects);
        var type = await db.UnitTypes.SingleOrDefaultAsync(t => t.Id == unitTypeId, ct) ?? throw new NotFoundException();
        type.SetFloorPlan(null);
        await db.SaveAsync(ct);
        await db.DeleteUnusedPlanFilesAsync(ct);
    }
}
