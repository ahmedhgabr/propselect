using PropSelect.Domain.Common;

namespace PropSelect.Domain.Buildings;

/// <summary>Anything a buyer can select on the masterplan: an apartment building or a single villa.</summary>
public sealed class Building : IAudited
{
    public const int MaxZone = 30;

    private Building() { }

    public Building(Guid tenantId, Guid projectId, string code, LocalizedText name, int sortOrder)
    {
        TenantId = tenantId;
        ProjectId = projectId;
        Update(code, name, sortOrder);
    }

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid ProjectId { get; private set; }
    public string Code { get; private set; } = null!;
    public LocalizedText Name { get; private set; } = null!;
    public int SortOrder { get; private set; }
    /// <summary>The part of the project it stands in, such as "91". Buildings with the same name here form a zone.</summary>
    public string? Zone { get; private set; }

    /// <summary>The quarter in which buyers are meant to get their homes. Both or neither.</summary>
    public int? DeliveryYear { get; private set; }
    public int? DeliveryQuarter { get; private set; }

    public string AuditLabel => Code;

    public void Update(string code, LocalizedText name, int sortOrder)
    {
        Code = Guard.Code(code, "Code");
        Name = name;
        SortOrder = sortOrder;
    }

    public void SetDelivery(int? year, int? quarter)
    {
        if (year is null != quarter is null || year is < 2000 or > 2100 || quarter is < 1 or > 4) throw new DomainException("Delivery needs a year and a quarter.");
        (DeliveryYear, DeliveryQuarter) = (year, quarter);
    }

    public void SetZone(string? zone) => Zone = string.IsNullOrWhiteSpace(zone) ? null : Guard.Text(zone, "Zone", MaxZone);
}
