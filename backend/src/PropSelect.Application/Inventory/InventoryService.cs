using Microsoft.EntityFrameworkCore;
using PropSelect.Application.Common;
using PropSelect.Application.Inquiries;
using PropSelect.Application.Masterplans;
using PropSelect.Domain.Buildings;
using PropSelect.Domain.Common;
using PropSelect.Domain.Identity;
using PropSelect.Domain.Inventory;

namespace PropSelect.Application.Inventory;

/// <summary>Leave both floors empty for a villa.</summary>
public sealed record BuildingInput(string? Code, string? NameEn, string? NameAr, int? SortOrder, int? LowestFloor, int? HighestFloor, string? Zone, int? DeliveryYear = null, int? DeliveryQuarter = null);

public sealed record UnitTypeInput(string? NameEn, string? NameAr);
public sealed record UnitTypeItem(Guid Id, LocalizedText Name, Guid? FloorPlanFileId, string? FloorPlanUrl, IReadOnlyList<Room> Rooms);
public sealed record RoomInput(string? NameEn, string? NameAr, decimal? Area, decimal? Length, decimal? Width);

public sealed record UnitInput(
    string? Number, int? Floor, Guid? UnitTypeId, decimal? Area, int? Bedrooms, int? Bathrooms,
    decimal? Price, UnitStatus? Status, string? Version, IReadOnlyList<PlanPriceInput>? PlanPrices = null, Finishing? Finishing = null);

public sealed record OfferInput(decimal? Price, UnitStatus? Status, string? Version, IReadOnlyList<PlanPriceInput>? PlanPrices = null);

/// <param name="Waiting">How many buyers asked to be told when it is available. Empty for roles that can't open inquiries.</param>
/// <param name="Reservation">Empty for roles that can't reserve.</param>
public sealed record UnitItem(
    Guid Id, string Number, int? Floor, Guid UnitTypeId, decimal Area, int Bedrooms, int Bathrooms,
    decimal? Price, UnitStatus Status, DateTime UpdatedAt, string Version, IReadOnlyDictionary<Guid, decimal> PlanPrices, Finishing? Finishing, int? Waiting, ReservationView? Reservation);

public sealed record BuildingInventory(
    Guid Id, Guid ProjectId, string Code, LocalizedText Name, LocalizedText ProjectName, string Currency,
    IReadOnlyList<int> Floors, IReadOnlyList<UnitItem> Units, IReadOnlyList<UnitTypeItem> UnitTypes, IReadOnlyList<PricedPlan> PricedPlans, ManagedFields Managed);

public sealed class InventoryService(IAppDb db, ITenantContext context, IUserDirectory users, TimeProvider clock)
{
    internal const int LowestAllowedFloor = -10, HighestAllowedFloor = 200;
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task<Guid> CreateBuildingAsync(Guid projectId, BuildingInput input, CancellationToken ct)
    {
        var tenantId = context.Demand(Permission.ManageProjects);
        Validate(input);
        if (!await db.Projects.AnyAsync(p => p.Id == projectId, ct)) throw new NotFoundException();
        var order = input.SortOrder ?? (await db.Buildings.Where(b => b.ProjectId == projectId).MaxAsync(b => (int?)b.SortOrder, ct) ?? 0) + 1;
        var building = new Building(tenantId, projectId, input.Code!, new(input.NameEn!, input.NameAr!), order);
        building.SetZone(await db.SpellZoneAsync(projectId, input.Zone, ct));
        building.SetDelivery(input.DeliveryYear, input.DeliveryQuarter);
        db.Buildings.Add(building);
        foreach (var number in FloorRange(input)) db.Floors.Add(new Floor(tenantId, building.Id, number));
        await db.SaveAsync(ct);
        return building.Id;
    }

    /// <summary>Floors outside the new range are removed, unless they still hold units.</summary>
    public async Task UpdateBuildingAsync(Guid id, BuildingInput input, CancellationToken ct)
    {
        var tenantId = context.Demand(Permission.ManageProjects);
        Validate(input);
        var building = await db.Buildings.SingleOrDefaultAsync(b => b.Id == id, ct) ?? throw new NotFoundException();
        building.Update(input.Code!, new(input.NameEn!, input.NameAr!), input.SortOrder ?? building.SortOrder);
        building.SetDelivery(input.DeliveryYear, input.DeliveryQuarter);
        // The form has no zone while the project doesn't use zones. The names are kept in case it does again.
        if (await db.Projects.AnyAsync(p => p.Id == building.ProjectId && p.ZoneWordEn != null, ct)) building.SetZone(await db.SpellZoneAsync(building.ProjectId, input.Zone, ct));

        var wanted = FloorRange(input).ToHashSet();
        var existing = await db.Floors.Where(f => f.BuildingId == id).ToListAsync(ct);
        var removed = existing.Where(f => !wanted.Contains(f.Number)).ToList();
        var removedIds = removed.Select(f => (Guid?)f.Id).ToList();
        if (await db.Units.AnyAsync(u => removedIds.Contains(u.FloorId), ct)) throw new ConflictException("floorInUse");
        await RemoveFloorLayoutsAsync(id, [.. removed.Select(f => f.Number)], ct);
        db.Floors.RemoveRange(removed);
        foreach (var number in wanted.Except(existing.Select(f => f.Number))) db.Floors.Add(new Floor(tenantId, id, number));
        await db.SaveAsync(ct);
        if (removed.Count > 0) await db.DeleteUnusedPlanFilesAsync(ct);
    }

    public async Task DeleteBuildingAsync(Guid id, CancellationToken ct)
    {
        context.Demand(Permission.ManageProjects);
        var building = await db.Buildings.SingleOrDefaultAsync(b => b.Id == id, ct) ?? throw new NotFoundException();
        if (await db.Units.AnyAsync(u => u.BuildingId == id, ct)) throw new ConflictException("inUse");
        var floors = await db.Floors.Where(f => f.BuildingId == id).ToListAsync(ct);
        await RemoveFloorLayoutsAsync(id, [.. floors.Select(f => f.Number)], ct);
        db.Floors.RemoveRange(floors);
        // Including earlier versions, which would otherwise keep an unwanted building forever.
        db.MasterplanShapes.RemoveRange(await db.MasterplanShapes.Where(s => s.BuildingId == id).ToListAsync(ct));
        db.ProjectPhotos.RemoveRange(await db.ProjectPhotos.Where(p => p.BuildingId == id).ToListAsync(ct));
        db.Buildings.Remove(building);
        await db.SaveAsync(ct); // Inquiries that point here also block it.
        await db.DeleteUnusedPlanFilesAsync(ct);
    }

    private async Task RemoveFloorLayoutsAsync(Guid buildingId, List<int> floors, CancellationToken ct)
    {
        var layouts = await db.FloorLayouts.Where(l => l.BuildingId == buildingId && floors.Contains(l.Floor)).ToListAsync(ct);
        var ids = layouts.ConvertAll(l => l.Id);
        db.FloorLayoutShapes.RemoveRange(await db.FloorLayoutShapes.Where(s => ids.Contains(s.FloorLayoutId)).ToListAsync(ct));
        db.FloorLayouts.RemoveRange(layouts);
    }

    public async Task<IReadOnlyList<UnitTypeItem>> ListUnitTypesAsync(Guid projectId, CancellationToken ct)
    {
        context.Demand(Permission.View);
        if (!await db.Projects.AnyAsync(p => p.Id == projectId, ct)) throw new NotFoundException();
        return await TypesOfAsync(projectId, ct);
    }

    private async Task<IReadOnlyList<UnitTypeItem>> TypesOfAsync(Guid projectId, CancellationToken ct) =>
        await db.UnitTypes.AsNoTracking().Where(t => t.ProjectId == projectId).OrderBy(t => t.Name.En)
            .Select(t => new UnitTypeItem(t.Id, t.Name, t.FloorPlanFileId, t.FloorPlanUrl, t.Rooms)).ToListAsync(ct);

    public async Task<Guid> CreateUnitTypeAsync(Guid projectId, UnitTypeInput input, CancellationToken ct)
    {
        var tenantId = context.Demand(Permission.ManageProjects);
        Validate(input);
        if (!await db.Projects.AnyAsync(p => p.Id == projectId, ct)) throw new NotFoundException();
        var type = new UnitType(tenantId, projectId, new(input.NameEn!, input.NameAr!), null);
        db.UnitTypes.Add(type);
        await db.SaveAsync(ct);
        return type.Id;
    }

    public async Task UpdateUnitTypeAsync(Guid id, UnitTypeInput input, CancellationToken ct)
    {
        context.Demand(Permission.ManageProjects);
        Validate(input);
        var type = await db.UnitTypes.SingleOrDefaultAsync(t => t.Id == id, ct) ?? throw new NotFoundException();
        type.Rename(new(input.NameEn!, input.NameAr!));
        await db.SaveAsync(ct);
    }

    /// <summary>Replaces the whole list, in the order buyers see it.</summary>
    public async Task SetRoomsAsync(Guid unitTypeId, IReadOnlyList<RoomInput>? rooms, CancellationToken ct)
    {
        context.Demand(Permission.ManageProjects);
        var check = new Check().That("rooms", rooms is not null, "required").That("rooms", rooms is null || rooms.Count <= UnitType.MaxRooms, "tooManyRooms");
        for (var i = 0; i < Math.Min(rooms?.Count ?? 0, UnitType.MaxRooms); i++)
        {
            var (at, room) = ($"rooms.{i}.", rooms![i]);
            check.Text(at + "nameEn", room.NameEn, Room.MaxName).Text(at + "nameAr", room.NameAr, Room.MaxName)
                .That(at + "area", room.Area is not null, "required").That(at + "area", Room.ValidArea(room.Area))
                .That(at + "length", room.Length is not null || room.Width is null, "required").That(at + "length", Room.ValidSide(room.Length))
                .That(at + "width", room.Width is not null || room.Length is null, "required").That(at + "width", Room.ValidSide(room.Width));
        }
        check.Throw();
        var type = await db.UnitTypes.SingleOrDefaultAsync(t => t.Id == unitTypeId, ct) ?? throw new NotFoundException();
        type.SetRooms([.. rooms!.Select(r => new Room(r.NameEn!, r.NameAr!, r.Area!.Value, r.Length, r.Width))]);
        await db.SaveAsync(ct);
    }

    public async Task DeleteUnitTypeAsync(Guid id, CancellationToken ct)
    {
        context.Demand(Permission.ManageProjects);
        db.ProjectPhotos.RemoveRange(await db.ProjectPhotos.Where(p => p.UnitTypeId == id).ToListAsync(ct));
        db.UnitTypes.Remove(await db.UnitTypes.SingleOrDefaultAsync(t => t.Id == id, ct) ?? throw new NotFoundException());
        await db.SaveAsync(ct);
        await db.DeleteUnusedPlanFilesAsync(ct);
    }

    public async Task<BuildingInventory> GetBuildingAsync(Guid id, CancellationToken ct)
    {
        context.Demand(Permission.View);
        var building = await db.Buildings.AsNoTracking().SingleOrDefaultAsync(b => b.Id == id, ct) ?? throw new NotFoundException();
        var project = await db.Projects.AsNoTracking().SingleAsync(p => p.Id == building.ProjectId, ct);
        var floors = await db.Floors.AsNoTracking().Where(f => f.BuildingId == id).ToDictionaryAsync(f => f.Id, f => f.Number, ct);
        var units = await db.Units.AsNoTracking().Where(u => u.BuildingId == id).ToListAsync(ct);
        var planPrices = (await db.PaymentPlanPrices.AsNoTracking().Where(p => db.Units.Any(u => u.Id == p.UnitId && u.BuildingId == id)).ToListAsync(ct)).ToLookup(p => p.UnitId);
        var waiting = context.Role?.Allows(Permission.HandleInquiries) != true ? null : await db.Inquiries.Where(InquiryInbox.Waiting).Where(i => i.BuildingId == id)
            .GroupBy(i => i.UnitId!.Value).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count, ct);
        var reservations = context.Role?.Allows(Permission.ChangeOffers) != true ? null
            : await db.ViewReservationsAsync(db.Reservations.Where(r => db.Units.Any(u => u.Id == r.UnitId && u.BuildingId == id)), context, users, ct);
        return new(building.Id, building.ProjectId, building.Code, building.Name, project.Name, project.CurrencyCode,
            [.. floors.Values.Order()],
            [.. units.Select(u => new UnitItem(u.Id, u.Number, u.FloorId is { } f ? floors[f] : null, u.UnitTypeId, u.Area,
                    u.Bedrooms, u.Bathrooms, u.Price, u.Status, u.UpdatedAt, Convert.ToBase64String(u.RowVersion), planPrices[u.Id].ToDictionary(p => p.PaymentPlanId, p => p.Price), u.Finishing, waiting?.GetValueOrDefault(u.Id), reservations?.GetValueOrDefault(u.Id)))
                .OrderBy(u => u.Floor).ThenBy(u => u.Number, StringComparer.Ordinal)],
            await TypesOfAsync(building.ProjectId, ct), [.. (await db.PricedPlansAsync(building.ProjectId, ct)).Select(p => new PricedPlan(p.Id, p.DownPaymentPercent, p.Years))], await db.ManagedFieldsAsync(building.ProjectId, ct));
    }

    public async Task<Guid> CreateUnitAsync(Guid buildingId, UnitInput input, CancellationToken ct)
    {
        var tenantId = context.Demand(Permission.ManageProjects);
        var projectId = await db.Buildings.Where(b => b.Id == buildingId).Select(b => (Guid?)b.ProjectId).SingleOrDefaultAsync(ct) ?? throw new NotFoundException();
        var floorId = await ValidateUnitAsync(projectId, buildingId, input, ct);
        var unit = new Unit(tenantId, projectId, buildingId, floorId, input.UnitTypeId!.Value, input.Number!, input.Area!.Value,
            input.Bedrooms!.Value, input.Bathrooms!.Value, input.Price, input.Status!.Value, Now);
        unit.SetFinishing(input.Finishing);
        db.Units.Add(unit);
        await db.ChangePlanPricesAsync(unit, input.PlanPrices, ct);
        await db.SaveAsync(ct);
        return unit.Id;
    }

    public async Task UpdateUnitAsync(Guid id, UnitInput input, CancellationToken ct)
    {
        context.Demand(Permission.ManageProjects);
        var unit = await db.Units.SingleOrDefaultAsync(u => u.Id == id, ct) ?? throw new NotFoundException();
        var floorId = await ValidateUnitAsync(unit.ProjectId, unit.BuildingId, input, ct);
        db.ExpectVersion(unit, input.Version);
        await RefuseManagedAsync(unit, input.Price, input.Status!.Value, input.PlanPrices, ct);
        unit.Update(floorId, input.UnitTypeId!.Value, input.Number!, input.Area!.Value, input.Bedrooms!.Value, input.Bathrooms!.Value, Now);
        unit.SetFinishing(input.Finishing);
        unit.ChangeOffer(input.Price, input.Status!.Value, Now);
        await db.EndReservationAsync(unit, ct);
        await db.ChangePlanPricesAsync(unit, input.PlanPrices, ct);
        await db.SaveAsync(ct);
    }

    public async Task ChangeOfferAsync(Guid id, OfferInput input, CancellationToken ct)
    {
        context.Demand(Permission.ChangeOffers);
        new Check().That("price", UnitRules.ValidPrice(input.Price)).That("status", input.Status is not null, "required").PlanPriceFields(input.PlanPrices).Throw();
        var unit = await db.Units.SingleOrDefaultAsync(u => u.Id == id, ct) ?? throw new NotFoundException();
        db.ExpectVersion(unit, input.Version);
        await RefuseManagedAsync(unit, input.Price, input.Status!.Value, input.PlanPrices, ct);
        unit.ChangeOffer(input.Price, input.Status!.Value, Now);
        await db.EndReservationAsync(unit, ct);
        await db.ChangePlanPricesAsync(unit, input.PlanPrices, ct);
        await db.SaveAsync(ct);
    }

    /// <summary>The form sends every value back, so only a different one is a change.</summary>
    private async Task RefuseManagedAsync(Unit unit, decimal? price, UnitStatus status, IReadOnlyList<PlanPriceInput>? planPrices, CancellationToken ct)
    {
        var managed = await db.ManagedFieldsAsync(unit.ProjectId, ct);
        if (!managed.Any) return;
        var current = await db.PaymentPlanPrices.AsNoTracking().Where(p => p.UnitId == unit.Id).ToDictionaryAsync(p => p.PaymentPlanId, p => (decimal?)p.Price, ct);
        managed.Refuse(price != unit.Price, status != unit.Status, planPrices?.Where(p => current.GetValueOrDefault(p.PlanId) != p.Price).Select(p => p.PlanId));
    }

    public async Task DeleteUnitAsync(Guid id, CancellationToken ct)
    {
        context.Demand(Permission.ManageProjects);
        db.Units.Remove(await db.Units.SingleOrDefaultAsync(u => u.Id == id, ct) ?? throw new NotFoundException());
        db.FloorLayoutShapes.RemoveRange(await db.FloorLayoutShapes.Where(s => s.UnitId == id).ToListAsync(ct));
        await db.SaveAsync(ct);
    }

    /// <summary>Returns the floor's ID, or null for a home that is not on a floor.</summary>
    private async Task<Guid?> ValidateUnitAsync(Guid projectId, Guid buildingId, UnitInput input, CancellationToken ct)
    {
        var floors = await db.Floors.Where(f => f.BuildingId == buildingId).ToDictionaryAsync(f => f.Number, f => f.Id, ct);
        Guid? floorId = input.Floor is { } n && floors.TryGetValue(n, out var found) ? found : null;
        var typeExists = await db.UnitTypes.AnyAsync(t => t.Id == input.UnitTypeId && t.ProjectId == projectId, ct);
        new Check()
            .Code("number", input.Number)
            .That("floor", floors.Count == 0 ? input.Floor is null : floorId is not null)
            .That("unitTypeId", typeExists, "required")
            .That("area", UnitRules.ValidArea(input.Area))
            .That("bedrooms", UnitRules.ValidRooms(input.Bedrooms))
            .That("bathrooms", UnitRules.ValidRooms(input.Bathrooms))
            .That("price", UnitRules.ValidPrice(input.Price))
            .That("status", input.Status is not null, "required")
            .PlanPriceFields(input.PlanPrices)
            .Throw();
        return floorId;
    }

    private static IEnumerable<int> FloorRange(BuildingInput input) =>
        input is { LowestFloor: { } low, HighestFloor: { } high } ? Enumerable.Range(low, high - low + 1) : [];

    private static void Validate(BuildingInput input) => new Check()
        .Code("code", input.Code).Text("nameEn", input.NameEn).Text("nameAr", input.NameAr)
        .That("lowestFloor", input.LowestFloor is null == input.HighestFloor is null && input.LowestFloor is null or >= LowestAllowedFloor and <= HighestAllowedFloor)
        .That("highestFloor", input.HighestFloor is null || input.HighestFloor <= HighestAllowedFloor && input.HighestFloor >= input.LowestFloor)
        .That("deliveryQuarter", input.DeliveryYear is null == input.DeliveryQuarter is null, "required")
        .That("deliveryQuarter", input.DeliveryQuarter is null or >= 1 and <= 4)
        .That("deliveryYear", input.DeliveryYear is null or >= 2000 and <= 2100)
        .That("zone", input.Zone is null || input.Zone.Trim().Length <= Building.MaxZone, "tooLong")
        .Throw();

    private static void Validate(UnitTypeInput input) => new Check().Text("nameEn", input.NameEn).Text("nameAr", input.NameAr).Throw();
}
