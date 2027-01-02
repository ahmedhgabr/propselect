using Microsoft.EntityFrameworkCore;
using PropSelect.Application.Common;
using PropSelect.Domain.Inventory;
using PropSelect.Domain.Projects;

namespace PropSelect.Application.Inventory;

/// <summary>A payment plan with its own price list.</summary>
public sealed record PricedPlan(Guid Id, decimal DownPaymentPercent, int Years);

/// <param name="Price">Empty takes the unit off the plan.</param>
public sealed record PlanPriceInput(Guid PlanId, decimal? Price);

internal static class PlanPrices
{
    public static Task<List<PaymentPlan>> PricedPlansAsync(this IAppDb db, Guid projectId, CancellationToken ct) =>
        db.PaymentPlans.AsNoTracking().Where(p => p.ProjectId == projectId && p.HasOwnPrices).OrderBy(p => p.SortOrder).ToListAsync(ct);

    public static Check PlanPriceFields(this Check check, IEnumerable<PlanPriceInput>? prices)
    {
        foreach (var x in prices ?? []) check.That($"plan.{x.PlanId}", UnitRules.ValidPrice(x.Price));
        return check;
    }

    /// <summary>Changes only the plans that are named. The unit must be known to the database context already.</summary>
    public static async Task ChangePlanPricesAsync(this IAppDb db, Unit unit, IReadOnlyList<PlanPriceInput>? prices, CancellationToken ct)
    {
        if (prices is null or []) return;
        var plans = (await db.PricedPlansAsync(unit.ProjectId, ct)).ToDictionary(p => p.Id);
        // The plan was deleted while the form was open, or is not of this project.
        if (prices.Any(p => !plans.ContainsKey(p.PlanId)) || prices.DistinctBy(p => p.PlanId).Count() != prices.Count) throw new ConflictException("changed");
        var current = await db.PaymentPlanPrices.Where(p => p.UnitId == unit.Id).ToDictionaryAsync(p => p.PaymentPlanId, ct);
        foreach (var x in prices) db.SetPlanPrice(unit, plans[x.PlanId], current.GetValueOrDefault(x.PlanId), x.Price);
    }

    public static void SetPlanPrice(this IAppDb db, Unit unit, PaymentPlan plan, PaymentPlanPrice? current, decimal? price)
    {
        var label = $"{unit.Number}, {plan.AuditLabel}";
        if (current is not null) current.AuditLabel = label;
        if (price is null)
        {
            if (current is not null) db.PaymentPlanPrices.Remove(current);
        }
        else if (current is null) db.PaymentPlanPrices.Add(new(unit.TenantId, unit.ProjectId, plan.Id, unit.Id, price.Value) { AuditLabel = label });
        else current.Change(price.Value);
    }
}
