using System.Collections.Frozen;
using PropSelect.Domain.Common;

namespace PropSelect.Domain.Projects;

/// <summary>A photo on the project's public page. The first one also represents the project in link previews.</summary>
public sealed class ProjectPhoto : IAudited
{
    public const int MaxPerProject = 12;
    private static readonly FrozenSet<string> Hidden = new[] { nameof(SortOrder) }.ToFrozenSet();

    private ProjectPhoto() { }

    public ProjectPhoto(Guid tenantId, Guid projectId, Guid smallFileId, Guid largeFileId, int width, int height, int sortOrder)
    {
        if (width <= 0 || height <= 0) throw new DomainException("A photo needs a size.");
        TenantId = tenantId;
        ProjectId = projectId;
        SmallFileId = smallFileId;
        LargeFileId = largeFileId;
        Width = width;
        Height = height;
        SortOrder = sortOrder;
    }

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid ProjectId { get; private set; }
    /// <summary>A JPEG small enough for messaging apps to show.</summary>
    public Guid SmallFileId { get; private set; }
    public Guid LargeFileId { get; private set; }
    /// <summary>Size of the small file in pixels.</summary>
    public int Width { get; private set; }
    public int Height { get; private set; }
    public int SortOrder { get; private set; }

    public string AuditLabel => "";
    public IReadOnlySet<string> HiddenFromHistory => Hidden;

    public void MoveTo(int sortOrder) => SortOrder = sortOrder;
}
