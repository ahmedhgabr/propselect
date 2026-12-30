using PropSelect.Domain.Common;

namespace PropSelect.Domain.Masterplans;

/// <summary>A position on the drawing, from 0 to 1 on each axis, independent of the image's size.</summary>
public readonly record struct PlanPoint(double X, double Y);

/// <summary>A clickable polygon linking part of a masterplan to a building.</summary>
public sealed class MasterplanShape : ITenantOwned
{
    private MasterplanShape() { }

    public MasterplanShape(Guid tenantId, Guid projectId, Guid masterplanId, Guid buildingId, IReadOnlyList<PlanPoint> points)
    {
        if (points.Count is < 3 or > 200) throw new DomainException("A shape needs 3 to 200 points.");
        if (points.Any(p => !(p.X is >= 0 and <= 1 && p.Y is >= 0 and <= 1)))
            throw new DomainException("Shape points must lie inside the drawing.");
        TenantId = tenantId;
        ProjectId = projectId;
        MasterplanId = masterplanId;
        BuildingId = buildingId;
        Points = [.. points];
    }

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid ProjectId { get; private set; }
    public Guid MasterplanId { get; private set; }
    public Guid BuildingId { get; private set; }
    public IReadOnlyList<PlanPoint> Points { get; private set; } = [];
}
