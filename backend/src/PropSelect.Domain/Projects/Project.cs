using PropSelect.Domain.Common;
using PropSelect.Domain.Inquiries;

namespace PropSelect.Domain.Projects;

public enum ProjectStatus { Draft, Published, Archived }

public sealed class Project : IAudited
{
    public const int MaxDescription = 1000, MaxZoneWord = 30, MaxMapUrl = 500, MaxPlaces = 15, MaxSites = 10, MaxDomain = 253;

    private Project() { }

    public Project(Guid tenantId, string code, string slug, LocalizedText name, LocalizedText location, string currencyCode, bool showPrices)
    {
        TenantId = tenantId;
        Update(code, slug, name, location, currencyCode, showPrices);
    }

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public string Code { get; private set; } = null!;
    /// <summary>Public address of the project; unique across all tenants.</summary>
    public string Slug { get; private set; } = null!;
    public LocalizedText Name { get; private set; } = null!;
    public LocalizedText Location { get; private set; } = null!;
    public string CurrencyCode { get; private set; } = null!;
    public bool ShowPrices { get; private set; }
    /// <summary>The sales team's number in international form. Buyers see it. Empty hides the WhatsApp button.</summary>
    public string? WhatsApp { get; private set; }
    /// <summary>A few sentences for buyers. Either in both languages or empty.</summary>
    public string? DescriptionEn { get; private set; }
    public string? DescriptionAr { get; private set; }
    /// <summary>What this project calls its zones: Zone, Group, Phase... Either in both languages or empty, which hides zones.</summary>
    public string? ZoneWordEn { get; private set; }
    public string? ZoneWordAr { get; private set; }
    /// <summary>Where the project is on an online map, over https.</summary>
    public string? MapUrl { get; private set; }
    public IReadOnlyList<NearbyPlace> Nearby { get; private set; } = [];
    /// <summary>How the developer's own unit lists name their columns.</summary>
    public IReadOnlyList<SheetHeading> SheetHeadings { get; private set; } = [];
    /// <summary>Websites that may show the project inside their own pages, each as https://host.</summary>
    public IReadOnlyList<string> AllowedSites { get; private set; } = [];
    /// <summary>The developer's own web address for this project, such as homes.company.com.</summary>
    public string? Domain { get; private set; }
    /// <summary>When the address was seen to lead here. Until then it does nothing, so nobody can block an address that isn't theirs.</summary>
    public DateTime? DomainCheckedAt { get; private set; }
    /// <summary>The secret in the private preview link. Empty when there is none.</summary>
    public string? PreviewKey { get; private set; }
    public DateTime? PreviewOpenedAt { get; private set; }
    public ProjectStatus Status { get; private set; } = ProjectStatus.Draft;
    public byte[] RowVersion { get; private set; } = [];

    public string AuditLabel => Code;
    public IReadOnlySet<string> HiddenFromHistory => Hidden;
    private static readonly HashSet<string> Hidden = [nameof(SheetHeadings), nameof(PreviewKey)];

    public void Update(string code, string slug, LocalizedText name, LocalizedText location, string currencyCode, bool showPrices)
    {
        Code = Guard.Code(code, "Code");
        Slug = Guard.Code(slug, "Slug").ToLowerInvariant();
        Name = name;
        Location = location;
        CurrencyCode = Guard.Text(currencyCode, "Currency", 3).ToUpperInvariant();
        ShowPrices = showPrices;
    }

    /// <summary>Empty removes the number.</summary>
    public void SetWhatsApp(string? number)
    {
        if (string.IsNullOrWhiteSpace(number)) WhatsApp = null;
        else WhatsApp = PhoneNumber.TryNormalize(number, out var normalized) ? normalized : throw new DomainException("Invalid WhatsApp number.");
    }

    public void Describe(string? en, string? ar)
    {
        if (string.IsNullOrWhiteSpace(en) && string.IsNullOrWhiteSpace(ar)) (DescriptionEn, DescriptionAr) = (null, null);
        else (DescriptionEn, DescriptionAr) = (Guard.Text(en, "English description", MaxDescription), Guard.Text(ar, "Arabic description", MaxDescription));
    }

    public void NameZones(string? en, string? ar)
    {
        if (string.IsNullOrWhiteSpace(en) && string.IsNullOrWhiteSpace(ar)) (ZoneWordEn, ZoneWordAr) = (null, null);
        else (ZoneWordEn, ZoneWordAr) = (Guard.Text(en, "English zone word", MaxZoneWord), Guard.Text(ar, "Arabic zone word", MaxZoneWord));
    }

    public void Locate(string? mapUrl, IReadOnlyList<NearbyPlace> nearby)
    {
        if (nearby.Count > MaxPlaces) throw new DomainException("Too many places.");
        MapUrl = string.IsNullOrWhiteSpace(mapUrl) ? null : Guard.Text(mapUrl, "Map address", MaxMapUrl);
        Nearby = [.. nearby];
    }

    public void AllowSites(IReadOnlyList<string> sites)
    {
        if (sites.Count > MaxSites) throw new DomainException("Too many websites.");
        AllowedSites = [.. sites];
    }

    public void SetDomain(string? domain)
    {
        if (domain == Domain) return;
        (Domain, DomainCheckedAt) = (domain is null ? null : Guard.Text(domain, "Web address", MaxDomain).ToLowerInvariant(), null);
    }

    public void ConfirmDomain(DateTime? now) => DomainCheckedAt = Domain is null ? null : now;

    /// <summary>A new key ends the earlier link. No key ends the preview.</summary>
    public void OpenPreview(string? key, DateTime now) => (PreviewKey, PreviewOpenedAt) = (key, key is null ? null : now);

    public void MatchHeadings(IReadOnlyList<SheetHeading> headings) => SheetHeadings = [.. headings];

    /// <summary>"Zone 91", as part of an address. Nothing if the project or the building has no zones.</summary>
    public LocalizedText? ZoneName(string? zone) => ZoneName(ZoneWordEn, ZoneWordAr, zone);

    public static LocalizedText? ZoneName(string? wordEn, string? wordAr, string? zone) =>
        wordEn is null || wordAr is null || zone is null ? null : new($"{wordEn} {zone}", $"{wordAr} {zone}");

    public void Publish() => Status = ProjectStatus.Published;
    public void Unpublish() => Status = ProjectStatus.Draft;
}
