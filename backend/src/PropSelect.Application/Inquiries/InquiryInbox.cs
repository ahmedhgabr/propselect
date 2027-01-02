using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using PropSelect.Application.Common;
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
    DateOnly? VisitDay, DayPart? VisitTime, UnitStatus? UnitStatus, string? Source, bool ByBroker);

public sealed record InquiryPage(IReadOnlyList<InquiryItem> Items, int Total, int Page, int PageSize);

/// <param name="Released">Buyers still waiting for a unit that has become available.</param>
public sealed record NewInquiries(int Count, int Released);

/// <param name="Released">Only buyers still waiting for a unit that has become available.</param>
/// <param name="Unit">Only buyers still waiting for this unit.</param>
public sealed record InquiryFilter(InquiryStatus? Status, bool Released, Guid? Unit);

public sealed class InquiryInbox(IAppDb db, ITenantContext context)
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
        var total = await query.CountAsync(ct);
        var items = await query.OrderByDescending(i => i.CreatedAt).ThenBy(i => i.Id)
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
                db.SourceLinks.Where(l => l.Id == i.SourceLinkId).Select(l => l.Name).SingleOrDefault(), db.SourceLinks.Any(l => l.Id == i.SourceLinkId && l.BrokerId != null)))
            .ToListAsync(ct);
        return new(items, total, page, PageSize);
    }

    /// <summary>Asked on every page of the workspace, so it reads no buyer details.</summary>
    public async Task<NewInquiries> CountNewAsync(CancellationToken ct)
    {
        context.Demand(Permission.HandleInquiries);
        return new(await db.Inquiries.CountAsync(i => i.Status == InquiryStatus.New, ct), await Released(db.Inquiries).CountAsync(ct));
    }

    /// <summary>A buyer waits for a unit until someone closes the request.</summary>
    public static readonly Expression<Func<Inquiry, bool>> Waiting = i => i.Type == InquiryType.Availability && i.Status != InquiryStatus.Closed;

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
