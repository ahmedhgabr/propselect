using System.Collections.Frozen;
using PropSelect.Domain.Common;

namespace PropSelect.Domain.Projects;

/// <summary>What one unit costs on a payment plan that has its own price list. Without one, the unit isn't offered on that plan.</summary>
public sealed class PaymentPlanPrice : IAudited
{
    private static readonly FrozenSet<string> Hidden = new[] { nameof(AuditLabel) }.ToFrozenSet();

    private PaymentPlanPrice() { }

    public PaymentPlanPrice(Guid tenantId, Guid projectId, Guid paymentPlanId, Guid unitId, decimal price)
    {
        TenantId = tenantId;
        ProjectId = projectId;
        PaymentPlanId = paymentPlanId;
        UnitId = unitId;
        Change(price);
    }

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    /// <summary>Of both the plan and the unit, so the database can refuse another project's plan.</summary>
    public Guid ProjectId { get; private set; }
    public Guid PaymentPlanId { get; private set; }
    public Guid UnitId { get; private set; }
    public decimal Price { get; private set; }

    /// <summary>Not stored: set by whoever changes the price, because the record holds only the IDs.</summary>
    public string AuditLabel { get; set; } = "";
    public IReadOnlySet<string> HiddenFromHistory => Hidden;

    public void Change(decimal price)
    {
        if (price <= 0) throw new DomainException("Price must be positive.");
        Price = price;
    }
}
