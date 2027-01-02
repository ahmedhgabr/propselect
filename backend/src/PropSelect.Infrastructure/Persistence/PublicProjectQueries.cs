using PropSelect.Domain.Crm;
using PropSelect.Application.Masterplans;
using Microsoft.EntityFrameworkCore;
using PropSelect.Application.Projects;
using PropSelect.Domain.Branding;
using PropSelect.Domain.Buildings;
using PropSelect.Domain.Inventory;
using PropSelect.Domain.Masterplans;
using PropSelect.Domain.Privacy;
using PropSelect.Domain.Projects;

namespace PropSelect.Infrastructure.Persistence;

internal sealed class PublicProjectQueries(PropSelectDbContext db, PreviewPass pass) : IPublicProjectQueries
{
    /// <summary>What everyone may see, and the one project whose private preview link the visitor holds.</summary>
    private IQueryable<Project> Visible() => pass.Key is not { Length: > 0 } key ? db.PublishedProjects()
        : db.AcrossTenants<Project>().AsNoTracking().Where(p => db.Tenants.Any(t => t.Id == p.TenantId && t.IsActive) && (p.Status == ProjectStatus.Published || p.PreviewKey == key));

    private bool IsPreview(Project project) => pass.Key is { Length: > 0 } && project.PreviewKey == pass.Key;

    /// <summary>Of a file. The browser asks for it without our page's own address, so a preview's key goes along.</summary>
    private string FileUrl(Project project, string kind, Guid file) => $"/api/v1/public/projects/{project.Slug}/{kind}/{file}{(IsPreview(project) ? $"?preview={pass.Key}" : "")}";

    /// <summary>Buyers get the latest published drawing. A preview also shows a draft, because that is what is being checked.</summary>
    private IQueryable<Masterplan> PlansFor(Project project)
    {
        var drafts = IsPreview(project);
        return db.AcrossTenants<Masterplan>().AsNoTracking().Where(m => m.ProjectId == project.Id && (drafts || m.PublishedAt != null)).OrderByDescending(m => m.PublishedAt == null).ThenByDescending(m => m.Version);
    }

    public async Task<IReadOnlyList<string>> GetAllowedSitesAsync(string slug, CancellationToken ct) =>
        await db.PublishedProjects().Where(p => p.Slug == slug).Select(p => p.AllowedSites).SingleOrDefaultAsync(ct) ?? [];

    public async Task<ProjectView?> GetProjectAsync(string slug, string? via, CancellationToken ct)
    {
        var project = await Visible().SingleOrDefaultAsync(p => p.Slug == slug, ct);
        if (project is null) return null;

        var buildings = await db.AcrossTenants<Building>().AsNoTracking()
            .Where(b => b.ProjectId == project.Id)
            .OrderBy(b => b.SortOrder).ThenBy(b => b.Code)
            .Select(b => new { b.Id, b.Code, b.Name, b.Zone, b.DeliveryYear, b.DeliveryQuarter })
            .ToListAsync(ct);

        var stats = await (
            from u in db.AcrossTenants<Unit>()
            join b in db.AcrossTenants<Building>() on u.BuildingId equals b.Id
            where b.ProjectId == project.Id && u.Status != UnitStatus.NotForSale
            group u by u.BuildingId into g
            select new
            {
                BuildingId = g.Key,
                Total = g.Count(),
                Available = g.Count(u => u.Status == UnitStatus.Available),
                PriceFrom = g.Min(u => u.Status == UnitStatus.Available ? u.Price : null),
                UpdatedAt = g.Max(u => u.UpdatedAt),
            }).ToDictionaryAsync(x => x.BuildingId, ct);

        var plan = await PlansFor(project).FirstOrDefaultAsync(ct);
        MasterplanView? masterplan = null;
        if (plan is not null)
        {
            var codes = buildings.ToDictionary(b => b.Id, b => b.Code);
            var shapes = await db.AcrossTenants<MasterplanShape>().AsNoTracking().Where(s => s.MasterplanId == plan.Id).ToListAsync(ct);
            // Names of zones stay private in a project that doesn't use them.
            var borders = project.ZoneWordEn is null ? [] : await db.AcrossTenants<MasterplanBorder>().AsNoTracking().Where(b => b.MasterplanId == plan.Id).ToListAsync(ct);
            masterplan = new(FileUrl(project, "masterplan", plan.FileId), plan.Width, plan.Height,
                [.. shapes.Select(s => new ShapeView(codes[s.BuildingId], s.Points)).OrderBy(s => s.BuildingCode)],
                [.. borders.Where(b => buildings.Any(x => string.Equals(x.Zone, b.Zone, StringComparison.OrdinalIgnoreCase))).Select(b => new BorderView(b.Zone, b.Points))]);
        }

        var photos = (await PhotosOf(project).ToListAsync(ct)).ConvertAll(p => View(project, p));

        var link = string.IsNullOrEmpty(via) ? null : await db.ActiveLinks(project.Id, via).SingleOrDefaultAsync(ct);

        return new ProjectView(
            project.Slug, project.Name, project.Location, project.CurrencyCode, project.ShowPrices,
            stats.Count == 0 ? null : Later(stats.Values.Max(s => s.UpdatedAt), await LastReadAsync(project.Id, ct)),
            masterplan,
            [.. buildings.Select(b =>
            {
                var s = stats.GetValueOrDefault(b.Id);
                return new BuildingSummary(b.Code, b.Name, s?.Total ?? 0, s?.Available ?? 0, project.ShowPrices ? s?.PriceFrom : null, project.ZoneWordEn is null ? null : b.Zone, Delivery(b.DeliveryYear, b.DeliveryQuarter));
            })], await DeveloperAsync(project, ct), link?.WhatsApp ?? project.WhatsApp,
            DescriptionText.Of(project), photos, DescriptionText.ZoneWordOf(project),
            await PicturesOf(project).Where(p => p.IsProgress).MaxAsync(p => p.TakenOn, ct), await PicturesOf(project).AnyAsync(p => p.SpotId != null, ct), project.MapUrl, project.Nearby,
            link is not null && await db.BrokerSeesBuyersAsync(link, ct) ? link.Name : null);
    }

    /// <summary>When Odoo is in charge, prices that didn't change are still as fresh as the last reading.</summary>
    private Task<DateTime?> LastReadAsync(Guid projectId, CancellationToken ct) =>
        db.AcrossTenants<UnitFeed>().Where(f => f.ProjectId == projectId && f.InCharge).Select(f => f.LastReadAt).SingleOrDefaultAsync(ct);

    private static DateTime Later(DateTime changed, DateTime? read) => read > changed ? read.Value : changed;

    public Task CountPressAsync(string slug, string via, CancellationToken ct) =>
        db.AcrossTenants<SourceLink>().Where(l => l.Code == via && l.IsActive && db.PublishedProjects().Any(p => p.Id == l.ProjectId && p.Slug == slug))
            .ExecuteUpdateAsync(s => s.SetProperty(l => l.Presses, l => l.Presses + 1), ct);

    public async Task<PagePreview?> GetPreviewAsync(string slug, string? buildingCode, string? unitNumber, CancellationToken ct)
    {
        var project = await Visible().SingleOrDefaultAsync(p => p.Slug == slug, ct);
        if (project is null) return null;
        PreviewBuilding? building = null;
        UnitSummary? unit = null;
        if (buildingCode is not null)
        {
            var found = await db.AcrossTenants<Building>().AsNoTracking().SingleOrDefaultAsync(b => b.ProjectId == project.Id && b.Code == buildingCode, ct);
            if (found is null) return null;
            building = new(found.Code, found.Name, project.ZoneName(found.Zone));
            if (unitNumber is not null)
            {
                var row = await PublicUnits().SingleOrDefaultAsync(x => x.Unit.BuildingId == found.Id && x.Unit.Number == unitNumber, ct);
                if (row is null) return null;
                unit = Summarize(row, project);
            }
        }
        var cover = await PhotosOf(project).FirstOrDefaultAsync(ct);
        var developer = await db.Tenants.Where(t => t.Id == project.TenantId).Select(t => t.Name).SingleAsync(ct);
        return new(project.Slug, project.Name, project.Location, DescriptionText.Of(project), developer, cover is null ? null : View(project, cover), building, unit);
    }

    private IQueryable<ProjectPhoto> PicturesOf(Project project) => db.AcrossTenants<ProjectPhoto>().AsNoTracking().Where(p => p.ProjectId == project.Id);

    /// <summary>Of the project itself, or of one building or unit type. Construction progress is apart.</summary>
    private IQueryable<ProjectPhoto> PhotosOf(Project project, Guid? buildingId = null, Guid? unitTypeId = null) =>
        PicturesOf(project).Where(p => !p.IsProgress && p.BuildingId == buildingId && p.UnitTypeId == unitTypeId).OrderBy(p => p.SortOrder).ThenBy(p => p.Id);

    private static IOrderedQueryable<ProjectPhoto> LatestFirst(IQueryable<ProjectPhoto> photos) => photos.OrderByDescending(p => p.TakenOn).ThenBy(p => p.SortOrder).ThenBy(p => p.Id);

    private PhotoView View(Project project, ProjectPhoto p, string? buildingCode = null)
    {
        return new(FileUrl(project, "photos", p.SmallFileId), FileUrl(project, "photos", p.LargeFileId), p.Width, p.Height, p.Kind, p.TakenOn, p is { NoteEn: { } en, NoteAr: { } ar } ? new(en, ar) : null, buildingCode);
    }

    private static DeliveryView? Delivery(int? year, int? quarter) => year is { } y && quarter is { } q ? new(y, q) : null;

    public async Task<ProgressView?> GetProgressAsync(string slug, CancellationToken ct)
    {
        var project = await Visible().SingleOrDefaultAsync(p => p.Slug == slug, ct);
        if (project is null) return null;
        var codes = await db.AcrossTenants<Building>().Where(b => b.ProjectId == project.Id).ToDictionaryAsync(b => b.Id, b => b.Code, ct);
        var pictures = await LatestFirst(PicturesOf(project).Where(p => p.IsProgress || p.SpotId != null)).ToListAsync(ct);
        PhotoView Show(ProjectPhoto p) => View(project, p, p.BuildingId is { } b ? codes[b] : null);
        var spots = await db.AcrossTenants<PhotoSpot>().AsNoTracking().Where(s => s.ProjectId == project.Id).ToListAsync(ct);
        return new([.. pictures.Where(p => p.IsProgress).Select(Show)],
            [.. spots.OrderBy(s => s.Name.En, StringComparer.Ordinal).Select(s => new SpotView(s.Name, s.X, s.Y, s.Direction,
                [.. pictures.Where(p => p.SpotId == s.Id && p.Kind == PhotoKind.Real).OrderBy(p => p.TakenOn).Select(Show)],
                [.. pictures.Where(p => p.SpotId == s.Id && p.Kind != PhotoKind.Real).OrderBy(p => p.SortOrder).Select(Show)])).Where(s => s.Photos.Count + s.Renders.Count > 0)]);
    }

    public async Task<DrawingFile?> GetPhotoFileAsync(string slug, Guid fileId, CancellationToken ct)
    {
        var project = await Visible().SingleOrDefaultAsync(p => p.Slug == slug, ct);
        return project is null ? null
            : await db.AcrossTenants<PlanFile>().Where(f => f.Id == fileId
                && db.AcrossTenants<ProjectPhoto>().Any(p => p.ProjectId == project.Id && (p.SmallFileId == f.Id || p.LargeFileId == f.Id)))
                .Select(f => new DrawingFile(f.ContentType, f.Content)).SingleOrDefaultAsync(ct);
    }

    public async Task<DrawingFile?> GetMasterplanFileAsync(string slug, Guid fileId, CancellationToken ct)
    {
        var project = await Visible().SingleOrDefaultAsync(p => p.Slug == slug, ct);
        if (project is null) return null;
        // Only the drawing on the page now. Drafts and earlier versions stay private.
        var current = await PlansFor(project).Select(m => (Guid?)m.FileId).FirstOrDefaultAsync(ct);
        return current != fileId ? null
            : await db.AcrossTenants<PlanFile>().Where(f => f.Id == fileId).Select(f => new DrawingFile(f.ContentType, f.Content)).SingleAsync(ct);
    }

    public async Task<DrawingFile?> GetFloorPlanFileAsync(string slug, Guid fileId, CancellationToken ct)
    {
        var project = await Visible().SingleOrDefaultAsync(p => p.Slug == slug, ct);
        if (project is null) return null;
        // Only the plan of a unit that buyers can open in this project, or of a floor they can pick one on.
        var shown = await PublicUnits().AnyAsync(x => x.Type.FloorPlanFileId == fileId && x.Unit.ProjectId == project.Id, ct)
            || await ShownShapes().AnyAsync(x => x.Layout.FileId == fileId && x.Unit.ProjectId == project.Id, ct);
        return !shown ? null
            : await db.AcrossTenants<PlanFile>().Where(f => f.Id == fileId).Select(f => new DrawingFile(f.ContentType, f.Content)).SingleOrDefaultAsync(ct);
    }

    public async Task<DrawingFile?> GetLogoFileAsync(string slug, Guid fileId, CancellationToken ct)
    {
        var project = await Visible().SingleOrDefaultAsync(p => p.Slug == slug, ct);
        return project is null ? null
            : await db.AcrossTenants<PlanFile>().Where(f => f.Id == fileId && db.AcrossTenants<Brand>().Any(b => b.TenantId == project.TenantId && b.LogoFileId == f.Id))
                .Select(f => new DrawingFile(f.ContentType, f.Content)).SingleOrDefaultAsync(ct);
    }

    public async Task<BuildingView?> GetBuildingAsync(string slug, string buildingCode, CancellationToken ct)
    {
        var project = await Visible().SingleOrDefaultAsync(p => p.Slug == slug, ct);
        if (project is null) return null;
        var building = await db.AcrossTenants<Building>().AsNoTracking().SingleOrDefaultAsync(b => b.ProjectId == project.Id && b.Code == buildingCode, ct);
        if (building is null) return null;

        var plans = await PlansAsync(project, ct);
        var planPrices = await PlanPricesAsync(project, plans, building.Id, ct);
        var units = (await PublicUnits().Where(x => x.Unit.BuildingId == building.Id).ToListAsync(ct))
            .Select(x => Summarize(x, project) with { PlanPrices = planPrices.GetValueOrDefault(x.Unit.Id) })
            .OrderBy(u => u.Floor).ThenBy(u => u.Number, StringComparer.Ordinal).ToList();

        return new BuildingView(building.Code, building.Name, project.ZoneName(building.Zone), project.CurrencyCode, project.ShowPrices,
            [.. units.Where(u => u.Floor is not null).Select(u => u.Floor!.Value).Distinct().Order()], units,
            [.. (await ShownShapes().Where(x => x.Unit.BuildingId == building.Id).ToListAsync(ct)).GroupBy(x => x.Layout.Id).Select(g =>
            {
                var l = g.First().Layout;
                return new FloorDrawingView(l.Floor, FileUrl(project, "floor-plans", l.FileId), l.Width, l.Height,
                    [.. g.Select(x => new UnitShapeView(x.Unit.Number, x.Shape.Points)).OrderBy(s => s.UnitNumber, StringComparer.Ordinal)]);
            }).OrderBy(d => d.Floor)], Terms(project, plans), Delivery(building.DeliveryYear, building.DeliveryQuarter),
            (await PhotosOf(project, building.Id).ToListAsync(ct)).ConvertAll(p => View(project, p)),
            (await LatestFirst(PicturesOf(project).Where(p => p.IsProgress && p.BuildingId == building.Id)).ToListAsync(ct)).ConvertAll(p => View(project, p)));
    }

    public async Task<UnitListView?> GetUnitsAsync(string slug, CancellationToken ct)
    {
        var project = await Visible().SingleOrDefaultAsync(p => p.Slug == slug, ct);
        if (project is null) return null;
        // Only the columns needed: loading each unit's type would repeat its rooms thousands of times.
        var rows = await (
            from x in PublicUnits()
            join b in db.AcrossTenants<Building>() on x.Unit.BuildingId equals b.Id
            where x.Unit.ProjectId == project.Id
            orderby b.SortOrder, b.Code, x.Floor, x.Unit.Number
            select new { x.Unit.Id, b.Code, x.Unit.Number, x.Floor, x.Unit.UnitTypeId, x.Unit.Area, x.Unit.Bedrooms, x.Unit.Bathrooms, x.Unit.Status, x.Unit.Price, x.Unit.Finishing }).ToListAsync(ct);
        var names = await db.AcrossTenants<UnitType>().AsNoTracking().Where(t => t.ProjectId == project.Id)
            .Select(t => new { t.Id, t.Name }).ToDictionaryAsync(t => t.Id, t => t.Name, ct);
        // Only types in use: the others may belong to units that are not public.
        var types = rows.Select(r => r.UnitTypeId).Distinct().ToList();
        var position = types.Index().ToDictionary(x => x.Item, x => x.Index);
        var plans = await PlansAsync(project, ct);
        var planPrices = await PlanPricesAsync(project, plans, null, ct);
        return new([.. types.Select(id => names[id])], Terms(project, plans),
            [.. rows.Select(r => new ListedUnit(r.Code, r.Number, r.Floor, position[r.UnitTypeId], r.Area, r.Bedrooms, r.Bathrooms, r.Status, PublicPrice(project, r.Status, r.Price), planPrices.GetValueOrDefault(r.Id), r.Finishing))]);
    }

    public async Task<UnitView?> GetUnitAsync(string slug, string buildingCode, string unitNumber, CancellationToken ct)
    {
        var project = await Visible().SingleOrDefaultAsync(p => p.Slug == slug, ct);
        if (project is null) return null;
        var building = await db.AcrossTenants<Building>().AsNoTracking().SingleOrDefaultAsync(b => b.ProjectId == project.Id && b.Code == buildingCode, ct);
        if (building is null) return null;
        var row = await PublicUnits().SingleOrDefaultAsync(x => x.Unit.BuildingId == building.Id && x.Unit.Number == unitNumber, ct);
        if (row is null) return null;

        var summary = Summarize(row, project);
        IReadOnlyList<PaymentOption> options = [];
        if (ShowsPrice(project, row.Unit.Status))
        {
            var own = await db.AcrossTenants<PaymentPlanPrice>().Where(p => p.UnitId == row.Unit.Id).ToDictionaryAsync(p => p.PaymentPlanId, p => p.Price, ct);
            options = [.. from p in await PlansAsync(project, ct)
                          let price = !p.HasOwnPrices ? summary.Price : own.TryGetValue(p.Id, out var found) ? found : null
                          where price is not null
                          let q = p.Quote(price.Value)
                          select new PaymentOption(p.DownPaymentPercent, p.Years, price.Value, q.DownPayment, q.InstallmentCount, q.Installment)];
        }

        return new UnitView(summary, building.Code, building.Name, project.ZoneName(building.Zone), project.CurrencyCode, project.ShowPrices,
            row.Type.FloorPlanFileId is { } plan ? FileUrl(project, "floor-plans", plan) : row.Type.FloorPlanUrl, row.Type.Rooms, Later(row.Unit.UpdatedAt, await LastReadAsync(project.Id, ct)), options, await DeveloperAsync(project, ct),
            Delivery(building.DeliveryYear, building.DeliveryQuarter), (await PhotosOf(project, null, row.Type.Id).ToListAsync(ct)).ConvertAll(p => View(project, p)));
    }

    private async Task<DeveloperView> DeveloperAsync(Project project, CancellationToken ct)
    {
        var x = await db.Tenants.Where(t => t.Id == project.TenantId).Select(t => new
        {
            t.Name,
            PolicyUrl = db.AcrossTenants<PrivacySettings>().Where(p => p.TenantId == t.Id).Select(p => p.PolicyUrl).SingleOrDefault(),
            Brand = db.AcrossTenants<Brand>().Where(b => b.TenantId == t.Id).Select(b => new { b.LogoFileId, b.Color }).SingleOrDefault(),
        }).SingleAsync(ct);
        return new(x.Name, x.PolicyUrl, x.Brand?.LogoFileId is { } logo ? FileUrl(project, "logo", logo) : null, x.Brand?.Color);
    }

    private sealed class ShapeRow
    {
        public required FloorLayout Layout { get; init; }
        public required FloorLayoutShape Shape { get; init; }
        public required Unit Unit { get; init; }
    }

    /// <summary>Shapes on floors that are shown to buyers, of units that are for sale and still on that floor.</summary>
    private IQueryable<ShapeRow> ShownShapes() =>
        from s in db.AcrossTenants<FloorLayoutShape>().AsNoTracking()
        join l in db.AcrossTenants<FloorLayout>().AsNoTracking() on s.FloorLayoutId equals l.Id
        join u in db.AcrossTenants<Unit>().AsNoTracking() on s.UnitId equals u.Id
        join f in db.AcrossTenants<Floor>().AsNoTracking() on u.FloorId equals f.Id
        where l.IsVisible && f.Number == l.Floor && u.Status != UnitStatus.NotForSale
        select new ShapeRow { Layout = l, Shape = s, Unit = u };

    private sealed class UnitRow
    {
        public required Unit Unit { get; init; }
        public required UnitType Type { get; init; }
        public required int? Floor { get; init; }
    }

    private IQueryable<UnitRow> PublicUnits() =>
        from u in db.AcrossTenants<Unit>().AsNoTracking()
        join t in db.AcrossTenants<UnitType>().AsNoTracking() on u.UnitTypeId equals t.Id
        join f in db.AcrossTenants<Floor>().AsNoTracking() on u.FloorId equals f.Id into floors
        from f in floors.DefaultIfEmpty()
        where u.Status != UnitStatus.NotForSale
        select new UnitRow { Unit = u, Type = t, Floor = (int?)f.Number };

    private static UnitSummary Summarize(UnitRow x, Project project) => new(
        x.Unit.Number, x.Floor, x.Type.Name, x.Unit.Area, x.Unit.Bedrooms, x.Unit.Bathrooms, x.Unit.Status,
        PublicPrice(project, x.Unit.Status, x.Unit.Price), Finishing: x.Unit.Finishing);

    private static bool ShowsPrice(Project project, UnitStatus status) => project.ShowPrices && status == UnitStatus.Available;

    private static decimal? PublicPrice(Project project, UnitStatus status, decimal? price) => ShowsPrice(project, status) ? price : null;

    private Task<List<PaymentPlan>> PlansAsync(Project project, CancellationToken ct) =>
        db.AcrossTenants<PaymentPlan>().AsNoTracking().Where(p => p.ProjectId == project.Id).OrderBy(p => p.SortOrder).ToListAsync(ct);

    private static IReadOnlyList<PlanTerms> Terms(Project project, List<PaymentPlan> plans) =>
        project.ShowPrices ? plans.ConvertAll(PlanTerms.Of) : [];

    /// <summary>Of units whose price buyers may see, in the order of the plans that have their own prices.</summary>
    private async Task<Dictionary<Guid, IReadOnlyList<decimal?>>> PlanPricesAsync(Project project, List<PaymentPlan> plans, Guid? buildingId, CancellationToken ct)
    {
        var position = plans.Where(p => p.HasOwnPrices).Index().ToDictionary(p => p.Item.Id, p => p.Index);
        if (position.Count == 0 || !project.ShowPrices) return [];
        var prices = await (
            from p in db.AcrossTenants<PaymentPlanPrice>()
            join u in db.AcrossTenants<Unit>() on p.UnitId equals u.Id
            where p.ProjectId == project.Id && u.Status == UnitStatus.Available && (buildingId == null || u.BuildingId == buildingId)
            select new { p.UnitId, p.PaymentPlanId, p.Price }).ToListAsync(ct);
        return prices.GroupBy(p => p.UnitId).ToDictionary(g => g.Key, g =>
        {
            var row = new decimal?[position.Count];
            foreach (var p in g) row[position[p.PaymentPlanId]] = p.Price;
            return (IReadOnlyList<decimal?>)row;
        });
    }
}

internal static class PublishedProjectFilter
{
    /// <summary>The only way anonymous requests may reach a project.</summary>
    public static IQueryable<Project> PublishedProjects(this PropSelectDbContext db) =>
        db.AcrossTenants<Project>().AsNoTracking().Where(p =>
            p.Status == ProjectStatus.Published && db.Tenants.Any(t => t.Id == p.TenantId && t.IsActive));
}
