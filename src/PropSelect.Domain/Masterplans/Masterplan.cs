using PropSelect.Domain.Common;

namespace PropSelect.Domain.Masterplans;

/// <summary>One version of a project's background drawing.</summary>
public sealed class Masterplan : ITenantOwned
{
    private Masterplan() { }

    public Masterplan(Guid tenantId, Guid projectId, int version, string imageUrl, int width, int height, bool isCurrent)
    {
        if (width <= 0 || height <= 0) throw new DomainException("Masterplan size must be positive.");
        TenantId = tenantId;
        ProjectId = projectId;
        Version = version;
        ImageUrl = Guard.Text(imageUrl, "Image", 500);
        Width = width;
        Height = height;
        IsCurrent = isCurrent;
    }

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid ProjectId { get; private set; }
    public int Version { get; private set; }
    public string ImageUrl { get; private set; } = null!;
    public int Width { get; private set; }
    public int Height { get; private set; }
    public bool IsCurrent { get; private set; }
}
