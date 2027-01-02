using PropSelect.Domain.Common;

namespace PropSelect.Domain.Projects;

/// <summary>A place buyers know, and how long it takes to drive there from the project, as the developer says.</summary>
public sealed record NearbyPlace
{
    public const int MaxName = 60, MaxMinutes = 600;

    public NearbyPlace(string nameEn, string nameAr, int minutes)
    {
        NameEn = Guard.Text(nameEn, "English place name", MaxName);
        NameAr = Guard.Text(nameAr, "Arabic place name", MaxName);
        Minutes = ValidMinutes(minutes) ? minutes : throw new DomainException("Travel time is out of range.");
    }

    public string NameEn { get; }
    public string NameAr { get; }
    public int Minutes { get; }

    public static bool ValidMinutes(int? minutes) => minutes is >= 1 and <= MaxMinutes;
}
