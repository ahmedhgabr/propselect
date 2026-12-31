using Microsoft.EntityFrameworkCore;
using PropSelect.Application.Common;
using PropSelect.Domain.Buildings;
using PropSelect.Domain.Identity;

namespace PropSelect.Application.Inventory;

/// <param name="Zone">Empty takes the buildings out of their zone.</param>
public sealed record ZoneBuildings(IReadOnlyList<Guid>? BuildingIds, string? Zone);
public sealed record ZoneRename(string? From, string? To);
public sealed record SavedZone(string? Zone);

/// <summary>A zone is only a name that buildings share. It exists as long as a building has it.</summary>
public sealed class ZoneService(IAppDb db, ITenantContext context)
{
    public async Task<SavedZone> AssignAsync(Guid projectId, ZoneBuildings input, CancellationToken ct)
    {
        context.Demand(Permission.ManageProjects);
        var ids = (input.BuildingIds ?? []).Distinct().ToList();
        Check(input.Zone).That("buildingIds", ids.Count > 0, "required").Throw();
        var buildings = await db.Buildings.Where(b => b.ProjectId == projectId && ids.Contains(b.Id)).ToListAsync(ct);
        if (buildings.Count != ids.Count) throw new NotFoundException();
        var zone = await db.SpellZoneAsync(projectId, input.Zone, ct);
        foreach (var building in buildings) building.SetZone(zone);
        await db.SaveAsync(ct);
        return new(zone);
    }

    public async Task<SavedZone> RenameAsync(Guid projectId, ZoneRename input, CancellationToken ct)
    {
        context.Demand(Permission.ManageProjects);
        Check(input.To, "to").That("to", !string.IsNullOrWhiteSpace(input.To), "required").Throw();
        var buildings = await db.Buildings.Where(b => b.ProjectId == projectId && b.Zone == input.From).ToListAsync(ct);
        if (buildings.Count == 0) throw new NotFoundException();
        var to = input.To!.Trim();
        // Two zones never become one by a rename, because one of their borders would be lost. A change of capitals is fine.
        if (await db.Buildings.AnyAsync(b => b.ProjectId == projectId && b.Zone == to && b.Zone != input.From, ct)) throw new InvalidInputException("to", "taken");
        // A border left behind by a zone that no longer exists would be in the way.
        var plans = db.Masterplans.Where(m => m.ProjectId == projectId).Select(m => m.Id);
        db.MasterplanBorders.RemoveRange(await db.MasterplanBorders.Where(b => plans.Contains(b.MasterplanId) && b.Zone == to && b.Zone != input.From).ToListAsync(ct));
        foreach (var border in await db.MasterplanBorders.Where(b => plans.Contains(b.MasterplanId) && b.Zone == input.From).ToListAsync(ct)) border.Rename(to);
        foreach (var building in buildings) building.SetZone(to);
        await db.SaveAsync(ct);
        return new(to);
    }

    private static Check Check(string? zone, string field = "zone") => new Check().That(field, zone is null || zone.Trim().Length <= Building.MaxZone, "tooLong");
}

internal static class ZoneNames
{
    /// <summary>"north" and "North" are one zone, so a zone that exists keeps its spelling. Empty means no zone.</summary>
    public static async Task<string?> SpellZoneAsync(this IAppDb db, Guid projectId, string? zone, CancellationToken ct)
    {
        zone = zone?.Trim();
        if (string.IsNullOrEmpty(zone)) return null;
        return await db.Buildings.Where(b => b.ProjectId == projectId && b.Zone == zone).Select(b => b.Zone).FirstOrDefaultAsync(ct) ?? zone;
    }
}
