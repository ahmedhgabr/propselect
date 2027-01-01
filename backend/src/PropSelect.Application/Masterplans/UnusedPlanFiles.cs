using Microsoft.EntityFrameworkCore;
using PropSelect.Application.Common;

namespace PropSelect.Application.Masterplans;

internal static class UnusedPlanFiles
{
    /// <summary>
    /// A file is saved together with what uses it, so one that nothing uses is no longer needed.
    /// Anything new that stores a drawing must be added here.
    /// </summary>
    public static Task<int> DeleteUnusedPlanFilesAsync(this IAppDb db, CancellationToken ct) =>
        db.PlanFiles.Where(f => !db.Masterplans.Any(m => m.FileId == f.Id) && !db.FloorLayouts.Any(l => l.FileId == f.Id) && !db.UnitTypes.Any(t => t.FloorPlanFileId == f.Id)
            && !db.ProjectPhotos.Any(p => p.SmallFileId == f.Id || p.LargeFileId == f.Id)
            && !db.Brands.Any(b => b.LogoFileId == f.Id)).ExecuteDeleteAsync(ct);
}
