using PropSelect.Domain.Common;

namespace PropSelect.Domain.Inquiries;

/// <summary>A unit from the buyer's own list, sent along with a request about the whole project.</summary>
public sealed class InquiryUnit : ITenantOwned
{
    /// <summary>As many as a buyer can keep.</summary>
    public const int Most = 20;

    private InquiryUnit() { }

    internal InquiryUnit(Inquiry inquiry, Guid unitId) => (TenantId, ProjectId, InquiryId, UnitId) = (inquiry.TenantId, inquiry.ProjectId, inquiry.Id, unitId);

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    /// <summary>Of both the request and the unit, so the database can refuse another project's unit.</summary>
    public Guid ProjectId { get; private set; }
    public Guid InquiryId { get; private set; }
    public Guid UnitId { get; private set; }
}
