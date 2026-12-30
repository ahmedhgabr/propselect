namespace PropSelect.Application.Inventory;

/// <summary>Limits shared by the unit form and the Excel import.</summary>
internal static class UnitRules
{
    public static bool ValidArea(decimal? area) => area is >= 0.01m and <= 100_000;
    public static bool ValidRooms(int? rooms) => rooms is >= 0 and <= 50;
    public static bool ValidPrice(decimal? price) => price is null or >= 0.01m and <= 1_000_000_000_000m;
}
