using PropSelect.Domain.Common;

namespace PropSelect.Domain.Inventory;

public sealed class UnitType : IAudited
{
    private static readonly HashSet<string> Hidden = [nameof(FloorPlanUrl)];

    private UnitType() { }

    public UnitType(Guid tenantId, LocalizedText name, string? floorPlanUrl)
    {
        TenantId = tenantId;
        Name = name;
        FloorPlanUrl = floorPlanUrl;
    }

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public LocalizedText Name { get; private set; } = null!;
    /// <summary>A drawing that comes with the app. Only the sample project has one.</summary>
    public string? FloorPlanUrl { get; private set; }
    /// <summary>The uploaded drawing.</summary>
    public Guid? FloorPlanFileId { get; private set; }

    public string AuditLabel => Name.En;
    public IReadOnlySet<string> HiddenFromHistory => Hidden;

    public void Rename(LocalizedText name) => Name = name;

    /// <summary>Null removes the floor plan.</summary>
    public void SetFloorPlan(Guid? fileId) => (FloorPlanFileId, FloorPlanUrl) = (fileId, null);
}
