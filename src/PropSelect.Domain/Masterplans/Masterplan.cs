using PropSelect.Domain.Common;

namespace PropSelect.Domain.Masterplans;

/// <summary>
/// One version of a project's drawing. Buyers see the newest published version. A project has at most
/// one draft, and it is always the newest version, so publishing changes a single row.
/// </summary>
public sealed class Masterplan : IAudited
{
    private Masterplan() { }

    public Masterplan(Guid tenantId, Guid projectId, int version, Guid fileId, int width, int height, DateTime nowUtc)
    {
        TenantId = tenantId;
        ProjectId = projectId;
        Version = version;
        SetDrawing(fileId, width, height, nowUtc);
    }

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid ProjectId { get; private set; }
    public int Version { get; private set; }
    public Guid FileId { get; private set; }

    /// <summary>Width and height give the drawing's proportions, not its size in pixels.</summary>
    public int Width { get; private set; }
    public int Height { get; private set; }
    public DateTime UpdatedAt { get; private set; }
    public DateTime? PublishedAt { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public string AuditLabel => Version.ToString(System.Globalization.CultureInfo.InvariantCulture);

    public void SetDrawing(Guid fileId, int width, int height, DateTime nowUtc)
    {
        if (width <= 0 || height <= 0) throw new DomainException("Masterplan size must be positive.");
        Touch(nowUtc);
        (FileId, Width, Height) = (fileId, width, height);
    }

    /// <summary>Records an edit to the shapes, so a second editor is noticed.</summary>
    public void Touch(DateTime nowUtc)
    {
        if (PublishedAt is not null) throw new DomainException("A published masterplan cannot change.");
        UpdatedAt = nowUtc;
    }

    public void Publish(DateTime nowUtc)
    {
        Touch(nowUtc);
        PublishedAt = nowUtc;
    }
}
