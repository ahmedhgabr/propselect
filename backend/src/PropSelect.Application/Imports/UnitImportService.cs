using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using PropSelect.Application.Common;
using PropSelect.Application.Inventory;
using PropSelect.Domain.Buildings;
using PropSelect.Domain.Common;
using PropSelect.Domain.Crm;
using PropSelect.Domain.Identity;
using PropSelect.Domain.Inventory;
using PropSelect.Domain.Projects;

namespace PropSelect.Application.Imports;

public enum RowKind { Added, Changed, Unchanged, Problem }

/// <param name="PlanId">The payment plan whose price it is, for <see cref="UnitField.PlanPrice"/>.</param>
/// <summary>Values are plain text: numbers without separators, status names, and unit type IDs.</summary>
public sealed record FieldChange(UnitField Field, string? From, string? To, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? PlanId = null);
public sealed record RowError(UnitField Field, string Code, string? Value, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? PlanId = null);
public sealed record PreviewRow(int Row, RowKind Kind, string Building, string Number, IReadOnlyList<FieldChange> Changes, IReadOnlyList<RowError> Errors);

/// <param name="Token">Identifies exactly this outcome. Importing needs it back.</param>
/// <param name="RestrictedColumns">Left out because the person may only change prices and availability.</param>
/// <param name="ManagedColumns">Left out for existing units because another source is in charge of them.</param>
/// <param name="Rows">Unchanged rows are only counted.</param>
/// <param name="NotInFile">Units of the project the file does not mention. They are left as they are.</param>
/// <param name="Missing">What would have to exist first. Empty for people who can't add units.</param>
/// <param name="Released">Units that someone holds now and that this file frees or sells.</param>
public sealed record ImportPreview(
    string Token, int Added, int Changed, int Unchanged, int Problems, int NotInFile, int Released,
    IReadOnlyList<UnitField> Columns, IReadOnlyList<string> IgnoredColumns, IReadOnlyList<UnitField> RestrictedColumns, IReadOnlyList<UnitField> ManagedColumns, IReadOnlyList<PreviewRow> Rows, MissingItems Missing, IReadOnlyList<string> NotListed);

/// <param name="LowestFloor">Empty for a villa.</param>
public sealed record MissingBuilding(string? Name, int? LowestFloor, int? HighestFloor);
public sealed record MissingFloors(Guid BuildingId, string Code, IReadOnlyList<int> Floors);
public sealed record MissingItems(IReadOnlyList<MissingBuilding> Buildings, IReadOnlyList<MissingFloors> Floors, IReadOnlyList<string> Types);

/// <param name="Other">The name in the other language. Empty uses the same one.</param>
public sealed record MissingType(string? Name, string? Other);
public sealed record CreateMissingInput(IReadOnlyList<MissingBuilding>? Buildings, IReadOnlyList<MissingFloors>? Floors, IReadOnlyList<MissingType>? Types);
public sealed record HeadingInput(string? Key, UnitField? Field, Guid? PlanId);
public sealed record HeadingsInput(IReadOnlyList<HeadingInput>? Headings);

public sealed record ImportResult(int Added, int Changed);
public sealed record UnitFile(string FileName, byte[] Content);

/// <summary>
/// Compares a unit list with the project. Nothing is kept between preview and import: importing
/// works the outcome out again and stops if it is not the one that was previewed.
/// </summary>
public sealed partial class UnitImportService(IAppDb db, ITenantContext context, ISpreadsheets spreadsheets, TimeProvider clock)
{
    public const int MaxRows = 5000;

    /// <param name="Headings">Empty for a file, which uses what the project's people said about their own headings.</param>
    /// <param name="FromSource">Whether it is the project's own source of units, which may change what it is in charge of.</param>
    internal sealed record UnitList(IReadOnlyList<IReadOnlyList<SheetRow>> Sheets, IReadOnlyList<SheetHeading>? Headings = null, bool FromSource = false);

    /// <param name="PlanIds">The payment plans that the list has prices for.</param>
    internal sealed record Plan(ImportPreview Preview, IReadOnlyList<Action<DateTime>> Apply, IReadOnlyList<Guid> PlanIds);

    internal UnitList Open(Stream file, bool fromSource = false) => new(spreadsheets.Read(file, MaxRows + 20), FromSource: fromSource);

    public async Task<ImportPreview> PreviewAsync(Guid projectId, Stream file, CancellationToken ct)
    {
        var (tenantId, access) = context.DemandImport();
        return (await PlanAsync(tenantId, access, projectId, Open(file), ct)).Preview;
    }

    public async Task<ImportResult> ImportAsync(Guid projectId, Stream file, string fileName, string? token, CancellationToken ct)
    {
        var (tenantId, access) = context.DemandImport();
        var plan = await PlanAsync(tenantId, access, projectId, Open(file), ct);
        if (token != plan.Preview.Token) throw new ConflictException("previewOutdated");
        if (plan.Preview.Problems > 0) throw new ConflictException("importProblems");
        return await ApplyAsync(plan, projectId, fileName, ct);
    }

    /// <summary>Saves every row of the plan that has no problem, with anything else waiting to be saved.</summary>
    internal async Task<ImportResult> ApplyAsync(Plan plan, Guid projectId, string from, CancellationToken ct)
    {
        var (preview, apply, _) = plan;

        var now = clock.GetUtcNow().UtcDateTime;
        foreach (var change in apply) change(now);
        if (apply.Count > 0) db.AddHistoryNote("Import", projectId, UnitSheet.Shorten(from),
            new() { ["Added"] = [null, preview.Added.ToString(CultureInfo.InvariantCulture)], ["Changed"] = [null, preview.Changed.ToString(CultureInfo.InvariantCulture)] });
        try
        {
            await db.SaveAsync(ct); // One transaction: every row or none.
        }
        catch (Exception e) when (e is InvalidInputException or ConflictException)
        {
            // Someone saved a conflicting change in the moment since the comparison above.
            throw new ConflictException("previewOutdated");
        }
        return new(preview.Added, preview.Changed);
    }

    /// <summary>What we make of a file's columns, so that the person can correct it.</summary>
    public Task<IReadOnlyList<HeadingView>> ReadHeadingsAsync(Guid projectId, Stream file, CancellationToken ct) => ReadHeadingsAsync(projectId, Open(file), ct);

    internal async Task<IReadOnlyList<HeadingView>> ReadHeadingsAsync(Guid projectId, UnitList list, CancellationToken ct)
    {
        context.DemandImport();
        var project = await db.Projects.AsNoTracking().SingleOrDefaultAsync(p => p.Id == projectId, ct) ?? throw new NotFoundException();
        return UnitSheet.ListHeadings(list.Sheets, ZoneWords(project), await db.PricedPlansAsync(projectId, ct), project.SheetHeadings);
    }

    /// <summary>Remembers what the columns of the developer's own file mean, for this file and the next ones.</summary>
    public async Task MatchHeadingsAsync(Guid projectId, HeadingsInput input, CancellationToken ct)
    {
        context.DemandImport();
        var project = await db.Projects.SingleOrDefaultAsync(p => p.Id == projectId, ct) ?? throw new NotFoundException();
        var plans = await db.PricedPlansAsync(projectId, ct);
        var headings = input.Headings ?? [];
        var used = headings.Where(h => h.Field is not null).ToList();
        new Check()
            .That("headings", headings.Count is > 0 and <= UnitSheet.MaxHeadings && headings.All(h => h.Key is { Length: > 0 and <= 200 } && UnitSheet.Normalize(h.Key) == h.Key) && headings.DistinctBy(h => h.Key).Count() == headings.Count)
            .That("headings", used.All(h => Enum.IsDefined(h.Field!.Value) && h.Field == UnitField.PlanPrice == plans.Any(p => p.Id == h.PlanId)))
            .That("headings", used.DistinctBy(h => (h.Field, h.PlanId)).Count() == used.Count, "headingTwice")
            .That("headings", used.Any(h => h.Field == UnitField.Building) && used.Any(h => h.Field == UnitField.Number), "headingNeeded")
            .Throw();
        project.MatchHeadings([.. headings.Select(h => new SheetHeading(h.Key!, h.Field?.ToString(), h.Field is null ? null : h.PlanId))]);
        await db.SaveAsync(ct);
    }

    private const int MaxMissing = 200;

    /// <summary>Adds the buildings, floors and types a file names, once a person has confirmed them. The units follow when the file is imported.</summary>
    public async Task CreateMissingAsync(Guid projectId, CreateMissingInput input, CancellationToken ct)
    {
        var (tenantId, access) = context.DemandImport();
        if (access != ImportAccess.Everything) throw new ForbiddenException();
        if (!await db.Projects.AnyAsync(p => p.Id == projectId, ct)) throw new NotFoundException();
        var (newBuildings, newFloors, newTypes) = (input.Buildings ?? [], input.Floors ?? [], input.Types ?? []);
        static bool IsFloor(int? n) => n is >= InventoryService.LowestAllowedFloor and <= InventoryService.HighestAllowedFloor;
        static bool IsName(string? n) => n?.Trim() is { Length: > 0 and <= LocalizedText.MaxLength } && UnitSheet.Normalize(n).Length > 0;
        new Check()
            .That("buildings", newBuildings.Count <= MaxMissing && newBuildings.All(b => IsName(b.Name) && (b.LowestFloor is null && b.HighestFloor is null || IsFloor(b.LowestFloor) && IsFloor(b.HighestFloor) && b.LowestFloor <= b.HighestFloor)))
            .That("floors", newFloors.All(f => f.Floors is { Count: > 0 and <= 250 } && f.Floors.All(n => IsFloor(n))) && newFloors.DistinctBy(f => f.BuildingId).Count() == newFloors.Count)
            .That("types", newTypes.Count <= MaxMissing && newTypes.All(t => IsName(t.Name) && (t.Other is null || IsName(t.Other))))
            .Throw();

        var buildings = await db.Buildings.Where(b => b.ProjectId == projectId).ToListAsync(ct);
        var ids = newFloors.Select(f => f.BuildingId).ToList();
        if (ids.Except(buildings.Select(b => b.Id)).Any()) throw new NotFoundException();
        var codes = buildings.Select(b => b.Code.ToUpperInvariant()).ToHashSet();
        var known = UnitSheet.ByName(buildings, b => b.Name, b => b.Code);
        var order = buildings.Select(b => b.SortOrder).DefaultIfEmpty().Max();
        foreach (var b in newBuildings.DistinctBy(b => UnitSheet.Normalize(b.Name!)))
        {
            var name = b.Name!.Trim();
            if (known.Contains(UnitSheet.Normalize(name))) continue; // Someone added it meanwhile.
            var building = new Building(tenantId, projectId, FreeCode(name, codes), new(name, name), ++order);
            db.Buildings.Add(building);
            if (b is { LowestFloor: { } low, HighestFloor: { } high })
                foreach (var n in Enumerable.Range(low, high - low + 1)) db.Floors.Add(new(tenantId, building.Id, n));
        }
        var floors = await db.Floors.Where(f => ids.Contains(f.BuildingId)).Select(f => new { f.BuildingId, f.Number }).ToListAsync(ct);
        foreach (var x in newFloors)
        {
            // Without gaps, because a building's floors are a range everywhere else.
            var own = floors.Where(f => f.BuildingId == x.BuildingId).Select(f => f.Number).ToList();
            var (low, high) = (own.Concat(x.Floors).Min(), own.Concat(x.Floors).Max());
            foreach (var n in Enumerable.Range(low, high - low + 1).Except(own)) db.Floors.Add(new(tenantId, x.BuildingId, n));
        }
        var types = UnitSheet.ByName(await db.UnitTypes.AsNoTracking().Where(t => t.ProjectId == projectId).ToListAsync(ct), t => t.Name, _ => null);
        foreach (var t in newTypes.DistinctBy(t => UnitSheet.Normalize(t.Name!)).Where(t => !types.Contains(UnitSheet.Normalize(t.Name!))))
        {
            var (name, other) = (t.Name!.Trim(), t.Other?.Trim() ?? t.Name!.Trim());
            db.UnitTypes.Add(new(tenantId, projectId, UnitSheet.IsArabic(name) ? new(other, name) : new(name, other), null));
        }
        await db.SaveAsync(ct);
    }

    /// <summary>"Block 7" becomes Block-7. A name without Latin letters or digits gets a number.</summary>
    private static string FreeCode(string name, HashSet<string> taken)
    {
        var start = string.Join('-', System.Text.RegularExpressions.Regex.Split(UnitSheet.WesternDigits(name), "[^A-Za-z0-9]+").Where(x => x.Length > 0));
        start = start.Length == 0 ? "B" : start[..Math.Min(start.Length, 34)].TrimEnd('-');
        for (var i = start == "B" ? 1 : 0; ; i++)
            if ((i == 0 ? start : $"{start}-{i}") is var code && taken.Add(code.ToUpperInvariant())) return code;
    }

    private static IReadOnlyList<string> ZoneWords(Project project) => [.. new[] { project.ZoneWordEn, project.ZoneWordAr }.OfType<string>()];

    /// <summary>The current units, in the layout that can be edited and imported again.</summary>
    public async Task<UnitFile> ExportAsync(Guid projectId, bool arabic, CancellationToken ct)
    {
        context.Demand(Permission.View);
        var project = await db.Projects.AsNoTracking().SingleOrDefaultAsync(p => p.Id == projectId, ct) ?? throw new NotFoundException();
        var buildings = await db.Buildings.AsNoTracking().Where(b => b.ProjectId == projectId).OrderBy(b => b.SortOrder).ThenBy(b => b.Code).ToListAsync(ct);
        var ids = buildings.Select(b => b.Id).ToList();
        var floors = await db.Floors.AsNoTracking().Where(f => ids.Contains(f.BuildingId)).ToDictionaryAsync(f => f.Id, f => f.Number, ct);
        var types = await db.UnitTypes.AsNoTracking().Where(t => t.ProjectId == projectId).ToListAsync(ct);
        var typeNames = types.ToDictionary(t => t.Id, t => arabic ? t.Name.Ar : t.Name.En);
        var units = (await db.Units.AsNoTracking().Where(u => ids.Contains(u.BuildingId)).ToListAsync(ct)).ToLookup(u => u.BuildingId);
        var plans = await db.PricedPlansAsync(projectId, ct);
        var planPrices = await db.PaymentPlanPrices.AsNoTracking().Where(p => p.ProjectId == projectId).ToDictionaryAsync(p => (p.UnitId, p.PaymentPlanId), p => (object?)p.Price, ct);

        var zoneHeader = ZoneHeader(project, arabic);
        IReadOnlyList<object?> WithZone(object? building, object? zone, params object?[] rest) => zoneHeader is null ? [building, .. rest] : [building, zone, .. rest];
        List<IReadOnlyList<object?>> rows = [HeaderRow(zoneHeader, plans, arabic)];
        foreach (var b in buildings)
            rows.AddRange(units[b.Id].Select(u => (Floor: u.FloorId is { } f ? floors[f] : (int?)null, Unit: u))
                .OrderBy(x => x.Floor).ThenBy(x => x.Unit.Number, StringComparer.Ordinal)
                .Select(x => WithZone(b.Code, b.Zone, [x.Unit.Number, x.Floor, typeNames[x.Unit.UnitTypeId], x.Unit.Area, x.Unit.Bedrooms, x.Unit.Bathrooms, x.Unit.Price, UnitSheet.Status(x.Unit.Status, arabic), UnitSheet.FinishingName(x.Unit.Finishing, arabic),
                    .. plans.Select(p => planPrices.GetValueOrDefault((x.Unit.Id, p.Id)))])));

        // A second sheet lists the accepted values, which is most of what someone filling an empty file needs.
        var statuses = Enum.GetValues<UnitStatus>().Select(s => UnitSheet.Status(s, arabic)).ToList();
        var names = typeNames.Values.Order().ToList();
        var finishes = Enum.GetValues<Finishing>().Select(f => UnitSheet.FinishingName(f, arabic)).ToList();
        List<IReadOnlyList<object?>> lists = [[.. new[] { UnitField.Building, UnitField.Type, UnitField.Status, UnitField.Finishing }.Select(f => UnitSheet.Header(f, arabic))]];
        for (var i = 0; i < Math.Max(buildings.Count, Math.Max(names.Count, statuses.Count)); i++)
            lists.Add([buildings.ElementAtOrDefault(i)?.Code, names.ElementAtOrDefault(i), statuses.ElementAtOrDefault(i), finishes.ElementAtOrDefault(i)]);

        return new($"{project.Code}-units.xlsx", spreadsheets.Write([new(arabic ? "الوحدات" : "Units", rows), new(arabic ? "القيم المقبولة" : "Accepted values", lists)], arabic));
    }

    /// <summary>The project's own word if that is read back as a zone. Empty if the project has no zones.</summary>
    private static string? ZoneHeader(Project project, bool arabic)
    {
        var word = arabic ? project.ZoneWordAr : project.ZoneWordEn;
        return word is null ? null : UnitSheet.FindHeader(word, [word]) == UnitField.Zone ? word : UnitSheet.Header(UnitField.Zone, arabic);
    }

    /// <summary>The headings of every file we write, with the zone beside the building.</summary>
    private static IReadOnlyList<object?> HeaderRow(string? zoneHeader, IReadOnlyList<PaymentPlan> plans, bool arabic) =>
    [
        UnitSheet.Header(UnitField.Building, arabic), .. zoneHeader is null ? Array.Empty<object?>() : [zoneHeader],
        .. Enum.GetValues<UnitField>().Where(f => f is not (UnitField.Building or UnitField.Zone or UnitField.PlanPrice)).Select(f => (object?)UnitSheet.Header(f, arabic)),
        .. plans.Select(p => UnitSheet.PlanHeader(p, arabic)),
    ];

    internal async Task<Plan> PlanAsync(Guid tenantId, ImportAccess access, Guid projectId, UnitList list, CancellationToken ct)
    {
        var project = await db.Projects.AsNoTracking().SingleOrDefaultAsync(p => p.Id == projectId, ct) ?? throw new NotFoundException();
        var offersOnly = access != ImportAccess.Everything;
        var plans = (await db.PricedPlansAsync(projectId, ct)).ToDictionary(p => p.Id);
        var (found, planColumns, ignored, rows) = UnitSheet.FindTable(list.Sheets, ZoneWords(project), [.. plans.Values], list.Headings ?? project.SheetHeadings);
        var managed = list.FromSource ? ManagedFields.None : await db.ManagedFieldsAsync(projectId, ct);
        bool IsManaged(UnitField f) => f == UnitField.Price && managed.Price || f == UnitField.Status && managed.Status;
        if (project.ZoneWordEn is null && found.ContainsKey(UnitField.Zone))
        {
            found = found.Where(c => c.Key != UnitField.Zone).ToDictionary();
            ignored = [.. ignored, "Zone"];
        }
        // Columns the person may not change are never read, so a full exported file still works for them.
        var columns = found.Where(c => !offersOnly || c.Key is UnitField.Building or UnitField.Number or UnitField.Price or UnitField.Status).ToDictionary();
        if (offersOnly && !columns.ContainsKey(UnitField.Price) && !columns.ContainsKey(UnitField.Status) && planColumns.Count == 0) throw new InvalidInputException("file", "noOfferColumns");
        if (rows.Count == 0) throw new InvalidInputException("file", "noRows");
        if (rows.Count > MaxRows) throw new InvalidInputException("file", "tooManyRows");

        var buildings = await db.Buildings.Where(b => b.ProjectId == projectId).ToListAsync(ct);
        var buildingIds = buildings.Select(b => b.Id).ToList();
        var floors = (await db.Floors.AsNoTracking().Where(f => buildingIds.Contains(f.BuildingId)).ToListAsync(ct)).ToLookup(f => f.BuildingId);
        var types = await db.UnitTypes.AsNoTracking().Where(t => t.ProjectId == projectId).ToListAsync(ct);
        var units = await db.Units.Where(u => buildingIds.Contains(u.BuildingId)).ToListAsync(ct);

        var planPrices = planColumns.Count == 0 ? [] : await db.PaymentPlanPrices.Where(p => p.ProjectId == projectId).ToDictionaryAsync(p => (p.UnitId, p.PaymentPlanId), ct);

        var buildingsByName = UnitSheet.ByName(buildings, b => b.Name, b => b.Code);
        var typesByName = UnitSheet.ByName(types, t => t.Name, _ => null);
        // SQL Server compares unit numbers without regard to case.
        var unitsByNumber = units.ToDictionary(u => (u.BuildingId, u.Number.ToUpperInvariant()));

        var results = new List<PreviewRow>();
        var apply = new List<Action<DateTime>>();
        var reservations = await db.Reservations.Where(r => r.ProjectId == projectId).ToDictionaryAsync(r => r.UnitId, ct);
        var released = 0;
        var versions = new List<string>();
        var seen = new HashSet<(Guid, string)>();
        var unchanged = 0;
        // A zone belongs to the building, so all rows of a building have to agree. The first row shows the change.
        var spelling = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var zone in buildings.Select(b => b.Zone).OfType<string>()) spelling.TryAdd(zone, zone);
        var zones = new Dictionary<Guid, string>();

        foreach (var row in rows)
        {
            var errors = new List<RowError>();
            SheetCell Cell(UnitField f) => columns.TryGetValue(f, out var c) && c < row.Cells.Count ? row.Cells[c] : new("", null, false);
            void Fail(UnitField f, string code) => errors.Add(new(f, code, Cell(f) is { Text.Length: > 0 } c ? UnitSheet.Shorten(c.Text) : null));
            T Take<T>(UnitField f, (T Value, string? Error) parsed)
            {
                if (parsed.Error is not null) Fail(f, parsed.Error);
                return parsed.Value;
            }

            var building = Take(UnitField.Building, Match(Cell(UnitField.Building), buildingsByName, "unknownBuilding"));
            var number = UnitSheet.WesternDigits(Cell(UnitField.Number).Text);
            if (Cell(UnitField.Number).IsBroken) Fail(UnitField.Number, "formula");
            else if (number.Length == 0) Fail(UnitField.Number, "required");
            else if (number.Length > 40) Fail(UnitField.Number, "tooLong");
            else if (!Check.IsCode(number)) Fail(UnitField.Number, "code");

            Unit? unit = null;
            if (building is not null && number.Length > 0)
            {
                var key = (building.Id, number.ToUpperInvariant());
                if (!seen.Add(key)) Fail(UnitField.Number, "duplicate");
                unitsByNumber.TryGetValue(key, out unit);
                if (offersOnly && unit is null && errors.All(e => e.Field != UnitField.Number)) Fail(UnitField.Number, "newUnit");
            }

            // An existing unit keeps the value of any column the file leaves out. A new unit needs them all.
            bool Given(UnitField f) => unit is null ? columns.ContainsKey(f) || !offersOnly : columns.ContainsKey(f) && !IsManaged(f);

            var floorId = unit?.FloorId;
            if (building is not null && Given(UnitField.Floor))
            {
                var wanted = Take(UnitField.Floor, UnitSheet.ParseFloor(Cell(UnitField.Floor)));
                var own = floors[building.Id].ToList();
                floorId = own.Find(f => f.Number == wanted)?.Id;
                if (errors.All(e => e.Field != UnitField.Floor))
                {
                    if (own.Count == 0 && wanted is not null) Fail(UnitField.Floor, "noFloors");
                    else if (own.Count > 0 && wanted is null) Fail(UnitField.Floor, "required");
                    else if (own.Count > 0 && floorId is null) Fail(UnitField.Floor, "unknownFloor");
                }
            }

            var typeId = unit?.UnitTypeId;
            if (Given(UnitField.Type)) typeId = Take(UnitField.Type, Match(Cell(UnitField.Type), typesByName, "unknownType"))?.Id;
            var area = unit?.Area;
            if (Given(UnitField.Area)) area = Checked(UnitField.Area, UnitSheet.ParseAmount(Cell(UnitField.Area)), UnitRules.ValidArea);
            var bedrooms = unit?.Bedrooms;
            if (Given(UnitField.Bedrooms)) bedrooms = Checked(UnitField.Bedrooms, UnitSheet.ParseWhole(Cell(UnitField.Bedrooms)), UnitRules.ValidRooms);
            var bathrooms = unit?.Bathrooms;
            if (Given(UnitField.Bathrooms)) bathrooms = Checked(UnitField.Bathrooms, UnitSheet.ParseWhole(Cell(UnitField.Bathrooms)), UnitRules.ValidRooms);
            var price = unit?.Price;
            if (Given(UnitField.Price)) price = Cell(UnitField.Price).IsBlank ? null : Checked(UnitField.Price, UnitSheet.ParseAmount(Cell(UnitField.Price)), UnitRules.ValidPrice);
            var status = unit?.Status;
            if (Given(UnitField.Status)) status = Take(UnitField.Status, UnitSheet.ParseStatus(Cell(UnitField.Status)));

            var finishing = unit?.Finishing;
            if (columns.ContainsKey(UnitField.Finishing)) finishing = Take(UnitField.Finishing, UnitSheet.ParseFinishing(Cell(UnitField.Finishing)));

            var ownPrices = new Dictionary<Guid, decimal?>();
            foreach (var (plan, column) in planColumns)
            {
                if (unit is not null && managed.Plans.Contains(plan)) continue;
                var cell = column < row.Cells.Count ? row.Cells[column] : new("", null, false);
                if (cell.IsBlank) ownPrices[plan] = null;
                else
                {
                    var (value, error) = UnitSheet.ParseAmount(cell);
                    if (error is not null || !UnitRules.ValidPrice(value)) errors.Add(new(UnitField.PlanPrice, error ?? "invalid", UnitSheet.Shorten(cell.Text), plan));
                    ownPrices[plan] = value;
                }
            }

            FieldChange? moved = null;
            var zoneName = UnitSheet.WesternDigits(Cell(UnitField.Zone).Text).Trim();
            if (Cell(UnitField.Zone).IsBroken) Fail(UnitField.Zone, "formula");
            else if (zoneName.Length > Building.MaxZone) Fail(UnitField.Zone, "tooLong");
            else if (building is not null && zoneName.Length > 0) // Empty leaves the building where it is.
            {
                if (!spelling.TryAdd(zoneName, zoneName)) zoneName = spelling[zoneName];
                if (zones.TryAdd(building.Id, zoneName))
                {
                    if (building.Zone != zoneName) moved = new(UnitField.Zone, building.Zone, zoneName);
                }
                else if (zones[building.Id] != zoneName) Fail(UnitField.Zone, "otherZone");
            }

            T? Checked<T>(UnitField f, (T? Value, string? Error) parsed, Func<T?, bool> valid) where T : struct =>
                Take(f, parsed.Error is null && !valid(parsed.Value) ? (parsed.Value, "invalid") : parsed);

            var shownBuilding = building?.Code ?? UnitSheet.Shorten(Cell(UnitField.Building).Text);
            if (errors.Count > 0)
            {
                results.Add(new(row.Number, RowKind.Problem, shownBuilding, UnitSheet.Shorten(number), [], errors));
                continue;
            }

            string? FloorText(Guid? id) => floors[building!.Id].FirstOrDefault(f => f.Id == id)?.Number.ToString(CultureInfo.InvariantCulture);
            FieldChange[] all =
            [
                new(UnitField.Floor, FloorText(unit?.FloorId), FloorText(floorId)),
                new(UnitField.Type, unit?.UnitTypeId.ToString(), typeId.ToString()),
                new(UnitField.Area, Text(unit?.Area), Text(area)),
                new(UnitField.Bedrooms, Text(unit?.Bedrooms), Text(bedrooms)),
                new(UnitField.Bathrooms, Text(unit?.Bathrooms), Text(bathrooms)),
                new(UnitField.Price, Text(unit?.Price), Text(price)),
                new(UnitField.Status, Text(unit?.Status), Text(status)),
                new(UnitField.Finishing, Text(unit?.Finishing), Text(finishing)),
                .. ownPrices.Select(p => new FieldChange(UnitField.PlanPrice, unit is null ? null : Text(planPrices.GetValueOrDefault((unit.Id, p.Key))?.Price), Text(p.Value), p.Key)),
            ];
            var changes = all.Where(c => c.From != c.To).ToList();
            var unitChanged = changes.Count > 0;
            if (moved is not null)
            {
                changes.Insert(0, moved);
                apply.Add(_ => building!.SetZone(moved.To));
            }
            if (unit is not null && changes.Count == 0)
            {
                unchanged++;
                continue;
            }

            results.Add(new(row.Number, unit is null ? RowKind.Added : RowKind.Changed, shownBuilding, unit?.Number ?? number, changes, []));
            versions.Add(unit is null ? "" : Convert.ToBase64String(unit.RowVersion));
            var buildingId = building!.Id;
            var changedPlans = changes.Where(c => c.PlanId is not null).Select(c => plans[c.PlanId!.Value]).ToList();
            if (unit is null)
                apply.Add(now =>
                {
                    var added = new Unit(tenantId, projectId, buildingId, floorId, typeId!.Value, number, area!.Value, bedrooms!.Value, bathrooms!.Value, price, status!.Value, now);
                    added.SetFinishing(finishing);
                    db.Units.Add(added);
                    foreach (var plan in changedPlans) db.SetPlanPrice(added, plan, null, ownPrices[plan.Id]);
                });
            else if (unitChanged)
            {
                if (status != UnitStatus.Reserved && reservations.ContainsKey(unit.Id)) released++;
                apply.Add(now =>
                {
                    unit.Update(floorId, typeId!.Value, unit.Number, area!.Value, bedrooms!.Value, bathrooms!.Value, now);
                    unit.SetFinishing(finishing);
                    unit.ChangeOffer(price, status!.Value, now);
                    db.EndReservation(unit, reservations.GetValueOrDefault(unit.Id));
                    foreach (var plan in changedPlans) db.SetPlanPrice(unit, plan, planPrices.GetValueOrDefault((unit.Id, plan.Id)), ownPrices[plan.Id]);
                });
            }
        }

        int Count(RowKind kind) => results.Count(r => r.Kind == kind);
        var token = Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { projectId, results, versions, unchanged })));
        return new(new(token, Count(RowKind.Added), Count(RowKind.Changed), unchanged, Count(RowKind.Problem),
            NotInFile().Count(), released, [.. columns.Keys.Order(), .. planColumns.Select(_ => UnitField.PlanPrice).Take(1)], ignored, [.. found.Keys.Except(columns.Keys).Order()],
            [.. columns.Keys.Where(IsManaged).Order(), .. planColumns.Keys.Where(managed.Plans.Contains).Select(_ => UnitField.PlanPrice).Take(1)], results,
            offersOnly ? new([], [], []) : FindMissing(), [.. NotInFile().Take(FeedReport.Shown).Select(u => $"{buildings.Find(b => b.Id == u.BuildingId)!.Code} · {u.Number}")]), apply, [.. planColumns.Keys.Order()]);

        IEnumerable<Unit> NotInFile() => units.Where(u => !seen.Contains((u.BuildingId, u.Number.ToUpperInvariant())));

        MissingItems FindMissing()
        {
            var asked = rows.Select(r => (Building: Text(r, UnitField.Building), Floor: columns.TryGetValue(UnitField.Floor, out var c) && c < r.Cells.Count ? UnitSheet.ParseFloor(r.Cells[c]).Value : null, Type: Text(r, UnitField.Type))).ToList();
            string Text(SheetRow r, UnitField f) => columns.TryGetValue(f, out var c) && c < r.Cells.Count && !r.Cells[c].IsBroken ? r.Cells[c].Text : "";
            bool IsFloor(int? n) => n is >= InventoryService.LowestAllowedFloor and <= InventoryService.HighestAllowedFloor;
            var byBuilding = asked.Where(x => x.Building.Length is > 0 and <= LocalizedText.MaxLength).GroupBy(x => UnitSheet.Normalize(x.Building)).Where(g => g.Key.Length > 0).ToList();
            return new(
                [.. byBuilding.Where(g => !buildingsByName.Contains(g.Key)).Take(MaxMissing).Select(g => new MissingBuilding(g.First().Building, g.Where(x => IsFloor(x.Floor)).Min(x => x.Floor), g.Where(x => IsFloor(x.Floor)).Max(x => x.Floor)))],
                [.. byBuilding.Where(g => buildingsByName[g.Key].Take(2).Count() == 1).Select(g => (Building: buildingsByName[g.Key].First(), Floors: g.Select(x => x.Floor).Where(IsFloor).OfType<int>().Distinct().Order().ToList()))
                    .Select(x => (x.Building, Floors: x.Floors.Except(floors[x.Building.Id].Select(f => f.Number)).ToList()))
                    .Where(x => x.Floors.Count > 0 && (floors[x.Building.Id].Any() || units.All(u => u.BuildingId != x.Building.Id))).Select(x => new MissingFloors(x.Building.Id, x.Building.Code, x.Floors))],
                [.. asked.Select(x => x.Type).Where(t => t.Length is > 0 and <= LocalizedText.MaxLength && UnitSheet.Normalize(t).Length > 0).DistinctBy(UnitSheet.Normalize).Where(t => !typesByName.Contains(UnitSheet.Normalize(t))).Take(MaxMissing)]);
        }
    }

    private static (T? Value, string? Error) Match<T>(SheetCell cell, ILookup<string, T> byName, string unknown) where T : class
    {
        if (cell.IsBroken) return (null, "formula");
        if (cell.IsBlank) return (null, "required");
        var found = byName[UnitSheet.Normalize(cell.Text)].Take(2).ToList();
        return found.Count switch { 0 => (null, unknown), 1 => (found[0], null), _ => (null, "ambiguous") };
    }

    private static string? Text(decimal? value) => value?.ToString("0.##", CultureInfo.InvariantCulture);
    private static string? Text(int? value) => value?.ToString(CultureInfo.InvariantCulture);
    private static string? Text<T>(T? value) where T : struct, Enum => value is { } x ? JsonNamingPolicy.CamelCase.ConvertName(x.ToString()) : null;
}
