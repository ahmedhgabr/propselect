using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using PropSelect.Application.Inquiries;
using PropSelect.Domain.Buildings;
using PropSelect.Domain.Crm;
using PropSelect.Domain.Inquiries;
using PropSelect.Domain.Inventory;

namespace PropSelect.Infrastructure.Persistence;

internal sealed class InquiryStore(PropSelectDbContext db) : IInquiryStore
{
    private const int UniqueIndexViolation = 2601;

    public async Task<InquiryTarget?> FindTargetAsync(string slug, string? buildingCode, string? unitNumber, CancellationToken ct)
    {
        var project = await db.PublishedProjects().Where(p => p.Slug == slug)
            .Select(p => new { p.Id, p.TenantId }).SingleOrDefaultAsync(ct);
        if (project is null) return null;
        if (buildingCode is null) return new(project.TenantId, project.Id, null, null);

        var buildingId = await db.AcrossTenants<Building>().Where(b => b.ProjectId == project.Id && b.Code == buildingCode)
            .Select(b => (Guid?)b.Id).SingleOrDefaultAsync(ct);
        if (buildingId is null) return null;
        if (unitNumber is null) return new(project.TenantId, project.Id, buildingId, null);

        var unitId = await db.AcrossTenants<Unit>()
            .Where(u => u.BuildingId == buildingId && u.Number == unitNumber && u.Status != UnitStatus.NotForSale)
            .Select(u => (Guid?)u.Id).SingleOrDefaultAsync(ct);
        return unitId is null ? null : new(project.TenantId, project.Id, buildingId, unitId);
    }

    public async Task<List<Guid>> FindUnitsAsync(Guid projectId, IReadOnlyCollection<UnitRef> units, CancellationToken ct)
    {
        var codes = units.Select(u => u.BuildingCode).Distinct().ToList();
        var numbers = units.Select(u => u.Number).Distinct().ToList();
        var found = await (
            from u in db.AcrossTenants<Unit>()
            join b in db.AcrossTenants<Building>() on u.BuildingId equals b.Id
            where b.ProjectId == projectId && codes.Contains(b.Code) && numbers.Contains(u.Number) && u.Status != UnitStatus.NotForSale
            select new { u.Id, b.Code, u.Number }).ToListAsync(ct);
        return [.. found.Where(f => units.Any(u => u.BuildingCode == f.Code && u.Number == f.Number)).Select(f => f.Id)];
    }

    public async Task<LinkTarget?> FindLinkAsync(Guid projectId, string? code, CancellationToken ct) =>
        string.IsNullOrEmpty(code) || await db.ActiveLinks(projectId, code).SingleOrDefaultAsync(ct) is not { } link ? null : new(link.Id, await db.BrokerSeesBuyersAsync(link, ct));

    public async Task<bool> AddOnceAsync(Inquiry inquiry, CancellationToken ct)
    {
        db.Inquiries.Add(inquiry);
        // In the same transaction: a stored inquiry can never miss its place in the CRM queue.
        CrmDelivery? delivery = null;
        if (await db.AcrossTenants<CrmConnection>().AnyAsync(c => c.TenantId == inquiry.TenantId, ct))
            db.CrmDeliveries.Add(delivery = new CrmDelivery(inquiry.TenantId, inquiry.Id, inquiry.CreatedAt));
        try
        {
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateException e) when (e.InnerException is SqlException { Number: UniqueIndexViolation })
        {
            // The only unique index an insert can hit is the submission ID: already stored.
            if (delivery is not null) db.Entry(delivery).State = EntityState.Detached;
            db.Entry(inquiry).State = EntityState.Detached;
            return false;
        }
    }
}
