using PropSelect.Domain.Common;

namespace PropSelect.Domain.Inventory;

public sealed class UnitType : IAudited
{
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
    public string? FloorPlanUrl { get; private set; }

    public string AuditLabel => Name.En;

    public void Rename(LocalizedText name) => Name = name;
}
