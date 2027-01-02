using PropSelect.Application.Masterplans;
namespace PropSelect.Application.Projects;

/// <summary>Reads for anonymous buyers. Every method returns null unless the project is published.</summary>
/// <summary>The key of a private preview link that came with this request, if any.</summary>
public sealed class PreviewPass
{
    public string? Key { get; set; }
}

public interface IPublicProjectQueries
{
    /// <summary>Websites that may show this project inside their pages.</summary>
    Task<IReadOnlyList<string>> GetAllowedSitesAsync(string slug, CancellationToken ct);

    /// <param name="via">The code of the named link the buyer came through, if any. It decides who answers on WhatsApp.</param>
    Task<ProjectView?> GetProjectAsync(string slug, string? via, CancellationToken ct);

    /// <summary>Adds one to the link's count, if it exists.</summary>
    Task CountPressAsync(string slug, string via, CancellationToken ct);
    /// <summary>Null as well when the building or unit does not exist or is not public.</summary>
    Task<PagePreview?> GetPreviewAsync(string slug, string? buildingCode, string? unitNumber, CancellationToken ct);
    Task<DrawingFile?> GetMasterplanFileAsync(string slug, Guid fileId, CancellationToken ct);
    Task<DrawingFile?> GetFloorPlanFileAsync(string slug, Guid fileId, CancellationToken ct);
    Task<DrawingFile?> GetPhotoFileAsync(string slug, Guid fileId, CancellationToken ct);
    Task<DrawingFile?> GetLogoFileAsync(string slug, Guid fileId, CancellationToken ct);
    Task<BuildingView?> GetBuildingAsync(string slug, string buildingCode, CancellationToken ct);
    /// <summary>Every unit buyers can see, in all buildings, so the page can search them.</summary>
    Task<ProgressView?> GetProgressAsync(string slug, CancellationToken ct);
    Task<UnitListView?> GetUnitsAsync(string slug, CancellationToken ct);
    Task<UnitView?> GetUnitAsync(string slug, string buildingCode, string unitNumber, CancellationToken ct);
}
