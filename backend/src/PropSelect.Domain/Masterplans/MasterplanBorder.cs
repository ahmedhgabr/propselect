using PropSelect.Domain.Common;

namespace PropSelect.Domain.Masterplans;

/// <summary>A zone's border that someone adjusted. Zones without one get a border drawn around their buildings, which is not stored.</summary>
public sealed class MasterplanBorder : ITenantOwned
{
    private MasterplanBorder() { }

    public MasterplanBorder(Guid tenantId, Guid projectId, Guid masterplanId, string zone, IReadOnlyList<PlanPoint> points)
    {
        TenantId = tenantId;
        ProjectId = projectId;
        MasterplanId = masterplanId;
        Rename(zone);
        MoveTo(points);
    }

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid ProjectId { get; private set; }
    public Guid MasterplanId { get; private set; }
    public string Zone { get; private set; } = null!;
    public IReadOnlyList<PlanPoint> Points { get; private set; } = [];

    public void Rename(string zone) => Zone = Guard.Text(zone, "Zone", Buildings.Building.MaxZone);

    public void MoveTo(IReadOnlyList<PlanPoint> points)
    {
        if (!MasterplanShape.AreValid(points)) throw new DomainException("A border needs 3 to 200 points inside the drawing.");
        Points = [.. points];
    }
}
