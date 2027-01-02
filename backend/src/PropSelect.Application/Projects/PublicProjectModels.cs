using System.Text.Json.Serialization;
using PropSelect.Domain.Common;
using PropSelect.Domain.Inventory;
using PropSelect.Domain.Masterplans;
using PropSelect.Domain.Projects;

namespace PropSelect.Application.Projects;

/// <param name="Broker">The broker whose link this is, if they will see the details of buyers who send a request. Buyers must be told.</param>
public sealed record ProjectView(
    string Slug, LocalizedText Name, LocalizedText Location, string Currency, bool ShowPrices,
    DateTime? InventoryUpdatedAt, MasterplanView? Masterplan, IReadOnlyList<BuildingSummary> Buildings, DeveloperView Developer, string? WhatsApp,
    DescriptionText? Description, IReadOnlyList<PhotoView> Photos, DescriptionText? ZoneWord,
    DateOnly? ProgressAt, bool HasSpots, string? MapUrl, IReadOnlyList<NearbyPlace> Nearby, string? Broker);

/// <summary>Optional text that is either in both languages or missing.</summary>
public sealed record DescriptionText(string En, string Ar)
{
    public static DescriptionText? Of(Project p) => p is { DescriptionEn: { } en, DescriptionAr: { } ar } ? new(en, ar) : null;
    public static DescriptionText? ZoneWordOf(Project p) => p is { ZoneWordEn: { } en, ZoneWordAr: { } ar } ? new(en, ar) : null;
}

/// <param name="Width">Pixels of the small version, so the page can keep room for it.</param>
/// <param name="Kind">Empty only for pictures the developer hasn't labelled yet.</param>
public sealed record PhotoView(
    string SmallUrl, string LargeUrl, int Width, int Height, PhotoKind? Kind, DateOnly? TakenOn, DescriptionText? Note, string? BuildingCode);

/// <summary>Construction photos, the latest first, and the places that pictures are taken from.</summary>
public sealed record ProgressView(IReadOnlyList<PhotoView> Photos, IReadOnlyList<SpotView> Spots);

/// <param name="X">On the masterplan, from 0 to 1, or empty.</param>
/// <param name="Direction">Degrees clockwise from the top of the plan.</param>
/// <param name="Photos">Real ones, the earliest first.</param>
public sealed record SpotView(LocalizedText Name, double? X, double? Y, int? Direction, IReadOnlyList<PhotoView> Photos, IReadOnlyList<PhotoView> Renders);

public sealed record DeliveryView(int Year, int Quarter);

/// <summary>Who receives a buyer's details, and how their pages look.</summary>
public sealed record DeveloperView(string Name, string? PolicyUrl, string? LogoUrl, string? Color);

public sealed record MasterplanView(string ImageUrl, int Width, int Height, IReadOnlyList<ShapeView> Shapes, IReadOnlyList<BorderView> Borders);
/// <summary>A zone's border that the developer adjusted. The page draws the others around the buildings.</summary>
public sealed record BorderView(string Zone, IReadOnlyList<PlanPoint> Points);
public sealed record ShapeView(string BuildingCode, IReadOnlyList<PlanPoint> Points);

public sealed record BuildingSummary(string Code, LocalizedText Name, int TotalUnits, int AvailableUnits, decimal? PriceFrom, string? Zone, DeliveryView? Delivery);

/// <param name="Zone">With the project's own word, such as "Zone 91".</param>
public sealed record BuildingView(
    string Code, LocalizedText Name, LocalizedText? Zone, string Currency, bool ShowPrices,
    IReadOnlyList<int> Floors, IReadOnlyList<UnitSummary> Units, IReadOnlyList<FloorDrawingView> FloorDrawings, IReadOnlyList<PlanTerms> Plans,
    DeliveryView? Delivery, IReadOnlyList<PhotoView> Photos, IReadOnlyList<PhotoView> Progress);

/// <summary>A floor where buyers can pick a unit on a drawing. Statuses are in the units, never here.</summary>
public sealed record FloorDrawingView(int Floor, string ImageUrl, int Width, int Height, IReadOnlyList<UnitShapeView> Shapes);
public sealed record UnitShapeView(string UnitNumber, IReadOnlyList<PlanPoint> Points);

/// <summary>A payment plan to search by. Without <paramref name="OwnPrices"/> it is for the unit's main price.</summary>
public sealed record PlanTerms(decimal DownPaymentPercent, int Years, int InstallmentCount, bool OwnPrices)
{
    public static PlanTerms Of(PaymentPlan p) => new(p.DownPaymentPercent, p.Years, p.InstallmentCount, p.HasOwnPrices);
}

/// <summary>Price is present only for available units in projects that publish prices.</summary>
/// <param name="PlanPrices">One for each of the plans with their own prices, in their order. Empty where the unit isn't offered on it. Left out if there are none.</param>
public sealed record UnitSummary(
    string Number, int? Floor, LocalizedText Type, decimal Area, int Bedrooms, int Bathrooms, UnitStatus Status, decimal? Price,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<decimal?>? PlanPrices = null, Finishing? Finishing = null);

/// <summary>All units of a project. Kept small, because a project can have thousands and phones load them all.</summary>
public sealed record UnitListView(IReadOnlyList<LocalizedText> Types, IReadOnlyList<PlanTerms> Plans, IReadOnlyList<ListedUnit> Units);

/// <param name="Type">Position in <see cref="UnitListView.Types"/>.</param>
/// <param name="Price">As in <see cref="UnitSummary"/>, like the plans' prices.</param>
public sealed record ListedUnit(
    string Building, string Number, int? Floor, int Type, decimal Area, int Bedrooms, int Bathrooms, UnitStatus Status, decimal? Price,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<decimal?>? PlanPrices,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Finishing? Finishing);

public sealed record UnitView(
    UnitSummary Unit, string BuildingCode, LocalizedText BuildingName, LocalizedText? Zone, string Currency, bool ShowPrices,
    string? FloorPlanUrl, IReadOnlyList<Room> Rooms, DateTime UpdatedAt, IReadOnlyList<PaymentOption> PaymentOptions, DeveloperView Developer,
    DeliveryView? Delivery, IReadOnlyList<PhotoView> Photos);

public sealed record PaymentOption(
    decimal DownPaymentPercent, int Years, decimal Price, decimal DownPayment, int InstallmentCount, decimal Installment);

/// <summary>What a shared link shows.</summary>
public sealed record PagePreview(
    string Slug, LocalizedText Name, LocalizedText Location, DescriptionText? Description, string Developer, PhotoView? Cover,
    PreviewBuilding? Building, UnitSummary? Unit);

public sealed record PreviewBuilding(string Code, LocalizedText Name, LocalizedText? Zone);
