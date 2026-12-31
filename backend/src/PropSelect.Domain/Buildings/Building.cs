using PropSelect.Domain.Common;

namespace PropSelect.Domain.Buildings;

/// <summary>Anything a buyer can select on the masterplan: an apartment building or a single villa.</summary>
public sealed class Building : IAudited
{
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

    public string AuditLabel => Code;

    public void Update(string code, LocalizedText name, int sortOrder)
    {
        Code = Guard.Code(code, "Code");
        Name = name;
        SortOrder = sortOrder;
    }
}
