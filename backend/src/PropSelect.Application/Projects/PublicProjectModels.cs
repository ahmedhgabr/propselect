using PropSelect.Domain.Common;
using PropSelect.Domain.Inventory;
using PropSelect.Domain.Masterplans;
using PropSelect.Domain.Projects;

namespace PropSelect.Application.Projects;

public sealed record ProjectView(
    string Slug, LocalizedText Name, LocalizedText Location, string Currency, bool ShowPrices,
    DateTime? InventoryUpdatedAt, MasterplanView? Masterplan, IReadOnlyList<BuildingSummary> Buildings, DeveloperView Developer, string? WhatsApp,
    DescriptionText? Description, IReadOnlyList<PhotoView> Photos);

public sealed record DescriptionText(string En, string Ar)
{
    public static DescriptionText? Of(Project p) => p is { DescriptionEn: { } en, DescriptionAr: { } ar } ? new(en, ar) : null;
}

/// <param name="Width">Pixels of the small version, so the page can keep room for it.</param>
public sealed record PhotoView(string SmallUrl, string LargeUrl, int Width, int Height);

/// <summary>Who receives a buyer's details, and how their pages look.</summary>
public sealed record DeveloperView(string Name, string? PolicyUrl, string? LogoUrl, string? Color);

public sealed record MasterplanView(string ImageUrl, int Width, int Height, IReadOnlyList<ShapeView> Shapes);
public sealed record ShapeView(string BuildingCode, IReadOnlyList<PlanPoint> Points);

public sealed record BuildingSummary(string Code, LocalizedText Name, int TotalUnits, int AvailableUnits, decimal? PriceFrom);

public sealed record BuildingView(
    string Code, LocalizedText Name, string Currency, bool ShowPrices,
    IReadOnlyList<int> Floors, IReadOnlyList<UnitSummary> Units);

/// <summary>Price is present only for available units in projects that publish prices.</summary>
public sealed record UnitSummary(
    string Number, int? Floor, LocalizedText Type, decimal Area, int Bedrooms, int Bathrooms, UnitStatus Status, decimal? Price);

public sealed record UnitView(
    UnitSummary Unit, string BuildingCode, LocalizedText BuildingName, string Currency, bool ShowPrices,
    string? FloorPlanUrl, DateTime UpdatedAt, IReadOnlyList<PaymentOption> PaymentOptions, DeveloperView Developer);

public sealed record PaymentOption(
    decimal DownPaymentPercent, int Years, decimal DownPayment, int InstallmentCount, decimal Installment);

/// <summary>What a shared link shows.</summary>
public sealed record PagePreview(
    string Slug, LocalizedText Name, LocalizedText Location, DescriptionText? Description, string Developer, PhotoView? Cover,
    PreviewBuilding? Building, UnitSummary? Unit);

public sealed record PreviewBuilding(string Code, LocalizedText Name);
