using Microsoft.EntityFrameworkCore;
using PropSelect.Application.Common;
using PropSelect.Domain.Common;
using PropSelect.Domain.Identity;
using PropSelect.Domain.Inquiries;
using PropSelect.Domain.Inventory;
using PropSelect.Domain.Projects;

namespace PropSelect.Application.Projects;

public sealed record ProjectInput(
    string? Code, string? Slug, string? NameEn, string? NameAr, string? LocationEn, string? LocationAr,
    string? Currency, bool ShowPrices, string? WhatsApp, string? DescriptionEn, string? DescriptionAr, string? ZoneWordEn, string? ZoneWordAr, string? Version);

/// <summary>Minutes are by car.</summary>
public sealed record LocationInput(string? MapUrl, IReadOnlyList<PlaceInput>? Nearby);
public sealed record PlaceInput(string? NameEn, string? NameAr, int? Minutes);

public sealed record ProjectListItem(Guid Id, string Code, LocalizedText Name, ProjectStatus Status, int Units, int Available, PlanPicture? Plan);

/// <summary>The masterplan buyers see or, before the first one is published, the draft.</summary>
public sealed record PlanPicture(Guid FileId, int Width, int Height);

/// <param name="Domain">The developer's own address, once it works.</param>
public sealed record ProjectDetails(
    Guid Id, string Code, string Slug, LocalizedText Name, LocalizedText Location, string Currency,
    bool ShowPrices, string? WhatsApp, DescriptionText? Description, ProjectStatus Status, string Version,
    IReadOnlyList<BuildingItem> Buildings, IReadOnlyList<PaymentPlanItem> PaymentPlans, IReadOnlyList<PhotoItem> Photos, DescriptionText? ZoneWord, PlanPicture? Plan, IReadOnlyList<SpotItem> Spots, string? MapUrl, IReadOnlyList<NearbyPlace> Nearby, string? Domain);

public sealed record BuildingItem(Guid Id, string Code, LocalizedText Name, int SortOrder, int? LowestFloor, int? HighestFloor, int Units, int Available, string? Zone, int? DeliveryYear, int? DeliveryQuarter);
public sealed record PhotoItem(
    Guid Id, Guid SmallFileId, int Width, int Height, PhotoKind? Kind, DateOnly? TakenOn, bool IsProgress, Guid? BuildingId, Guid? UnitTypeId, Guid? SpotId, string? NoteEn, string? NoteAr);
public sealed record SpotItem(Guid Id, LocalizedText Name, double? X, double? Y, int? Direction);
/// <param name="PricedUnits">How many units its own price list covers. Empty for a plan on the main prices.</param>
public sealed record PaymentPlanItem(Guid Id, decimal DownPaymentPercent, int Years, int? PricedUnits);
public sealed record PaymentPlanInput(decimal? DownPaymentPercent, int? Years, bool OwnPrices);

public sealed class ProjectService(IAppDb db, ITenantContext context)
{
    public static readonly string[] Currencies = ["EGP", "USD", "EUR", "SAR", "AED"];

    public async Task<IReadOnlyList<ProjectListItem>> ListAsync(CancellationToken ct)
    {
        context.Demand(Permission.View);
        return await db.Projects.AsNoTracking().OrderBy(p => p.Code)
            .Select(p => new ProjectListItem(p.Id, p.Code, p.Name, p.Status,
                db.Units.Count(u => db.Buildings.Any(b => b.Id == u.BuildingId && b.ProjectId == p.Id)),
                db.Units.Count(u => u.Status == UnitStatus.Available && db.Buildings.Any(b => b.Id == u.BuildingId && b.ProjectId == p.Id)),
                db.Masterplans.Where(m => m.ProjectId == p.Id).OrderBy(m => m.PublishedAt == null).ThenByDescending(m => m.Version)
                    .Select(m => new PlanPicture(m.FileId, m.Width, m.Height)).FirstOrDefault()))
            .ToListAsync(ct);
    }

    public async Task<ProjectDetails> GetAsync(Guid id, CancellationToken ct)
    {
        context.Demand(Permission.View);
        var p = await db.Projects.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException();
        var buildings = await db.Buildings.AsNoTracking().Where(b => b.ProjectId == id)
            .OrderBy(b => b.SortOrder).ThenBy(b => b.Code)
            .Select(b => new BuildingItem(b.Id, b.Code, b.Name, b.SortOrder,
                db.Floors.Where(f => f.BuildingId == b.Id).Min(f => (int?)f.Number),
                db.Floors.Where(f => f.BuildingId == b.Id).Max(f => (int?)f.Number),
                db.Units.Count(u => u.BuildingId == b.Id),
                db.Units.Count(u => u.BuildingId == b.Id && u.Status == UnitStatus.Available), b.Zone, b.DeliveryYear, b.DeliveryQuarter))
            .ToListAsync(ct);
        var plans = await db.PaymentPlans.AsNoTracking().Where(x => x.ProjectId == id).OrderBy(x => x.SortOrder)
            .Select(x => new PaymentPlanItem(x.Id, x.DownPaymentPercent, x.Years, x.HasOwnPrices ? db.PaymentPlanPrices.Count(y => y.PaymentPlanId == x.Id) : null)).ToListAsync(ct);
        var photos = await db.ProjectPhotos.AsNoTracking().Where(x => x.ProjectId == id).OrderBy(x => x.SortOrder).ThenBy(x => x.Id)
            .Select(x => new PhotoItem(x.Id, x.SmallFileId, x.Width, x.Height, x.Kind, x.TakenOn, x.IsProgress, x.BuildingId, x.UnitTypeId, x.SpotId, x.NoteEn, x.NoteAr)).ToListAsync(ct);
        var spots = await db.PhotoSpots.AsNoTracking().Where(s => s.ProjectId == id).OrderBy(s => s.Name.En).ThenBy(s => s.Id)
            .Select(s => new SpotItem(s.Id, s.Name, s.X, s.Y, s.Direction)).ToListAsync(ct);
        var plan = await db.Masterplans.AsNoTracking().Where(m => m.ProjectId == id).OrderBy(m => m.PublishedAt == null).ThenByDescending(m => m.Version)
            .Select(m => new PlanPicture(m.FileId, m.Width, m.Height)).FirstOrDefaultAsync(ct);
        return new(p.Id, p.Code, p.Slug, p.Name, p.Location, p.CurrencyCode, p.ShowPrices, p.WhatsApp, DescriptionText.Of(p), p.Status,
            Convert.ToBase64String(p.RowVersion), buildings, plans, photos, DescriptionText.ZoneWordOf(p), plan, spots, p.MapUrl, p.Nearby, p.DomainCheckedAt is null ? null : p.Domain);
    }

    public async Task<Guid> CreateAsync(ProjectInput input, CancellationToken ct)
    {
        var tenantId = context.Demand(Permission.ManageProjects);
        Validate(input);
        var project = new Project(tenantId, input.Code!, input.Slug!, new(input.NameEn!, input.NameAr!),
            new(input.LocationEn!, input.LocationAr!), input.Currency!, input.ShowPrices);
        project.SetWhatsApp(input.WhatsApp);
        project.Describe(input.DescriptionEn, input.DescriptionAr);
        project.NameZones(input.ZoneWordEn, input.ZoneWordAr);
        db.Projects.Add(project);
        await db.SaveAsync(ct);
        return project.Id;
    }

    public async Task UpdateAsync(Guid id, ProjectInput input, CancellationToken ct)
    {
        context.Demand(Permission.ManageProjects);
        Validate(input);
        var project = await FindAsync(id, ct);
        db.ExpectVersion(project, input.Version);
        project.Update(input.Code!, input.Slug!, new(input.NameEn!, input.NameAr!),
            new(input.LocationEn!, input.LocationAr!), input.Currency!, input.ShowPrices);
        project.SetWhatsApp(input.WhatsApp);
        project.Describe(input.DescriptionEn, input.DescriptionAr);
        project.NameZones(input.ZoneWordEn, input.ZoneWordAr);
        await db.SaveAsync(ct);
    }

    /// <summary>Replaces the map link and the whole list of places, in the order buyers see it.</summary>
    public async Task LocateAsync(Guid id, LocationInput input, CancellationToken ct)
    {
        context.Demand(Permission.ManageProjects);
        var (url, places) = (input.MapUrl?.Trim(), input.Nearby ?? []);
        var check = new Check()
            .That("mapUrl", string.IsNullOrEmpty(url) || (Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == "https"), "httpsNeeded")
            .That("mapUrl", url is not { Length: > Project.MaxMapUrl }, "tooLong")
            .That("nearby", places.Count <= Project.MaxPlaces, "tooManyPlaces");
        for (var i = 0; i < Math.Min(places.Count, Project.MaxPlaces); i++)
            check.Text($"nearby.{i}.nameEn", places[i].NameEn, NearbyPlace.MaxName).Text($"nearby.{i}.nameAr", places[i].NameAr, NearbyPlace.MaxName)
                .That($"nearby.{i}.minutes", places[i].Minutes is not null, "required").That($"nearby.{i}.minutes", NearbyPlace.ValidMinutes(places[i].Minutes));
        check.Throw();
        (await FindAsync(id, ct)).Locate(url, [.. places.Select(p => new NearbyPlace(p.NameEn!, p.NameAr!, p.Minutes!.Value))]);
        await db.SaveAsync(ct);
    }

    public async Task SetPublishedAsync(Guid id, bool published, CancellationToken ct)
    {
        context.Demand(Permission.ManageProjects);
        var project = await FindAsync(id, ct);
        if (published)
        {
            var hasUnits = await db.Units.AnyAsync(u => u.Status != UnitStatus.NotForSale
                && db.Buildings.Any(b => b.Id == u.BuildingId && b.ProjectId == id), ct);
            if (!hasUnits) throw new ConflictException("noUnits");
            project.Publish();
        }
        else project.Unpublish();
        await db.SaveAsync(ct);
    }

    public async Task AddPaymentPlanAsync(Guid projectId, PaymentPlanInput input, CancellationToken ct)
    {
        var tenantId = context.Demand(Permission.ManageProjects);
        new Check()
            .That("downPaymentPercent", input.DownPaymentPercent is >= 0 and < 100)
            .That("years", input.Years is >= 1 and <= 30)
            .Throw();
        await FindAsync(projectId, ct);
        var others = await db.PaymentPlans.AsNoTracking().Where(p => p.ProjectId == projectId).ToListAsync(ct);
        // Buyers, and the columns of an Excel file, tell plans apart by these two.
        new Check().That("years", !others.Any(p => p.DownPaymentPercent == input.DownPaymentPercent && p.Years == input.Years), "taken").Throw();
        db.PaymentPlans.Add(new PaymentPlan(tenantId, projectId, input.DownPaymentPercent!.Value, input.Years!.Value, others.Select(p => p.SortOrder).DefaultIfEmpty().Max() + 1, input.OwnPrices));
        await db.SaveAsync(ct);
    }

    public async Task DeletePaymentPlanAsync(Guid id, CancellationToken ct)
    {
        context.Demand(Permission.ManageProjects);
        db.PaymentPlans.Remove(await db.PaymentPlans.SingleOrDefaultAsync(p => p.Id == id, ct) ?? throw new NotFoundException());
        await db.SaveAsync(ct);
    }

    private async Task<Project> FindAsync(Guid id, CancellationToken ct) =>
        await db.Projects.SingleOrDefaultAsync(p => p.Id == id, ct) ?? throw new NotFoundException();

    private static void Validate(ProjectInput input)
    {
        var check = new Check();
        // One language alone would leave the other page without a description, unnoticed.
        if (!string.IsNullOrWhiteSpace(input.DescriptionEn) || !string.IsNullOrWhiteSpace(input.DescriptionAr))
            check.Text("descriptionEn", input.DescriptionEn, Project.MaxDescription).Text("descriptionAr", input.DescriptionAr, Project.MaxDescription);
        if (!string.IsNullOrWhiteSpace(input.ZoneWordEn) || !string.IsNullOrWhiteSpace(input.ZoneWordAr))
            check.Text("zoneWordEn", input.ZoneWordEn, Project.MaxZoneWord).Text("zoneWordAr", input.ZoneWordAr, Project.MaxZoneWord);
        check
            .Code("code", input.Code).Code("slug", input.Slug)
            .Text("nameEn", input.NameEn).Text("nameAr", input.NameAr)
            .Text("locationEn", input.LocationEn).Text("locationAr", input.LocationAr)
            .That("currency", Currencies.Contains(input.Currency))
            .That("whatsApp", string.IsNullOrWhiteSpace(input.WhatsApp) || PhoneNumber.TryNormalize(input.WhatsApp, out _), "phone")
            .Throw();
    }
}
