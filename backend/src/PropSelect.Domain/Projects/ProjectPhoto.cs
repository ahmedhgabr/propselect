using System.Collections.Frozen;
using PropSelect.Domain.Common;

namespace PropSelect.Domain.Projects;

/// <summary>Real is what a camera saw on a day. Render is how it is planned to look.</summary>
public enum PhotoKind { Real, Render }

/// <summary>What a picture shows and where buyers see it.</summary>
/// <param name="Kind">Empty only for pictures from before they were labelled.</param>
/// <param name="TakenOn">Needed for a real photo, and only for that.</param>
/// <param name="IsProgress">Listed by date under construction progress instead of among the photos. Real photos only.</param>
/// <param name="BuildingId">Shown with this building instead of the project.</param>
/// <param name="UnitTypeId">Shown with units of this type.</param>
/// <param name="SpotId">Also shown at this place.</param>
public sealed record PhotoDetails(
    PhotoKind? Kind, DateOnly? TakenOn, bool IsProgress, Guid? BuildingId, Guid? UnitTypeId, Guid? SpotId, string? NoteEn, string? NoteAr);

/// <summary>A picture on a project's public pages. The project's first one also represents it in link previews.</summary>
public sealed class ProjectPhoto : IAudited
{
    /// <summary>Of the project itself, and of each building and unit type.</summary>
    public const int MaxTogether = 12;
    public const int MaxProgress = 500, MaxNote = 200;
    private static readonly FrozenSet<string> Hidden = new[] { nameof(SortOrder) }.ToFrozenSet();

    private ProjectPhoto() { }

    public ProjectPhoto(Guid tenantId, Guid projectId, Guid smallFileId, Guid largeFileId, int width, int height, int sortOrder, PhotoDetails? details = null)
    {
        if (width <= 0 || height <= 0) throw new DomainException("A photo needs a size.");
        TenantId = tenantId;
        ProjectId = projectId;
        SmallFileId = smallFileId;
        LargeFileId = largeFileId;
        Width = width;
        Height = height;
        SortOrder = sortOrder;
        if (details is not null) Describe(details);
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

    public PhotoKind? Kind { get; private set; }
    public DateOnly? TakenOn { get; private set; }
    public bool IsProgress { get; private set; }
    public Guid? BuildingId { get; private set; }
    public Guid? UnitTypeId { get; private set; }
    public Guid? SpotId { get; private set; }
    /// <summary>A short note for buyers. Either in both languages or empty.</summary>
    public string? NoteEn { get; private set; }
    public string? NoteAr { get; private set; }

    public string AuditLabel => TakenOn is { } day ? day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) : "";
    public IReadOnlySet<string> HiddenFromHistory => Hidden;

    public void MoveTo(int sortOrder) => SortOrder = sortOrder;

    public void Describe(PhotoDetails d)
    {
        if (d.Kind == PhotoKind.Real != d.TakenOn is not null) throw new DomainException("A real photo needs its date, and only that.");
        if (d.IsProgress && d.Kind != PhotoKind.Real) throw new DomainException("Progress is shown with real photos.");
        if (d.UnitTypeId is not null && (d.IsProgress || d.BuildingId is not null)) throw new DomainException("A picture of a unit type is not of a building.");
        (Kind, TakenOn, IsProgress, BuildingId, UnitTypeId, SpotId) = (d.Kind, d.TakenOn, d.IsProgress, d.BuildingId, d.UnitTypeId, d.SpotId);
        if (string.IsNullOrWhiteSpace(d.NoteEn) && string.IsNullOrWhiteSpace(d.NoteAr)) (NoteEn, NoteAr) = (null, null);
        else (NoteEn, NoteAr) = (Guard.Text(d.NoteEn, "English note", MaxNote), Guard.Text(d.NoteAr, "Arabic note", MaxNote));
    }

    /// <summary>The place is gone; the picture stays.</summary>
    public void LeaveSpot() => SpotId = null;
}
