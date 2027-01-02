using PropSelect.Domain.Common;

namespace PropSelect.Domain.Projects;

public sealed record PaymentQuote(decimal DownPayment, int InstallmentCount, decimal Installment, decimal FinalInstallment);

/// <summary>A down payment followed by equal quarterly instalments, without interest.</summary>
public sealed class PaymentPlan : IAudited
{
    private const int InstallmentsPerYear = 4;

    private PaymentPlan() { }

    public PaymentPlan(Guid tenantId, Guid projectId, decimal downPaymentPercent, int years, int sortOrder, bool hasOwnPrices = false)
    {
        if (downPaymentPercent is < 0 or >= 100) throw new DomainException("Down payment must be from 0 to below 100 percent.");
        if (years is < 1 or > 30) throw new DomainException("Duration must be from 1 to 30 years.");
        TenantId = tenantId;
        ProjectId = projectId;
        DownPaymentPercent = downPaymentPercent;
        Years = years;
        SortOrder = sortOrder;
        HasOwnPrices = hasOwnPrices;
    }

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid ProjectId { get; private set; }
    public decimal DownPaymentPercent { get; private set; }
    public int Years { get; private set; }
    public int SortOrder { get; private set; }
    /// <summary>With its own price list (<see cref="PaymentPlanPrice"/>) or, without one, for the units' main prices.</summary>
    public bool HasOwnPrices { get; private set; }

    public int InstallmentCount => Years * InstallmentsPerYear;

    public string AuditLabel => $"{DownPaymentPercent:0.##}% / {Years}";

    /// <summary>The final instalment absorbs rounding, so the parts always add up to the price.</summary>
    public PaymentQuote Quote(decimal price)
    {
        if (price <= 0) throw new DomainException("Price must be positive.");
        var down = Math.Round(price * DownPaymentPercent / 100, 2, MidpointRounding.AwayFromZero);
        var count = InstallmentCount;
        var installment = Math.Round((price - down) / count, 2, MidpointRounding.AwayFromZero);
        return new PaymentQuote(down, count, installment, price - down - installment * (count - 1));
    }
}
