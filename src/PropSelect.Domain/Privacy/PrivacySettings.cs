using PropSelect.Domain.Common;

namespace PropSelect.Domain.Privacy;

/// <summary>What a workspace promises buyers about their details. Without a record, nothing is deleted automatically.</summary>
public sealed class PrivacySettings : IAudited
{
    public static readonly IReadOnlyList<int> AllowedMonths = [3, 6, 12, 24, 36];

    private PrivacySettings() { }

    public PrivacySettings(Guid tenantId) => TenantId = tenantId;

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    /// <summary>The developer's own privacy policy, linked under the inquiry form.</summary>
    public string? PolicyUrl { get; private set; }
    /// <summary>Older inquiries are deleted. Empty keeps them until someone deletes them.</summary>
    public int? KeepInquiriesMonths { get; private set; }

    public string AuditLabel => "";

    public void Change(string? policyUrl, int? keepInquiriesMonths)
    {
        if (keepInquiriesMonths is { } months && !AllowedMonths.Contains(months)) throw new DomainException("Unknown period.");
        PolicyUrl = policyUrl is null ? null : Guard.Text(policyUrl, "Policy address", 300);
        KeepInquiriesMonths = keepInquiriesMonths;
    }
}
