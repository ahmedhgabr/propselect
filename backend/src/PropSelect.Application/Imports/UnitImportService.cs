using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using PropSelect.Application.Common;
using PropSelect.Application.Inventory;
using PropSelect.Domain.Buildings;
using PropSelect.Domain.Identity;
using PropSelect.Domain.Inventory;

namespace PropSelect.Application.Imports;

public enum RowKind { Added, Changed, Unchanged, Problem }

/// <param name="PlanId">The payment plan whose price it is, for <see cref="UnitField.PlanPrice"/>.</param>
/// <summary>Values are plain text: numbers without separators, status names, and unit type IDs.</summary>
public sealed record FieldChange(UnitField Field, string? From, string? To, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? PlanId = null);
public sealed record RowError(UnitField Field, string Code, string? Value, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? PlanId = null);
public sealed record PreviewRow(int Row, RowKind Kind, string Building, string Number, IReadOnlyList<FieldChange> Changes, IReadOnlyList<RowError> Errors);

/// <param name="Token">Identifies exactly this outcome. Importing needs it back.</param>
/// <param name="RestrictedColumns">Left out because the person may only change prices and availability.</param>
/// <param name="Rows">Unchanged rows are only counted.</param>
/// <param name="NotInFile">Units of the project the file does not mention. They are left as they are.</param>
/// <param name="Released">Units that someone holds now and that this file frees or sells.</param>
public sealed record ImportPreview(
    string Token, int Added, int Changed, int Unchanged, int Problems, int NotInFile, int Released,
    IReadOnlyList<UnitField> Columns, IReadOnlyList<string> IgnoredColumns, IReadOnlyList<UnitField> RestrictedColumns, IReadOnlyList<PreviewRow> Rows);

public sealed record ImportResult(int Added, int Changed);
public sealed record UnitFile(string FileName, byte[] Content);

/// <summary>
/// Compares a unit list with the project. Nothing is kept between preview and import: importing
/// works the outcome out again and stops if it is not the one that was previewed.
/// </summary>
public sealed class UnitImportService(IAppDb db, ITenantContext context, ISpreadsheets spreadsheets, TimeProvider clock)
{
    public const int MaxRows = 5000;

    private sealed record Plan(ImportPreview Preview, IReadOnlyList<Action<DateTime>> Apply);

    public async Task<ImportPreview> PreviewAsync(Guid projectId, Stream file, CancellationToken ct)
    {
        var (tenantId, access) = context.DemandImport();
        return (await PlanAsync(tenantId, access, projectId, file, ct)).Preview;
    }

    public async Task<ImportResult> ImportAsync(Guid projectId, Stream file, string fileName, string? token, CancellationToken ct)
    {
        var (tenantId, access) = context.DemandImport();
        var (preview, apply) = await PlanAsync(tenantId, access, projectId, file, ct);
        if (token != preview.Token) throw new ConflictException("previewOutdated");
        if (preview.Problems > 0) throw new ConflictException("importProblems");
        if (apply.Count == 0) return new(0, 0);

        var now = clock.GetUtcNow().UtcDateTime;
        foreach (var change in apply) change(now);
        db.AddHistoryNote("Import", projectId, UnitSheet.Shorten(fileName),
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

        // Beside the building, under the project's own word if that is read back as a zone.
        var word = arabic ? project.ZoneWordAr : project.ZoneWordEn;
        var zoneHeader = word is null ? null : UnitSheet.FindHeader(word, [word]) == UnitField.Zone ? word : UnitSheet.Header(UnitField.Zone, arabic);
        IReadOnlyList<object?> WithZone(object? building, object? zone, params object?[] rest) => zoneHeader is null ? [building, .. rest] : [building, zone, .. rest];
        List<IReadOnlyList<object?>> rows = [WithZone(UnitSheet.Header(UnitField.Building, arabic), zoneHeader,
            [.. Enum.GetValues<UnitField>().Where(f => f is not (UnitField.Building or UnitField.Zone or UnitField.PlanPrice)).Select(f => (object?)UnitSheet.Header(f, arabic)),
            .. plans.Select(p => UnitSheet.PlanHeader(p, arabic))])];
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

    private async Task<Plan> PlanAsync(Guid tenantId, ImportAccess access, Guid projectId, Stream file, CancellationToken ct)
    {
        var project = await db.Projects.AsNoTracking().SingleOrDefaultAsync(p => p.Id == projectId, ct) ?? throw new NotFoundException();
        var offersOnly = access != ImportAccess.Everything;
        var plans = (await db.PricedPlansAsync(projectId, ct)).ToDictionary(p => p.Id);
        var (found, planColumns, ignored, rows) = UnitSheet.FindTable(spreadsheets.Read(file, MaxRows + 20), [.. new[] { project.ZoneWordEn, project.ZoneWordAr }.OfType<string>()], [.. plans.Values]);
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
            bool Given(UnitField f) => columns.ContainsKey(f) || (unit is null && !offersOnly);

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
            units.Count(u => !seen.Contains((u.BuildingId, u.Number.ToUpperInvariant()))), released, [.. columns.Keys.Order(), .. planColumns.Select(_ => UnitField.PlanPrice).Take(1)], ignored, [.. found.Keys.Except(columns.Keys).Order()], results), apply);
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
