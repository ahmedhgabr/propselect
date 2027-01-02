using Microsoft.EntityFrameworkCore;
using PropSelect.Application.Common;
using PropSelect.Application.Inquiries;
using PropSelect.Domain.Common;
using PropSelect.Domain.Identity;
using PropSelect.Domain.Inventory;

namespace PropSelect.Application.Inventory;

public sealed record ReservationInput(Guid? HolderId, DateOnly? EndsOn, string? Note, string? Version);
public sealed record ReleaseInput(string? Version);

/// <param name="IsYou">You hold it.</param>
/// <param name="HasLeft">The holder is no longer in the team, so nobody is reminded.</param>
public sealed record ReservationView(Guid HolderId, string HolderName, bool IsYou, bool HasLeft, DateOnly EndsOn, string? Note);

/// <param name="Reservation">Empty for a unit that was marked as reserved without saying by whom, such as in an Excel file.</param>
/// <param name="Waiting">How many buyers asked to be told when it is available. Empty for roles that can't open inquiries.</param>
public sealed record ReservedUnit(
    Guid UnitId, string Number, string Version, Guid BuildingId, string BuildingCode, Guid ProjectId, LocalizedText ProjectName, ReservationView? Reservation, int? Waiting);

public sealed record Person(Guid Id, string Name, bool IsYou);

/// <param name="Today">The team's own day, which decides what has ended.</param>
public sealed record ReservationList(IReadOnlyList<ReservedUnit> Units, DateOnly Today);

public sealed class ReservationService(IAppDb db, ITenantContext context, IUserDirectory users, TimeProvider clock)
{
    private const int MostDays = 365;

    /// <summary>Everyone who can reserve sees all of them, so two salespeople never promise the same unit.</summary>
    public async Task<ReservationList> ListAsync(CancellationToken ct)
    {
        context.Demand(Permission.ChangeOffers);
        var rows = await (
            from u in db.Units.AsNoTracking()
            where u.Status == UnitStatus.Reserved
            join b in db.Buildings on u.BuildingId equals b.Id
            join p in db.Projects on u.ProjectId equals p.Id
            select new { u.Id, u.Number, u.RowVersion, u.BuildingId, b.Code, u.ProjectId, p.Name }).ToListAsync(ct);
        var held = await db.ViewReservationsAsync(db.Reservations, context, users, ct);
        var waiting = context.Role?.Allows(Permission.HandleInquiries) != true ? null : await db.Inquiries.Where(InquiryInbox.Waiting)
            .GroupBy(i => i.UnitId!.Value).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count, ct);
        return new([.. rows.Select(r => new ReservedUnit(r.Id, r.Number, Convert.ToBase64String(r.RowVersion), r.BuildingId, r.Code, r.ProjectId, r.Name, held.GetValueOrDefault(r.Id), waiting?.GetValueOrDefault(r.Id)))
            .OrderBy(r => r.Reservation?.EndsOn ?? DateOnly.MaxValue).ThenBy(r => r.BuildingCode, StringComparer.Ordinal).ThenBy(r => r.Number, StringComparer.Ordinal)],
            clock.Today());
    }

    /// <summary>How many of your own reservations end tomorrow or earlier.</summary>
    public Task<int> CountEndingAsync(CancellationToken ct)
    {
        context.Demand(Permission.ChangeOffers);
        var tomorrow = clock.Today().AddDays(1);
        return db.Reservations.CountAsync(r => r.HolderId == context.UserId && r.EndsOn <= tomorrow, ct);
    }

    /// <summary>Reserves an available unit, or changes who holds a reserved one and until when.</summary>
    public async Task SetAsync(Guid unitId, ReservationInput input, CancellationToken ct)
    {
        context.Demand(Permission.ChangeOffers);
        if (!await db.Units.AnyAsync(u => u.Id == unitId, ct)) throw new NotFoundException();
        var today = clock.Today();
        var holders = await PeopleAsync(ct);
        new Check()
            .That("holderId", input.HolderId is not null, "required")
            .That("holderId", holders.Any(h => h.Id == input.HolderId))
            .That("endsOn", input.EndsOn is not null, "required")
            .That("endsOn", input.EndsOn is null || input.EndsOn >= today && input.EndsOn <= today.AddDays(MostDays), "reservationEnd")
            .That("note", input.Note is null || input.Note.Trim().Length <= Reservation.MaxNote, "tooLong")
            .Throw();
        var unit = await FindAsync(unitId, input.Version, ct);
        if (unit.Status is not (UnitStatus.Available or UnitStatus.Reserved)) throw new ConflictException("changed");
        var now = clock.GetUtcNow().UtcDateTime;
        var current = await db.Reservations.SingleOrDefaultAsync(r => r.UnitId == unitId, ct);
        if (unit.Status == UnitStatus.Available) unit.ChangeOffer(unit.Price, UnitStatus.Reserved, now);
        if (current is null) db.Reservations.Add(new(unit, input.HolderId!.Value, input.EndsOn!.Value, input.Note, now));
        else
        {
            current.AuditLabel = unit.Number;
            current.Change(input.HolderId!.Value, input.EndsOn!.Value, input.Note);
        }
        await db.SaveAsync(ct);
    }

    public async Task ReleaseAsync(Guid unitId, string? version, CancellationToken ct)
    {
        context.Demand(Permission.ChangeOffers);
        var unit = await FindAsync(unitId, version, ct);
        if (unit.Status != UnitStatus.Reserved) throw new ConflictException("changed");
        unit.ChangeOffer(unit.Price, UnitStatus.Available, clock.GetUtcNow().UtcDateTime);
        await db.EndReservationAsync(unit, ct);
        await db.SaveAsync(ct);
    }

    /// <summary>Compared here as well as on saving: changing only the end date doesn't touch the unit, and a colleague may have reserved it meanwhile.</summary>
    private async Task<Unit> FindAsync(Guid unitId, string? version, CancellationToken ct)
    {
        var unit = await db.Units.SingleOrDefaultAsync(u => u.Id == unitId, ct) ?? throw new NotFoundException();
        db.ExpectVersion(unit, version);
        return Convert.ToBase64String(unit.RowVersion) == version ? unit : throw new ConflictException("changed");
    }

    /// <summary>Those who may hold a unit, you first.</summary>
    public async Task<IReadOnlyList<Person>> PeopleAsync(CancellationToken ct)
    {
        context.Demand(Permission.ChangeOffers);
        var members = await db.Memberships.AsNoTracking().ToListAsync(ct);
        var names = await users.FindAsync([.. members.Where(m => m.Role.Allows(Permission.ChangeOffers)).Select(m => m.UserId)], ct);
        return [.. names.Select(n => new Person(n.Key, n.Value.FullName, n.Key == context.UserId)).OrderByDescending(p => p.IsYou).ThenBy(p => p.Name, StringComparer.CurrentCulture)];
    }
}

internal static class Reservations
{
    /// <summary>Call after every change of a unit's status, whatever it came from.</summary>
    public static async Task EndReservationAsync(this IAppDb db, Unit unit, CancellationToken ct)
    {
        if (unit.Status != UnitStatus.Reserved) db.EndReservation(unit, await db.Reservations.SingleOrDefaultAsync(r => r.UnitId == unit.Id, ct));
    }

    public static void EndReservation(this IAppDb db, Unit unit, Reservation? reservation)
    {
        if (reservation is null || unit.Status == UnitStatus.Reserved) return;
        reservation.AuditLabel = unit.Number;
        db.Reservations.Remove(reservation);
    }

    public static async Task<Dictionary<Guid, ReservationView>> ViewReservationsAsync(this IAppDb db, IQueryable<Reservation> which, ITenantContext context, IUserDirectory users, CancellationToken ct)
    {
        var rows = await which.AsNoTracking().ToListAsync(ct);
        if (rows.Count == 0) return [];
        var names = await users.FindAsync([.. rows.Select(r => r.HolderId).Distinct()], ct);
        var team = (await db.Memberships.Select(m => m.UserId).ToListAsync(ct)).ToHashSet();
        return rows.ToDictionary(r => r.UnitId, r => new ReservationView(r.HolderId, names[r.HolderId].FullName, r.HolderId == context.UserId, !team.Contains(r.HolderId), r.EndsOn, r.Note));
    }
}
