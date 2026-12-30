using PropSelect.Domain.Common;

namespace PropSelect.Domain.Projects;

public enum ProjectStatus { Draft, Published, Archived }

public sealed class Project : IAudited
{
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

    public void Publish() => Status = ProjectStatus.Published;
    public void Unpublish() => Status = ProjectStatus.Draft;
}
