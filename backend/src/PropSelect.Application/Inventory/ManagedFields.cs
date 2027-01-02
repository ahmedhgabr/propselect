using Microsoft.EntityFrameworkCore;
using PropSelect.Application.Common;
using PropSelect.Application.Imports;

namespace PropSelect.Application.Inventory;

/// <summary>What Odoo is in charge of in a project. Nobody can change it here.</summary>
public sealed record ManagedFields(bool Price, bool Status, IReadOnlyList<Guid> Plans)
{
    public static readonly ManagedFields None = new(false, false, []);

    public bool Any => Price || Status || Plans.Count > 0;

    public void Refuse(bool price = false, bool status = false, IEnumerable<Guid>? plans = null)
    {
        if (price && Price || status && Status || plans?.Any(Plans.Contains) == true) throw new ConflictException("managedByOdoo");
    }
}

internal static class ManagedFieldsQuery
{
    public static async Task<ManagedFields> ManagedFieldsAsync(this IAppDb db, Guid projectId, CancellationToken ct)
    {
        var feed = await db.UnitFeeds.AsNoTracking().SingleOrDefaultAsync(f => f.ProjectId == projectId && f.InCharge, ct);
        if (feed is null) return ManagedFields.None;
        bool Has(UnitField field) => feed.Matches.Any(m => m.Field == field.ToString());
        return new(Has(UnitField.Price), Has(UnitField.Status), [.. feed.Matches.Select(m => m.PlanId).OfType<Guid>()]);
    }
}
