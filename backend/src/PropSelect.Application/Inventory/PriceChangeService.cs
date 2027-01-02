using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PropSelect.Application.Common;
using PropSelect.Domain.Common;
using PropSelect.Domain.Identity;
using PropSelect.Domain.Inventory;
using PropSelect.Domain.Projects;

namespace PropSelect.Application.Inventory;

/// <summary>Empty lists mean all of them. Give a percentage or an amount, below zero to lower prices.</summary>
/// <param name="StartsOn">Empty or today changes the prices at once.</param>
/// <param name="Token">From the preview, to change exactly what it showed.</param>
public sealed record PriceChangeInput(
    IReadOnlyList<Guid>? Buildings, IReadOnlyList<Guid>? Types, IReadOnlyList<int>? Floors, bool MainPrice, IReadOnlyList<Guid>? Plans,
    decimal? Percent, decimal? Amount, DateOnly? StartsOn, string? Token);

public sealed record NewPrice(Guid UnitId, string BuildingCode, string Number, Guid? PlanId, decimal From, decimal To);

/// <param name="TooLow">Prices that would fall to zero or below. They have to be zero before anything is saved.</param>
public sealed record PricePreview(string Token, IReadOnlyList<NewPrice> Prices, int TooLow);

public sealed record PriceChangeItem(
    Guid Id, IReadOnlyList<LocalizedText> Buildings, IReadOnlyList<LocalizedText> Types, IReadOnlyList<int> Floors, bool MainPrice, IReadOnlyList<Guid> Plans,
    decimal? Percent, decimal? Amount, DateOnly StartsOn, string By, DateTime? DoneAt, int? Changed, string? Problem);

public sealed class PriceChangeService(IAppDb db, ITenantContext context, IUserDirectory users, TimeProvider clock)
{
    private const int MostDaysAhead = 366, ShownDone = 10;

    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task<PricePreview> PreviewAsync(Guid projectId, PriceChangeInput input, CancellationToken ct)
    {
        context.Demand(Permission.ChangeOffers);
        return (await PlanAsync(projectId, await CheckAsync(projectId, input, ct), input.Percent, input.Amount, ct)).Preview;
    }

    /// <summary>Changes the prices now, or keeps the change for its day.</summary>
    public async Task ApplyAsync(Guid projectId, PriceChangeInput input, CancellationToken ct)
    {
        var tenantId = context.Demand(Permission.ChangeOffers);
        var scope = await CheckAsync(projectId, input, ct);
        var today = clock.Today();
        var (preview, apply) = await PlanAsync(projectId, scope, input.Percent, input.Amount, ct);
        if (input.Token != preview.Token) throw new ConflictException("previewOutdated");
        if (preview.TooLow > 0) throw new InvalidInputException("percent", "priceTooLow");
        if (preview.Prices.Count == 0) throw new ConflictException("noPrices");
        var change = new PriceChange(tenantId, projectId, scope, input.Percent, input.Amount, input.StartsOn ?? today, context.UserId!.Value, Now) { AuditLabel = Label(input.Percent, input.Amount) };
        if (change.StartsOn <= today) Do(change, apply, preview.Prices.Count);
        db.PriceChanges.Add(change);
        try
        {
            await db.SaveAsync(ct);
        }
        catch (ConflictException)
        {
            throw new ConflictException("previewOutdated"); // Someone changed one of the units in this moment.
        }
    }

    /// <summary>Planned changes first, then the last ones that were made.</summary>
    public async Task<IReadOnlyList<PriceChangeItem>> ListAsync(Guid projectId, CancellationToken ct)
    {
        context.Demand(Permission.ChangeOffers);
        if (!await db.Projects.AnyAsync(p => p.Id == projectId, ct)) throw new NotFoundException();
        var mine = db.PriceChanges.AsNoTracking().Where(c => c.ProjectId == projectId);
        List<PriceChange> all = [.. await mine.Where(c => c.DoneAt == null).OrderBy(c => c.StartsOn).ThenBy(c => c.CreatedAt).ToListAsync(ct),
            .. await mine.Where(c => c.DoneAt != null).OrderByDescending(c => c.DoneAt).Take(ShownDone).ToListAsync(ct)];
        var buildings = await db.Buildings.AsNoTracking().Where(b => b.ProjectId == projectId).ToDictionaryAsync(b => b.Id, b => b.Name, ct);
        var types = await db.UnitTypes.AsNoTracking().Where(t => t.ProjectId == projectId).ToDictionaryAsync(t => t.Id, t => t.Name, ct);
        var names = await users.FindAsync([.. all.Select(c => c.CreatedBy).Distinct()], ct);
        return [.. all.Select(c => new PriceChangeItem(c.Id, Names(c.Scope.Buildings, buildings), Names(c.Scope.Types, types), c.Scope.Floors, c.Scope.MainPrice, c.Scope.Plans,
            c.Percent, c.Amount, c.StartsOn, names[c.CreatedBy].FullName, c.DoneAt, c.Changed, c.Problem))];

        static IReadOnlyList<LocalizedText> Names(IReadOnlyList<Guid> ids, Dictionary<Guid, LocalizedText> names) => [.. ids.Select(names.GetValueOrDefault).OfType<LocalizedText>()];
    }

    public async Task CancelAsync(Guid id, CancellationToken ct)
    {
        context.Demand(Permission.ChangeOffers);
        var change = await db.PriceChanges.SingleOrDefaultAsync(c => c.Id == id, ct) ?? throw new NotFoundException();
        if (change.DoneAt is not null) throw new ConflictException("changed");
        change.AuditLabel = Label(change.Percent, change.Amount);
        db.PriceChanges.Remove(change);
        await db.SaveAsync(ct);
    }

    /// <summary>Makes a planned change whose day has come.</summary>
    public async Task CarryOutAsync(Guid id, CancellationToken ct)
    {
        context.Demand(Permission.ChangeOffers);
        var change = await db.PriceChanges.SingleAsync(c => c.Id == id, ct);
        if (change.DoneAt is not null || change.StartsOn > clock.Today()) return;
        change.AuditLabel = Label(change.Percent, change.Amount);
        try
        {
            var (preview, apply) = await PlanAsync(change.ProjectId, change.Scope, change.Percent, change.Amount, ct);
            if (preview.TooLow > 0) change.Finish(0, "priceTooLow", Now);
            else Do(change, apply, preview.Prices.Count);
        }
        catch (ConflictException e)
        {
            change.Finish(0, e.Code, Now); // Odoo was put in charge of the prices meanwhile.
        }
        await db.SaveAsync(ct);
    }

    private void Do(PriceChange change, IReadOnlyList<Action<DateTime>> apply, int count)
    {
        foreach (var x in apply) x(Now);
        change.Finish(count, null, Now);
        db.AddHistoryNote("PriceChange", change.ProjectId, change.AuditLabel, new() { ["Changed"] = [null, count.ToString(CultureInfo.InvariantCulture)] });
    }

    private async Task<PriceScope> CheckAsync(Guid projectId, PriceChangeInput input, CancellationToken ct)
    {
        if (!await db.Projects.AnyAsync(p => p.Id == projectId, ct)) throw new NotFoundException();
        var (buildings, types, floors, plans) = (Distinct(input.Buildings), Distinct(input.Types), Distinct(input.Floors), Distinct(input.Plans));
        var today = clock.Today();
        new Check()
            .That("buildings", await db.Buildings.CountAsync(b => b.ProjectId == projectId && buildings.Contains(b.Id), ct) == buildings.Count)
            .That("types", await db.UnitTypes.CountAsync(t => t.ProjectId == projectId && types.Contains(t.Id), ct) == types.Count)
            .That("plans", await db.PaymentPlans.CountAsync(p => p.ProjectId == projectId && p.HasOwnPrices && plans.Contains(p.Id), ct) == plans.Count)
            .That("mainPrice", input.MainPrice || plans.Count > 0, "required")
            .That("percent", input.Percent is null != input.Amount is null, "required")
            .That("percent", input.Percent is null or (> -100 and <= 1000 and not 0) && input.Amount is null or (>= -1_000_000_000 and <= 1_000_000_000 and not 0))
            .That("percent", decimal.Round(input.Percent ?? 0, 2) == (input.Percent ?? 0) && decimal.Round(input.Amount ?? 0, 2) == (input.Amount ?? 0))
            .That("startsOn", input.StartsOn is null || input.StartsOn >= today && input.StartsOn <= today.AddDays(MostDaysAhead))
            .Throw();
        return new(buildings, types, floors, input.MainPrice, plans);

        static List<T> Distinct<T>(IReadOnlyList<T>? items) => [.. (items ?? []).Distinct()];
    }

    /// <summary>Only units that can still be sold. A reserved or sold unit keeps the price it was agreed at.</summary>
    private async Task<(PricePreview Preview, IReadOnlyList<Action<DateTime>> Apply)> PlanAsync(Guid projectId, PriceScope scope, decimal? percent, decimal? amount, CancellationToken ct)
    {
        (await db.ManagedFieldsAsync(projectId, ct)).Refuse(price: scope.MainPrice, plans: scope.Plans);
        var units = await (
            from u in db.Units
            join b in db.Buildings on u.BuildingId equals b.Id
            from f in db.Floors.Where(f => f.Id == u.FloorId).DefaultIfEmpty()
            where u.ProjectId == projectId && (u.Status == UnitStatus.Available || u.Status == UnitStatus.NotForSale)
                && (scope.Buildings.Count == 0 || scope.Buildings.Contains(u.BuildingId)) && (scope.Types.Count == 0 || scope.Types.Contains(u.UnitTypeId))
                && (scope.Floors.Count == 0 || f != null && scope.Floors.Contains(f.Number))
            orderby b.SortOrder, b.Code, f!.Number, u.Number
            select new { Unit = u, b.Code }).ToListAsync(ct);
        var plans = (await db.PricedPlansAsync(projectId, ct)).Where(p => scope.Plans.Contains(p.Id)).ToList();
        var ids = plans.ConvertAll(p => p.Id);
        var planPrices = ids.Count == 0 ? [] : await db.PaymentPlanPrices.Where(p => p.ProjectId == projectId && ids.Contains(p.PaymentPlanId)).ToDictionaryAsync(p => (p.UnitId, p.PaymentPlanId), ct);

        var (prices, apply, tooLow) = (new List<NewPrice>(), new List<Action<DateTime>>(), 0);
        decimal? New(decimal old)
        {
            var to = Math.Round(old + (amount ?? old * percent!.Value / 100), 0, MidpointRounding.AwayFromZero);
            if (UnitRules.ValidPrice(to) && to > 0) return to;
            tooLow++;
            return null;
        }
        foreach (var x in units)
        {
            if (scope.MainPrice && x.Unit.Price is { } old && New(old) is { } to && to != old)
            {
                prices.Add(new(x.Unit.Id, x.Code, x.Unit.Number, null, old, to));
                apply.Add(now => x.Unit.ChangeOffer(to, x.Unit.Status, now));
            }
            foreach (var plan in plans)
                if (planPrices.GetValueOrDefault((x.Unit.Id, plan.Id)) is { } current && New(current.Price) is { } price && price != current.Price)
                {
                    prices.Add(new(x.Unit.Id, x.Code, x.Unit.Number, plan.Id, current.Price, price));
                    apply.Add(_ => db.SetPlanPrice(x.Unit, plan, current, price));
                }
        }
        var token = Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { projectId, prices, tooLow })));
        return (new(token, prices, tooLow), apply);
    }

    private static string Label(decimal? percent, decimal? amount) =>
        percent is { } p ? p.ToString("+0.##;-0.##", CultureInfo.InvariantCulture) + "%" : amount!.Value.ToString("+#,0.##;-#,0.##", CultureInfo.InvariantCulture);
}
