using Microsoft.EntityFrameworkCore;
using PropSelect.Application.Common;
using PropSelect.Application.Masterplans;
using PropSelect.Domain.Branding;
using PropSelect.Domain.Identity;
using PropSelect.Domain.Masterplans;

namespace PropSelect.Application.Branding;

public sealed record BrandDetails(Guid? LogoFileId, string? Color);
public sealed record ColorInput(string? Color);
public sealed record UploadedLogo(bool PartsLeftOut);

/// <summary>The logo and main colour on all of a developer's public pages. Buyers see a change straight away.</summary>
public sealed class BrandService(IAppDb db, ITenantContext context, IPlanDrawings drawings)
{
    public async Task<BrandDetails> GetAsync(CancellationToken ct)
    {
        context.Demand(Permission.ManageBrand);
        return await db.Brands.AsNoTracking().Select(b => new BrandDetails(b.LogoFileId, b.Color)).SingleOrDefaultAsync(ct) ?? new(null, null);
    }

    public async Task<DrawingFile> GetLogoAsync(Guid fileId, CancellationToken ct)
    {
        context.Demand(Permission.ManageBrand);
        return await db.PlanFiles.AsNoTracking().Where(f => f.Id == fileId && db.Brands.Any(b => b.LogoFileId == f.Id))
            .Select(f => new DrawingFile(f.ContentType, f.Content)).SingleOrDefaultAsync(ct) ?? throw new NotFoundException();
    }

    public async Task SetColorAsync(string? color, CancellationToken ct)
    {
        var tenantId = context.Demand(Permission.ManageBrand);
        new Check().That("color", color is null || Brand.IsColor(color)).Throw();
        (await FindOrAddAsync(tenantId, ct)).SetColor(color);
        await db.SaveAsync(ct);
    }

    public async Task<UploadedLogo> SetLogoAsync(byte[] file, CancellationToken ct)
    {
        var tenantId = context.Demand(Permission.ManageBrand);
        var drawing = drawings.ReadLogo(file);
        var stored = new PlanFile(tenantId, drawing.ContentType, drawing.Content);
        db.PlanFiles.Add(stored);
        (await FindOrAddAsync(tenantId, ct)).SetLogo(stored.Id);
        await db.SaveAsync(ct);
        await db.DeleteUnusedPlanFilesAsync(ct);
        return new(drawing.PartsLeftOut);
    }

    public async Task RemoveLogoAsync(CancellationToken ct)
    {
        var tenantId = context.Demand(Permission.ManageBrand);
        (await FindOrAddAsync(tenantId, ct)).SetLogo(null);
        await db.SaveAsync(ct);
        await db.DeleteUnusedPlanFilesAsync(ct);
    }

    private async Task<Brand> FindOrAddAsync(Guid tenantId, CancellationToken ct)
    {
        if (await db.Brands.SingleOrDefaultAsync(ct) is { } brand) return brand;
        db.Brands.Add(brand = new Brand(tenantId));
        return brand;
    }
}
