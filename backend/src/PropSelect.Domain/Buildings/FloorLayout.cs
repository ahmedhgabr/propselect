using PropSelect.Domain.Common;
using PropSelect.Domain.Masterplans;

namespace PropSelect.Domain.Buildings;

/// <summary>
/// The drawing of a whole floor, where buyers pick a unit. It has no draft: buyers see nothing of it until it is
/// shown, and every change straight away after that.
/// </summary>
public sealed class FloorLayout : IAudited
{
    private FloorLayout() { }

    public FloorLayout(Guid tenantId, Guid buildingId, int floor, Guid fileId, int width, int height, DateTime nowUtc)
    {
        TenantId = tenantId;
        BuildingId = buildingId;
        Floor = floor;
        SetDrawing(fileId, width, height, nowUtc);
    }

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid BuildingId { get; private set; }
    public int Floor { get; private set; }
    public Guid FileId { get; private set; }

    /// <summary>Width and height give the drawing's proportions, not its size in pixels.</summary>
    public int Width { get; private set; }
    public int Height { get; private set; }
    public bool IsVisible { get; private set; }
    public DateTime UpdatedAt { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public string AuditLabel => Floor.ToString(System.Globalization.CultureInfo.InvariantCulture);

    public void SetDrawing(Guid fileId, int width, int height, DateTime nowUtc)
    {
        if (width <= 0 || height <= 0) throw new DomainException("The size of a drawing must be positive.");
        (FileId, Width, Height) = (fileId, width, height);
        Touch(nowUtc);
    }

    public void Show(bool visible, DateTime nowUtc)
    {
        IsVisible = visible;
        Touch(nowUtc);
    }

    /// <summary>Records an edit to the shapes, so a second editor is noticed.</summary>
    public void Touch(DateTime nowUtc) => UpdatedAt = nowUtc;
}

/// <summary>A clickable polygon linking part of a floor's drawing to a unit. Its status always comes from the unit.</summary>
public sealed class FloorLayoutShape : ITenantOwned
{
    private FloorLayoutShape() { }

    public FloorLayoutShape(Guid tenantId, Guid buildingId, Guid floorLayoutId, Guid unitId, IReadOnlyList<PlanPoint> points)
    {
        TenantId = tenantId;
        BuildingId = buildingId;
        FloorLayoutId = floorLayoutId;
        UnitId = unitId;
        MoveTo(points);
    }

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid BuildingId { get; private set; }
    public Guid FloorLayoutId { get; private set; }
    public Guid UnitId { get; private set; }
    public IReadOnlyList<PlanPoint> Points { get; private set; } = [];

    public void MoveTo(IReadOnlyList<PlanPoint> points)
    {
        if (!MasterplanShape.AreValid(points)) throw new DomainException("A shape needs 3 to 200 points inside the drawing.");
        Points = [.. points];
    }
}
