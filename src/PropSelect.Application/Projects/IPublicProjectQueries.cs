namespace PropSelect.Application.Projects;

/// <summary>Reads for anonymous buyers. Every method returns null unless the project is published.</summary>
public interface IPublicProjectQueries
{
    Task<ProjectView?> GetProjectAsync(string slug, CancellationToken ct);
    Task<BuildingView?> GetBuildingAsync(string slug, string buildingCode, CancellationToken ct);
    Task<UnitView?> GetUnitAsync(string slug, string buildingCode, string unitNumber, CancellationToken ct);
}
