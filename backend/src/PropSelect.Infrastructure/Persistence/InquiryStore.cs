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
