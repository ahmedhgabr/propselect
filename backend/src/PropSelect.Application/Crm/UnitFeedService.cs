using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using PropSelect.Application.Common;
using PropSelect.Application.Imports;
using PropSelect.Application.Inventory;
using PropSelect.Domain.Crm;
using PropSelect.Domain.Identity;
using PropSelect.Domain.Inventory;
using PropSelect.Domain.Projects;

namespace PropSelect.Application.Crm;

public sealed record FeedMatchInput(UnitField? Field, string? Source, Guid? PlanId);
public sealed record FeedStatusInput(string? Value, UnitStatus? Status);
public sealed record FeedInput(string? Model, string? FilterField, string? FilterValue, string? FilterLabel, IReadOnlyList<FeedMatchInput>? Matches, IReadOnlyList<FeedStatusInput>? Statuses);
public sealed record FeedRunInput(bool InCharge, int? EveryHours);

public sealed record FeedMatchView(string Field, string Source, Guid? PlanId);

/// <param name="Connected">Whether the workspace has an Odoo connection at all.</param>
public sealed record FeedView(bool Connected, FeedDetails? Feed);
public sealed record FeedDetails(
    string Model, string? FilterField, string? FilterValue, string? FilterLabel, IReadOnlyList<FeedMatchView> Matches, IReadOnlyList<FeedStatus> Statuses,
    bool IsConfirmed, bool InCharge, int? EveryHours, DateTime? NextReadAt, DateTime? LastReadAt, string? Problem, FeedReport? Report);

/// <summary>
/// Brings units from Odoo through the same comparison as an Excel file. A person checks the first time.
/// After that Odoo can be put in charge, and then only prices and statuses of existing units follow by themselves.
/// </summary>
public sealed partial class UnitFeedService(IAppDb db, ITenantContext context, IUnitRecords records, ISecretStore secrets, UnitImportService imports, TimeProvider clock)
{
    private static readonly int[] Rhythms = [1, 6, 24];
    private const int MaxValues = 100;

    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task<FeedView> GetAsync(Guid projectId, CancellationToken ct)
    {
        context.Demand(Permission.ManageIntegrations);
        if (!await db.Projects.AnyAsync(p => p.Id == projectId, ct)) throw new NotFoundException();
        var f = await db.UnitFeeds.AsNoTracking().SingleOrDefaultAsync(f => f.ProjectId == projectId, ct);
        return new(await db.CrmConnections.AnyAsync(ct), f is null ? null : new(
            f.Model, f.FilterField, f.FilterValue, f.FilterLabel, [.. f.Matches.Select(m => new FeedMatchView(Camel(m.Field), m.Source, m.PlanId))], f.Statuses,
            f.ConfirmedAt is not null, f.InCharge, f.EveryHours, f.NextReadAt, f.LastReadAt, f.Problem, f.Report));
    }

    public async Task<IReadOnlyList<SourceModel>> ListModelsAsync(CancellationToken ct) => await AskAsync(a => records.ListModelsAsync(a, ct), ct);

    public async Task<IReadOnlyList<SourceField>> ListFieldsAsync(string model, CancellationToken ct) => await AskAsync(a => records.ListFieldsAsync(a, Name(model), ct), ct);

    /// <summary>What a field holds, to choose a project or match statuses. Read from the records themselves for fields without fixed choices.</summary>
    public async Task<IReadOnlyList<SourceValue>> ListValuesAsync(string model, string field, CancellationToken ct) => await AskAsync<IReadOnlyList<SourceValue>>(async access =>
    {
        var found = (await records.ListFieldsAsync(access, Name(model), ct)).SingleOrDefault(f => f.Name == field) ?? throw new NotFoundException();
        if (found.Options.Count > 0) return found.Options;
        var rows = await records.ReadAsync(access, model, [found], null, int.MaxValue, ct);
        return [.. rows.Select(r => r.GetValueOrDefault(field)).OfType<RecordValue>().DistinctBy(v => v.Value).OrderBy(v => v.Label, StringComparer.CurrentCulture).Take(MaxValues).Select(v => new SourceValue(v.Value, v.Label))];
    }, ct);

    public async Task SaveAsync(Guid projectId, FeedInput input, CancellationToken ct)
    {
        var tenantId = context.Demand(Permission.ManageIntegrations);
        if (!await db.Projects.AnyAsync(p => p.Id == projectId, ct)) throw new NotFoundException();
        var (matches, statuses) = (input.Matches ?? [], input.Statuses ?? []);
        var plans = (await db.PricedPlansAsync(projectId, ct)).Select(p => p.Id).ToHashSet();
        new Check()
            .That("model", IsName(input.Model), "required")
            .That("filterValue", input.FilterField is null || IsName(input.FilterField) && input.FilterValue is { Length: > 0 and <= 200 } && input.FilterLabel is not { Length: > 200 }, "required")
            .That("matches", matches.Count <= 50 && matches.All(m => m.Field is { } f && Enum.IsDefined(f) && IsName(m.Source) && f == UnitField.PlanPrice == (m.PlanId is { } p && plans.Contains(p))))
            .That("matches", matches.DistinctBy(m => (m.Field, m.PlanId)).Count() == matches.Count, "headingTwice")
            .That("matches", matches.Any(m => m.Field == UnitField.Building) && matches.Any(m => m.Field == UnitField.Number), "headingNeeded")
            .That("statuses", statuses.Count <= MaxValues && statuses.All(s => s.Value is { Length: > 0 and <= 200 } && s.Status is { } x && Enum.IsDefined(x)) && statuses.DistinctBy(s => s.Value).Count() == statuses.Count)
            .Throw();
        var feed = await db.UnitFeeds.SingleOrDefaultAsync(f => f.ProjectId == projectId, ct);
        if (feed is null) db.UnitFeeds.Add(feed = new(tenantId, projectId));
        feed.Match(input.Model!, input.FilterField, input.FilterValue, input.FilterLabel,
            [.. matches.Select(m => new FeedMatch(m.Field!.Value.ToString(), m.Source!, m.PlanId))], [.. statuses.Select(s => new FeedStatus(s.Value!, s.Status!.Value))]);
        await db.SaveAsync(ct);
    }

    public async Task DeleteAsync(Guid projectId, CancellationToken ct)
    {
        context.Demand(Permission.ManageIntegrations);
        db.UnitFeeds.Remove(await FindAsync(projectId, ct));
        await db.SaveAsync(ct);
    }

    public async Task<ImportPreview> PreviewAsync(Guid projectId, CancellationToken ct)
    {
        var tenantId = context.Demand(Permission.ManageIntegrations);
        return (await PlanAsync(tenantId, ImportAccess.Everything, await FindAsync(projectId, ct), ct)).Preview;
    }

    /// <summary>Rows with a problem are left out, because a record in Odoo that isn't a home would otherwise block the rest for good.</summary>
    public async Task<ImportResult> ImportAsync(Guid projectId, string? token, CancellationToken ct)
    {
        var tenantId = context.Demand(Permission.ManageIntegrations);
        var feed = await FindAsync(projectId, ct);
        var plan = await PlanAsync(tenantId, ImportAccess.Everything, feed, ct);
        if (token != plan.Preview.Token) throw new ConflictException("previewOutdated");
        feed.Read(ReportOf(plan.Preview) with { NewUnits = 0 }, confirmed: true, Now); // They are being added now.
        return await imports.ApplyAsync(plan, projectId, "Odoo", ct);
    }

    public async Task RunAsync(Guid projectId, FeedRunInput input, CancellationToken ct)
    {
        context.Demand(Permission.ManageIntegrations);
        new Check().That("everyHours", input.EveryHours is null || Rhythms.Contains(input.EveryHours.Value)).Throw();
        var feed = await FindAsync(projectId, ct);
        if (input.InCharge && feed.ConfirmedAt is null) throw new ConflictException("importFirst");
        feed.Run(input.InCharge, input.EveryHours, Now);
        await db.SaveAsync(ct);
    }

    /// <summary>The scheduled reading: prices and statuses of units that exist. Everything else waits for a person.</summary>
    public async Task FollowAsync(Guid projectId, CancellationToken ct)
    {
        var (tenantId, access) = context.DemandImport();
        var feed = await FindAsync(projectId, ct);
        if (!feed.InCharge) return;
        var plan = await PlanAsync(tenantId, access, feed, ct);
        feed.Read(ReportOf(plan.Preview), confirmed: false, Now);
        await imports.ApplyAsync(plan, projectId, "Odoo", ct);
    }

    private static FeedReport ReportOf(ImportPreview p)
    {
        var added = p.Added + p.Rows.Count(r => r.Errors.Any(e => e.Code is "newUnit"));
        return new(p.Added + p.Changed, p.Problems - (added - p.Added), added, p.NotInFile, p.NotListed);
    }

    private async Task<UnitImportService.Plan> PlanAsync(Guid tenantId, ImportAccess access, UnitFeed feed, CancellationToken ct)
    {
        var plans = (await db.PricedPlansAsync(feed.ProjectId, ct)).Select(p => p.Id).ToHashSet();
        var matches = feed.Matches.Where(m => m.PlanId is null || plans.Contains(m.PlanId.Value)).ToList(); // A plan can be deleted later.
        var rows = await AskAsync(tenantId, async a =>
        {
            var fields = (await records.ListFieldsAsync(a, feed.Model, ct)).ToDictionary(f => f.Name);
            SourceField Field(string name) => fields.GetValueOrDefault(name) ?? throw new CrmException(CrmFailure.Access, "noField", name);
            return await records.ReadAsync(a, feed.Model, [.. matches.Select(m => Field(m.Source)).DistinctBy(f => f.Name)],
                feed.FilterField is null ? null : (Field(feed.FilterField), feed.FilterValue!), UnitImportService.MaxRows, ct);
        }, ct);

        // Laid out as a sheet whose headings are already matched.
        var headings = matches.ConvertAll(m => new SheetHeading(UnitSheet.Normalize($"{m.Field} {m.PlanId}"), m.Field, m.PlanId));
        var statuses = feed.Statuses.ToDictionary(s => s.Value, s => s.Status);
        SheetCell Cell(FeedMatch match, IReadOnlyDictionary<string, RecordValue> row)
        {
            if (!row.TryGetValue(match.Source, out var value)) return new("", null, false);
            if (match.Field == nameof(UnitField.Status) && statuses.TryGetValue(value.Value, out var status)) return new(UnitSheet.Status(status, arabic: false), null, false);
            // Odoo has no empty numbers, so a price nobody entered arrives as zero.
            if (match.Field is nameof(UnitField.Price) or nameof(UnitField.PlanPrice) && value.Number == 0) return new("", null, false);
            return new(value.Label, value.Number, false);
        }
        List<SheetRow> sheet = [new(0, [.. headings.Select(h => new SheetCell(h.Heading, null, false))]), .. rows.Select((r, i) => new SheetRow(i + 1, [.. matches.Select(m => Cell(m, r))]))];
        return await imports.PlanAsync(tenantId, access, feed.ProjectId, new([sheet], headings), ct);
    }

    private async Task<UnitFeed> FindAsync(Guid projectId, CancellationToken ct) => await db.UnitFeeds.SingleOrDefaultAsync(f => f.ProjectId == projectId, ct) ?? throw new NotFoundException();

    private Task<T> AskAsync<T>(Func<CrmAccess, Task<T>> ask, CancellationToken ct) => AskAsync(context.Demand(Permission.ManageIntegrations), ask, ct);

    private async Task<T> AskAsync<T>(Guid tenantId, Func<CrmAccess, Task<T>> ask, CancellationToken ct)
    {
        var c = await db.CrmConnections.AsNoTracking().SingleOrDefaultAsync(ct) ?? throw new ConflictException("notConnected");
        try
        {
            var key = secrets.Unprotect(tenantId, c.ProtectedKey) ?? throw new CrmException(CrmFailure.Access, "keyUnreadable");
            return await ask(new(c.Url, c.Database, c.Login, key, c.Protocol));
        }
        catch (CrmException e)
        {
            throw new ConflictException(e.Code);
        }
    }

    private static string Name(string value) => IsName(value) ? value : throw new NotFoundException();
    private static bool IsName(string? value) => value is { Length: <= UnitFeed.MaxName } && TechnicalName().IsMatch(value);
    private static string Camel(string field) => char.ToLower(field[0], CultureInfo.InvariantCulture) + field[1..];

    [GeneratedRegex("^[A-Za-z_][A-Za-z0-9_.]*$")]
    private static partial Regex TechnicalName();
}
