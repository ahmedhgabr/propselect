using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using PropSelect.Application.Common;
using PropSelect.Application.Inventory;
using PropSelect.Domain.Common;
using PropSelect.Domain.Crm;
using PropSelect.Domain.Identity;
using PropSelect.Domain.Inquiries;
using PropSelect.Domain.Inventory;
using PropSelect.Domain.Projects;

namespace PropSelect.Application.Inquiries;

public sealed record InquiryItem(
    Guid Id, InquiryType Type, InquiryStatus Status, string FullName, string Phone, string? Message, string Language,
    LocalizedText ProjectName, string? BuildingCode, string? UnitNumber, LocalizedText? Zone, DateTime CreatedAt,
    CrmDeliveryStatus? CrmStatus, string? CrmUrl, IReadOnlyList<UnitRef> Units,
    DateOnly? VisitDay, DayPart? VisitTime, UnitStatus? UnitStatus, string? Source, bool ByBroker, Guid? OwnerId, string? Note, DateOnly? FollowUpOn, string Version)
{
    public string? OwnerName { get; init; }
    /// <summary>The owner is no longer in the team.</summary>
    public bool OwnerLeft { get; init; }
}

public sealed record FollowUpInput(Guid? OwnerId, string? Note, DateOnly? FollowUpOn, string? Version);

/// <param name="Today">The team's own day, which decides what is due.</param>
public sealed record InquiryPage(IReadOnlyList<InquiryItem> Items, int Total, int Page, int PageSize, DateOnly Today);

/// <param name="Released">Buyers still waiting for a unit that has become available.</param>
/// <param name="Due">Your own requests to follow up today or earlier.</param>
/// <param name="Attention">New ones and your due ones together, each counted once.</param>
public sealed record NewInquiries(int Count, int Released, int Due, int Attention);

/// <param name="Released">Only buyers still waiting for a unit that has become available.</param>
/// <param name="Unit">Only buyers still waiting for this unit.</param>
/// <param name="Mine">Only those you answer.</param>
/// <param name="Due">Only open ones whose day to follow up has come.</param>
/// <param name="Find">Part of a name, a phone number or a note, or the number of a unit.</param>
public sealed record InquiryFilter(InquiryStatus? Status, bool Released, Guid? Unit, bool Mine, bool Due, string? Find);

public sealed class InquiryInbox(IAppDb db, ITenantContext context, IUserDirectory users, TimeProvider clock)
{
    private const int PageSize = 25;

    public async Task<InquiryPage> ListAsync(InquiryFilter filter, int page, CancellationToken ct)
    {
        context.Demand(Permission.HandleInquiries);
        page = Math.Clamp(page, 1, 100_000);
        var query = db.Inquiries.AsNoTracking();
        if (filter.Status is { } status) query = query.Where(i => i.Status == status);
        if (filter.Released) query = Released(query);
        if (filter.Unit is { } unit) query = query.Where(Waiting).Where(i => i.UnitId == unit);
        if (filter.Mine) query = query.Where(i => i.OwnerId == context.UserId);
        if (filter.Due) query = query.Where(Due(clock.Today()));
        if (filter.Find?.Trim() is { Length: > 0 and <= 100 } find) query = Found(query, find);
        var total = await query.CountAsync(ct);
        // What has waited longest for a follow-up comes first. Everything else starts with the newest.
        var items = await (filter.Due ? query.OrderBy(i => i.FollowUpOn).ThenBy(i => i.Id) : query.OrderByDescending(i => i.CreatedAt).ThenBy(i => i.Id))
            .Skip((page - 1) * PageSize).Take(PageSize)
            .Select(i => new InquiryItem(i.Id, i.Type, i.Status, i.FullName, i.Phone, i.Message, i.Language,
                db.Projects.Single(p => p.Id == i.ProjectId).Name,
                db.Buildings.Where(b => b.Id == i.BuildingId).Select(b => b.Code).SingleOrDefault(),
                db.Units.Where(u => u.Id == i.UnitId).Select(u => u.Number).SingleOrDefault(),
                Project.ZoneName(db.Projects.Single(p => p.Id == i.ProjectId).ZoneWordEn, db.Projects.Single(p => p.Id == i.ProjectId).ZoneWordAr,
                    db.Buildings.Where(b => b.Id == i.BuildingId).Select(b => b.Zone).SingleOrDefault()),
                i.CreatedAt,
                db.CrmDeliveries.Where(d => d.InquiryId == i.Id).Select(d => (CrmDeliveryStatus?)d.Status).SingleOrDefault(),
                db.CrmDeliveries.Where(d => d.InquiryId == i.Id).Select(d => d.LeadUrl).SingleOrDefault(),
                (from x in i.Units
                 join u in db.Units on x.UnitId equals u.Id
                 join b in db.Buildings on u.BuildingId equals b.Id
                 orderby b.SortOrder, b.Code, u.Number
                 select new UnitRef(b.Code, u.Number)).ToList(),
                i.VisitDay, i.VisitTime, db.Units.Where(u => u.Id == i.UnitId).Select(u => (UnitStatus?)u.Status).SingleOrDefault(),
                db.SourceLinks.Where(l => l.Id == i.SourceLinkId).Select(l => l.Name).SingleOrDefault(), db.SourceLinks.Any(l => l.Id == i.SourceLinkId && l.BrokerId != null),
                i.OwnerId, i.Note, i.FollowUpOn, Convert.ToBase64String(i.RowVersion)))
            .ToListAsync(ct);
        var names = await users.FindAsync([.. items.Where(i => i.OwnerId is not null).Select(i => i.OwnerId!.Value).Distinct()], ct);
        var team = (await PeopleAsync(ct)).Select(p => p.Id).ToHashSet();
        return new([.. items.Select(i => i.OwnerId is { } o ? i with { OwnerName = names[o].FullName, OwnerLeft = !team.Contains(o) } : i)], total, page, PageSize, clock.Today());
    }

    /// <summary>Asked on every page of the workspace, so it reads no buyer details.</summary>
    public async Task<NewInquiries> CountNewAsync(CancellationToken ct)
    {
        context.Demand(Permission.HandleInquiries);
        var (today, me) = (clock.Today(), context.UserId);
        return new(await db.Inquiries.CountAsync(i => i.Status == InquiryStatus.New, ct), await Released(db.Inquiries).CountAsync(ct),
            await db.Inquiries.Where(Due(today)).CountAsync(i => i.OwnerId == me, ct),
            await db.Inquiries.CountAsync(i => i.Status == InquiryStatus.New || i.Status != InquiryStatus.Closed && i.OwnerId == me && i.FollowUpOn <= today, ct));
    }

    /// <summary>A buyer waits for a unit until someone closes the request.</summary>
    public static readonly Expression<Func<Inquiry, bool>> Waiting = i => i.Type == InquiryType.Availability && i.Status != InquiryStatus.Closed;

    private static Expression<Func<Inquiry, bool>> Due(DateOnly today) => i => i.FollowUpOn <= today && i.Status != InquiryStatus.Closed;

    private IQueryable<Inquiry> Found(IQueryable<Inquiry> all, string find)
    {
        // Arabic keyboards type ٠١٠ for 010, and numbers are stored as +2010.
        var digits = string.Concat(find.Where(char.IsDigit).Select(c => (char)('0' + char.GetNumericValue(c)))).TrimStart('0');
        var isPhone = digits.Length >= 3 && find.All(c => char.IsDigit(c) || c is '+' or '-' or ' ' or '(' or ')');
        return all.Where(i => i.FullName.Contains(find) || i.Note!.Contains(find) || isPhone && i.Phone.Contains(digits)
            || db.Units.Any(u => u.Number == find && (u.Id == i.UnitId || i.Units.Any(x => x.UnitId == u.Id))));
    }

    /// <summary>Those who may answer buyers, you first.</summary>
    public async Task<IReadOnlyList<Person>> PeopleAsync(CancellationToken ct)
    {
        context.Demand(Permission.HandleInquiries);
        var members = await db.Memberships.AsNoTracking().ToListAsync(ct);
        var names = await users.FindAsync([.. members.Where(m => m.Role.Allows(Permission.HandleInquiries)).Select(m => m.UserId)], ct);
        return [.. names.Select(n => new Person(n.Key, n.Value.FullName, n.Key == context.UserId)).OrderByDescending(p => p.IsYou).ThenBy(p => p.Name, StringComparer.CurrentCulture)];
    }

    /// <summary>The version protects a colleague's note from being replaced unseen.</summary>
    public async Task FollowUpAsync(Guid id, FollowUpInput input, CancellationToken ct)
    {
        context.Demand(Permission.HandleInquiries);
        var inquiry = await db.Inquiries.SingleOrDefaultAsync(i => i.Id == id, ct) ?? throw new NotFoundException();
        var today = clock.Today();
        new Check()
            .That("ownerId", input.OwnerId is null || input.OwnerId == inquiry.OwnerId || (await PeopleAsync(ct)).Any(p => p.Id == input.OwnerId))
            .That("note", input.Note is null || input.Note.Trim().Length <= Inquiry.MaxNote, "tooLong")
            .That("followUpOn", input.FollowUpOn is null || input.FollowUpOn == inquiry.FollowUpOn || input.FollowUpOn >= today && input.FollowUpOn <= today.AddYears(1), "reservationEnd")
            .Throw();
        db.ExpectVersion(inquiry, input.Version);
        inquiry.FollowUp(input.OwnerId, input.Note, input.FollowUpOn);
        await db.SaveAsync(ct);
    }

    private IQueryable<Inquiry> Released(IQueryable<Inquiry> all) => all.Where(Waiting).Where(i => db.Units.Any(u => u.Id == i.UnitId && u.Status == UnitStatus.Available));

    public async Task ChangeStatusAsync(Guid id, InquiryStatus status, CancellationToken ct)
    {
        context.Demand(Permission.HandleInquiries);
        var inquiry = await db.Inquiries.SingleOrDefaultAsync(i => i.Id == id, ct) ?? throw new NotFoundException();
        inquiry.ChangeStatus(status);
        await db.SaveAsync(ct);
    }

    /// <summary>For a buyer who asks to be forgotten. A lead already in the CRM stays there and must be deleted there.</summary>
    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        context.Demand(Permission.ManagePrivacy);
        var inquiry = await db.Inquiries.SingleOrDefaultAsync(i => i.Id == id, ct) ?? throw new NotFoundException();
        db.CrmDeliveries.RemoveRange(await db.CrmDeliveries.Where(d => d.InquiryId == id).ToListAsync(ct));
        db.Inquiries.Remove(inquiry);
        await db.SaveAsync(ct);
    }
}
