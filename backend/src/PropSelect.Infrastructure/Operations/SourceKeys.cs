using Microsoft.EntityFrameworkCore;
using PropSelect.Application.Crm;
using PropSelect.Domain.Crm;
using PropSelect.Infrastructure.Persistence;

namespace PropSelect.Infrastructure.Operations;

public sealed record KeyOwner(Guid TenantId, Guid ProjectId);

/// <summary>Finds the project that a system's key belongs to. The only way in without a signed-in person, apart from published projects.</summary>
public sealed class SourceKeys(PropSelectDbContext db)
{
    public async Task<KeyOwner?> FindAsync(string key, CancellationToken ct)
    {
        var hash = UnitFeedService.HashOf(key);
        return await db.AcrossTenants<UnitFeed>().Where(f => f.Kind == FeedKind.System && f.KeyHash == hash && db.Tenants.Any(t => t.Id == f.TenantId && t.IsActive))
            .Select(f => new KeyOwner(f.TenantId, f.ProjectId)).SingleOrDefaultAsync(ct);
    }
}
