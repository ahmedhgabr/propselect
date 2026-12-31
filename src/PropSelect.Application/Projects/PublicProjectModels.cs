using PropSelect.Domain.Common;
using PropSelect.Domain.Inventory;
using PropSelect.Domain.Masterplans;

namespace PropSelect.Application.Projects;

public sealed record ProjectView(
    string Slug, LocalizedText Name, LocalizedText Location, string Currency, bool ShowPrices,
    DateTime? InventoryUpdatedAt, MasterplanView? Masterplan, IReadOnlyList<BuildingSummary> Buildings, DeveloperView Developer, string? WhatsApp);

/// <summary>Who receives a buyer's details.</summary>
public sealed record DeveloperView(string Name, string? PolicyUrl);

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
