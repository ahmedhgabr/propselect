using PropSelect.Domain.Common;

namespace PropSelect.Domain.Inventory;

/// <summary>A room of a unit type. Length and width are optional, and the area need not be their product: rooms are not always rectangles.</summary>
public sealed record Room
{
    public const int MaxName = 60;
    public const decimal MaxArea = 10_000, MaxSide = 200;

    public Room(string nameEn, string nameAr, decimal area, decimal? length, decimal? width)
    {
        NameEn = Guard.Text(nameEn, "English room name", MaxName);
        NameAr = Guard.Text(nameAr, "Arabic room name", MaxName);
        if (!ValidArea(area)) throw new DomainException("Room area is out of range.");
        if (!ValidSide(length) || !ValidSide(width) || length is null != width is null) throw new DomainException("A room needs both length and width, or neither.");
        (Area, Length, Width) = (area, length, width);
    }

    public string NameEn { get; }
    public string NameAr { get; }
    public decimal Area { get; }
    public decimal? Length { get; }
    public decimal? Width { get; }

    public static bool ValidArea(decimal? area) => area is > 0 and <= MaxArea;
    public static bool ValidSide(decimal? side) => side is null or > 0 and <= MaxSide;
}
