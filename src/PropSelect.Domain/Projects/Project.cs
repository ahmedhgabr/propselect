using PropSelect.Domain.Common;
using PropSelect.Domain.Inquiries;

namespace PropSelect.Domain.Projects;

public enum ProjectStatus { Draft, Published, Archived }

public sealed class Project : IAudited
{
    public const int MaxDescription = 1000;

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
    public ProjectStatus Status { get; private set; } = ProjectStatus.Draft;
    public byte[] RowVersion { get; private set; } = [];

    public string AuditLabel => Code;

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

    public void Publish() => Status = ProjectStatus.Published;
    public void Unpublish() => Status = ProjectStatus.Draft;
}
