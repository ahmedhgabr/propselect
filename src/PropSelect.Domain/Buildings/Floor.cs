using PropSelect.Domain.Common;

namespace PropSelect.Domain.Buildings;

public sealed class Floor : ITenantOwned
{
    private Floor() { }

    public Floor(Guid tenantId, Guid buildingId, int number)
    {
        TenantId = tenantId;
        BuildingId = buildingId;
        Number = number;
    }

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid BuildingId { get; private set; }
    /// <summary>Zero is the ground floor; basements are negative.</summary>
    public int Number { get; private set; }
}
