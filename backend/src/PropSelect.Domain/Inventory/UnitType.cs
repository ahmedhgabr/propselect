using PropSelect.Domain.Common;

namespace PropSelect.Domain.Inventory;

/// <summary>A kind of home within one project. "Type A" of another project is a different type.</summary>
public sealed class UnitType : IAudited
{
    public const int MaxRooms = 40;

    private static readonly HashSet<string> Hidden = [nameof(FloorPlanUrl)];

    private UnitType() { }

    public UnitType(Guid tenantId, Guid projectId, LocalizedText name, string? floorPlanUrl)
    {
        TenantId = tenantId;
        ProjectId = projectId;
        Name = name;
        FloorPlanUrl = floorPlanUrl;
    }

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid ProjectId { get; private set; }
    public LocalizedText Name { get; private set; } = null!;
    /// <summary>A drawing that comes with the app. Only the sample project has one.</summary>
    public string? FloorPlanUrl { get; private set; }
    /// <summary>The uploaded drawing.</summary>
    public Guid? FloorPlanFileId { get; private set; }
    /// <summary>In the order buyers see them. They usually add up to less than a unit's area, which includes walls.</summary>
    public IReadOnlyList<Room> Rooms { get; private set; } = [];

    public string AuditLabel => Name.En;
    public IReadOnlySet<string> HiddenFromHistory => Hidden;

    public void Rename(LocalizedText name) => Name = name;

    public void SetRooms(IReadOnlyList<Room> rooms)
    {
        if (rooms.Count > MaxRooms) throw new DomainException("Too many rooms.");
        Rooms = [.. rooms];
    }

    /// <summary>Null removes the floor plan.</summary>
    public void SetFloorPlan(Guid? fileId) => (FloorPlanFileId, FloorPlanUrl) = (fileId, null);
}
