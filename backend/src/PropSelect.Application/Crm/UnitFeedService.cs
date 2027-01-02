using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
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

public sealed record SheetInput(string? Url);
public sealed record SystemInput(string? Name);
/// <summary>Shown once.</summary>
public sealed record SystemKey(string Key);

public sealed record SentPlanPrice(decimal DownPaymentPercent, int Years, decimal? Price);
/// <summary>One unit as another system sends it. Only building and number are needed. What no unit mentions stays as it is.</summary>
public sealed record SentUnit(
    string? Building, string? Number, int? Floor, string? Type, decimal? Area, int? Bedrooms, int? Bathrooms, decimal? Price, string? Status, string? Finishing, string? Zone, IReadOnlyList<SentPlanPrice>? PlanPrices);
public sealed record SentUnits(IReadOnlyList<SentUnit?>? Units);

public enum SentState { Waiting, Applied }
public sealed record SentProblem(string Building, string Number, UnitField Field, string Code, string? Value);
/// <param name="State">Waiting for a person to check it, or applied.</param>
/// <param name="NewUnits">Units that a person still has to add.</param>
/// <param name="Missing">Units of the project that the list doesn't have. They are left as they are.</param>
public sealed record SentResult(SentState State, int Changed, int NewUnits, int Missing, IReadOnlyList<SentProblem> Problems);

/// <summary>Reads an online sheet that anyone with its link can open.</summary>
public interface IOnlineSheets
{
    /// <summary>The address to keep and what to call it, or null if it can't be one.</summary>
    (string Url, string Name)? ReadAddress(string? input);
    /// <summary>Downloads it as .xlsx. Throws <see cref="CrmException"/>.</summary>
    Task<Stream> DownloadAsync(string url, CancellationToken ct);
}

public sealed record FeedMatchView(string Field, string Source, Guid? PlanId);

/// <param name="Connected">Whether the workspace has an Odoo connection at all.</param>
public sealed record FeedView(bool Connected, FeedDetails? Feed);
public sealed record FeedDetails(
    FeedKind Kind, string? Url, string Model, string? FilterField, string? FilterValue, string? FilterLabel, IReadOnlyList<FeedMatchView> Matches, IReadOnlyList<FeedStatus> Statuses,
    bool IsConfirmed, bool InCharge, int? EveryHours, DateTime? NextReadAt, DateTime? LastReadAt, string? Problem, FeedReport? Report);

/// <summary>
/// Brings units from Odoo, an online sheet or another system through the same comparison as an Excel file. A person checks the first time.
/// After that the source can be put in charge, and then only prices and statuses of existing units follow by themselves.
/// </summary>
public sealed partial class UnitFeedService(IAppDb db, ITenantContext context, IUnitRecords records, ISecretStore secrets, IOnlineSheets sheets, UnitImportService imports, TimeProvider clock)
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
            f.Kind, f.Url, f.Model, f.FilterField, f.FilterValue, f.FilterLabel, [.. f.Matches.Select(m => new FeedMatchView(Camel(m.Field), m.Source, m.PlanId))], f.Statuses,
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
        (await FeedForAsync(FeedKind.Odoo, tenantId, projectId, ct)).Match(input.Model!, input.FilterField, input.FilterValue, input.FilterLabel,
            [.. matches.Select(m => new FeedMatch(m.Field!.Value.ToString(), m.Source!, m.PlanId))], [.. statuses.Select(s => new FeedStatus(s.Value!, s.Status!.Value))]);
        await db.SaveAsync(ct);
    }

    /// <summary>Also for a new address of the same sheet. Someone has to check it again then.</summary>
    public async Task SaveSheetAsync(Guid projectId, SheetInput input, CancellationToken ct)
    {
        var tenantId = context.Demand(Permission.ManageIntegrations);
        if (!await db.Projects.AnyAsync(p => p.Id == projectId, ct)) throw new NotFoundException();
        if (sheets.ReadAddress(input.Url) is not var (url, name)) throw new InvalidInputException("url", "httpsNeeded");
        (await FeedForAsync(FeedKind.Sheet, tenantId, projectId, ct)).ReadFrom(url, name);
        await db.SaveAsync(ct);
    }

    public async Task<IReadOnlyList<HeadingView>> ReadHeadingsAsync(Guid projectId, CancellationToken ct)
    {
        var tenantId = context.Demand(Permission.ManageIntegrations);
        var feed = await FindAsync(projectId, ct);
        return feed.Kind == FeedKind.Sheet ? await imports.ReadHeadingsAsync(projectId, await ReadListAsync(tenantId, feed, ct), ct) : throw new NotFoundException();
    }

    /// <summary>Lets another system send units, or gives it a new key. The old key stops working at once.</summary>
    public async Task<SystemKey> SaveSystemAsync(Guid projectId, SystemInput input, CancellationToken ct)
    {
        var tenantId = context.Demand(Permission.ManageIntegrations);
        if (!await db.Projects.AnyAsync(p => p.Id == projectId, ct)) throw new NotFoundException();
        new Check().That("name", input.Name?.Trim() is { Length: > 0 and <= 60 }, "required").Throw();
        var key = KeyStart + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(24));
        (await FeedForAsync(FeedKind.System, tenantId, projectId, ct)).ReceiveFrom(input.Name!, HashOf(key));
        await db.SaveAsync(ct);
        return new(key);
    }

    private const string KeyStart = "us_";

    /// <summary>The key is long and random, so a plain fingerprint can't be turned back into it.</summary>
    public static string HashOf(string key) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(key)));

    private async Task<UnitFeed> FeedForAsync(FeedKind kind, Guid tenantId, Guid projectId, CancellationToken ct)
    {
        var feed = await db.UnitFeeds.SingleOrDefaultAsync(f => f.ProjectId == projectId, ct);
        if (feed is null) db.UnitFeeds.Add(feed = new(tenantId, projectId));
        else if (feed.Kind != kind) throw new ConflictException("otherSource"); // Two sources would undo each other's changes.
        return feed;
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
        feed.Confirm(Now, feed.Kind == FeedKind.Odoo ? null : OffersOf(plan));
        feed.Read(ReportOf(plan.Preview) with { NewUnits = 0 }, Now); // They are being added now.
        return await imports.ApplyAsync(plan, projectId, NameOf(feed), ct);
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
        if (feed.Kind == FeedKind.System) throw new ConflictException(feed.Problem == "sourceChanged" ? feed.Problem : "systemSilent"); // It is due only when nothing usable has arrived for too long.
        await FollowAsync(feed, await PlanAsync(tenantId, access, feed, ct), ct);
    }

    private async Task FollowAsync(UnitFeed feed, UnitImportService.Plan plan, CancellationToken ct)
    {
        // A column that came or went would change or free prices that nobody has looked at.
        if (feed.Kind != FeedKind.Odoo && !OffersOf(plan).ToHashSet().SetEquals(feed.Matches)) throw new ConflictException("sourceChanged");
        feed.Read(ReportOf(plan.Preview), Now);
        await imports.ApplyAsync(plan, feed.ProjectId, NameOf(feed), ct);
    }

    /// <summary>
    /// Takes the whole list of a project's units from another system. It is kept until the next one, so that a person can check it.
    /// Once the system is in charge, prices and statuses of existing units follow at once.
    /// </summary>
    public async Task<SentResult> ReceiveAsync(Guid projectId, SentUnits sent, CancellationToken ct)
    {
        var (tenantId, access) = context.DemandImport();
        var feed = await FindAsync(projectId, ct);
        new Check()
            .That("units", sent.Units is { Count: > 0 }, "required")
            .That("units", sent.Units is not { Count: > UnitImportService.MaxRows }, "tooManyRows")
            .That("units", sent.Units?.All(u => u is not null && u.PlanPrices is not { Count: > 50 }) != false)
            .Throw();
        var list = await LayOutAsync(projectId, sent, ct); // Refuses an unknown payment plan before anything is kept.
        var content = JsonSerializer.Serialize(sent, JsonSerializerOptions.Web);
        var delivery = await db.UnitDeliveries.SingleOrDefaultAsync(d => d.Id == feed.Id, ct);
        if (delivery is null) db.UnitDeliveries.Add(new(tenantId, feed.Id, content, Now));
        else delivery.Replace(content, Now);
        await db.SaveAsync(ct);

        var plan = await imports.PlanAsync(tenantId, access, projectId, list, ct);
        if (!feed.InCharge)
        {
            feed.Received(Now);
            await db.SaveAsync(ct);
        }
        else
        {
            try
            {
                await FollowAsync(feed, plan, ct);
            }
            catch (ConflictException e) when (e.Code == "sourceChanged" && feed.Problem != e.Code)
            {
                feed.Fail(e.Code, Now); // The team sees it on the page, and hears of it if it lasts.
                await db.SaveAsync(ct);
                throw;
            }
        }
        var report = ReportOf(plan.Preview);
        return new(feed.InCharge ? SentState.Applied : SentState.Waiting, feed.InCharge ? report.Changed : 0, report.NewUnits, report.MissingCount,
            [.. plan.Preview.Rows.SelectMany(r => r.Errors.Where(e => e.Code != "newUnit").Select(e => new SentProblem(r.Building, r.Number, e.Field, e.Code, e.Value)))]);
    }

    /// <summary>The prices and statuses that a list holds.</summary>
    private static List<FeedMatch> OffersOf(UnitImportService.Plan plan) =>
        [.. plan.Preview.Columns.Where(f => f is UnitField.Price or UnitField.Status).Select(f => new FeedMatch(f.ToString(), "", null)), .. plan.PlanIds.Select(id => new FeedMatch(nameof(UnitField.PlanPrice), "", id))];

    private static string NameOf(UnitFeed feed) => feed.Kind == FeedKind.Odoo ? "Odoo" : feed.Model;

    private static FeedReport ReportOf(ImportPreview p)
    {
        var added = p.Added + p.Rows.Count(r => r.Errors.Any(e => e.Code is "newUnit"));
        return new(p.Added + p.Changed, p.Problems - (added - p.Added), added, p.NotInFile, p.NotListed);
    }

    private async Task<UnitImportService.Plan> PlanAsync(Guid tenantId, ImportAccess access, UnitFeed feed, CancellationToken ct) =>
        await imports.PlanAsync(tenantId, access, feed.ProjectId, await ReadListAsync(tenantId, feed, ct), ct);

    private async Task<UnitImportService.UnitList> ReadListAsync(Guid tenantId, UnitFeed feed, CancellationToken ct)
    {
        if (feed.Kind == FeedKind.System)
        {
            var content = await db.UnitDeliveries.Where(d => d.Id == feed.Id).Select(d => d.Content).SingleOrDefaultAsync(ct) ?? throw new ConflictException("nothingReceived");
            return await LayOutAsync(feed.ProjectId, JsonSerializer.Deserialize<SentUnits>(content, JsonSerializerOptions.Web)!, ct);
        }
        if (feed.Kind == FeedKind.Sheet)
        {
            try
            {
                await using var file = await sheets.DownloadAsync(feed.Url!, ct);
                return imports.Open(file, fromSource: true);
            }
            catch (CrmException e)
            {
                throw new ConflictException(e.Code);
            }
        }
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
        return new([sheet], headings, FromSource: true);
    }

    /// <summary>Lays out what a system sent as a sheet with one column for each field that at least one unit has.</summary>
    private async Task<UnitImportService.UnitList> LayOutAsync(Guid projectId, SentUnits sent, CancellationToken ct)
    {
        static SheetCell Words(string? text) => new(text?.Trim() ?? "", null, false);
        static SheetCell Number(decimal? n) => n is { } x ? new(x.ToString(CultureInfo.InvariantCulture), x, false) : new("", null, false);
        var units = sent.Units!;
        List<(UnitField Field, Guid? Plan, Func<SentUnit, SheetCell> Cell)> all =
        [
            (UnitField.Building, null, u => Words(u.Building)), (UnitField.Number, null, u => Words(u.Number)), (UnitField.Floor, null, u => Number(u.Floor)),
            (UnitField.Type, null, u => Words(u.Type)), (UnitField.Area, null, u => Number(u.Area)), (UnitField.Bedrooms, null, u => Number(u.Bedrooms)),
            (UnitField.Bathrooms, null, u => Number(u.Bathrooms)), (UnitField.Price, null, u => Number(u.Price)), (UnitField.Status, null, u => Words(StatusWord(u.Status))),
            (UnitField.Finishing, null, u => Words(Enum.TryParse<Finishing>(u.Finishing, true, out var f) && Enum.IsDefined(f) ? UnitSheet.FinishingName(f, arabic: false) : u.Finishing)), (UnitField.Zone, null, u => Words(u.Zone)),
        ];
        var used = all.Where(c => c.Field is UnitField.Building or UnitField.Number || units.Any(u => !c.Cell(u!).IsBlank)).ToList();
        var plans = await db.PricedPlansAsync(projectId, ct);
        foreach (var terms in units.SelectMany(u => u!.PlanPrices ?? []).Select(p => (p.DownPaymentPercent, p.Years)).Distinct())
        {
            var plan = plans.FirstOrDefault(p => p.DownPaymentPercent == terms.DownPaymentPercent && p.Years == terms.Years) ?? throw new InvalidInputException("units", "unknownPlan");
            used.Add((UnitField.PlanPrice, plan.Id, u => Number(u.PlanPrices?.FirstOrDefault(p => (p.DownPaymentPercent, p.Years) == terms)?.Price)));
        }
        var headings = used.ConvertAll(c => new SheetHeading(UnitSheet.Normalize($"{c.Field} {c.Plan}"), c.Field.ToString(), c.Plan));
        List<SheetRow> sheet = [new(0, [.. headings.Select(h => Words(h.Heading))]), .. units.Select((u, i) => new SheetRow(i + 1, [.. used.Select(c => c.Cell(u!))]))];
        return new([sheet], headings, FromSource: true);
    }

    private static string? StatusWord(string? text) => Enum.TryParse<UnitStatus>(text, true, out var s) && Enum.IsDefined(s) ? UnitSheet.Status(s, arabic: false) : text;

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
