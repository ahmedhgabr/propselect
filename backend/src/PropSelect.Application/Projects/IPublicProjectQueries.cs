using PropSelect.Application.Masterplans;
namespace PropSelect.Application.Projects;

/// <summary>Reads for anonymous buyers. Every method returns null unless the project is published.</summary>
public interface IPublicProjectQueries
{
    Task<ProjectView?> GetProjectAsync(string slug, CancellationToken ct);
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
