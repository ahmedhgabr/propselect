using PropSelect.Domain.Common;

namespace PropSelect.Domain.Projects;

/// <summary>A place that pictures are taken from, again and again. Its photos show progress over time, and can be compared with a render.</summary>
public sealed class PhotoSpot : IAudited
{
    public const int MaxPerProject = 40;

    private PhotoSpot() { }

    public PhotoSpot(Guid tenantId, Guid projectId, LocalizedText name, double? x, double? y, int? direction)
    {
        TenantId = tenantId;
        ProjectId = projectId;
        Update(name, x, y, direction);
    }

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid ProjectId { get; private set; }
    public LocalizedText Name { get; private set; } = null!;
    /// <summary>On the masterplan, like the corners of a building: from 0 to 1. Both empty for a place that is not on the plan.</summary>
    public double? X { get; private set; }
    public double? Y { get; private set; }
    /// <summary>Where the camera looks: degrees clockwise from the top of the plan.</summary>
    public int? Direction { get; private set; }

    public string AuditLabel => Name.En;

    public void Update(LocalizedText name, double? x, double? y, int? direction)
    {
        if (x is null != y is null || x is < 0 or > 1 || y is < 0 or > 1) throw new DomainException("A place needs both sides of its point, within the plan.");
        if (direction is < 0 or > 359) throw new DomainException("A direction is from 0 to 359 degrees.");
        Name = name;
        (X, Y) = (x, y);
        Direction = x is null ? null : direction;
    }
}
