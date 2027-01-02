using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using PropSelect.Application.Common;
using PropSelect.Domain.Auditing;
using PropSelect.Domain.Branding;
using PropSelect.Domain.Brokers;
using PropSelect.Domain.Buildings;
using PropSelect.Domain.Common;
using PropSelect.Domain.Crm;
using PropSelect.Domain.Identity;
using PropSelect.Domain.Inquiries;
using PropSelect.Domain.Inventory;
using PropSelect.Domain.Masterplans;
using PropSelect.Domain.Privacy;
using PropSelect.Domain.Projects;
using PropSelect.Infrastructure.Identity;

namespace PropSelect.Infrastructure.Persistence;

public sealed class PropSelectDbContext(DbContextOptions<PropSelectDbContext> options, ITenantContext tenant)
    : IdentityUserContext<AppUser, Guid>(options), IAppDb
{
    public const string TenantFilter = "Tenant";

    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<Membership> Memberships => Set<Membership>();
    public DbSet<Invitation> Invitations => Set<Invitation>();
    public DbSet<Project> Projects => Set<Project>();
    public DbSet<ProjectPhoto> ProjectPhotos => Set<ProjectPhoto>();
    public DbSet<PhotoSpot> PhotoSpots => Set<PhotoSpot>();
    public DbSet<PaymentPlan> PaymentPlans => Set<PaymentPlan>();
    public DbSet<PaymentPlanPrice> PaymentPlanPrices => Set<PaymentPlanPrice>();
    public DbSet<Building> Buildings => Set<Building>();
    public DbSet<Floor> Floors => Set<Floor>();
    public DbSet<FloorLayout> FloorLayouts => Set<FloorLayout>();
    public DbSet<FloorLayoutShape> FloorLayoutShapes => Set<FloorLayoutShape>();
    public DbSet<UnitType> UnitTypes => Set<UnitType>();
    public DbSet<Unit> Units => Set<Unit>();
    public DbSet<Reservation> Reservations => Set<Reservation>();
    public DbSet<SourceLink> SourceLinks => Set<SourceLink>();
    public DbSet<BrokerAccess> BrokerAccesses => Set<BrokerAccess>();
    public DbSet<ReservationAsk> ReservationAsks => Set<ReservationAsk>();
    public DbSet<UnitFeed> UnitFeeds => Set<UnitFeed>();
    public DbSet<UnitDelivery> UnitDeliveries => Set<UnitDelivery>();
    public DbSet<PriceChange> PriceChanges => Set<PriceChange>();
    public DbSet<PlanFile> PlanFiles => Set<PlanFile>();
    public DbSet<Masterplan> Masterplans => Set<Masterplan>();
    public DbSet<MasterplanShape> MasterplanShapes => Set<MasterplanShape>();
    public DbSet<MasterplanBorder> MasterplanBorders => Set<MasterplanBorder>();
    public DbSet<Inquiry> Inquiries => Set<Inquiry>();
    public DbSet<InquiryUnit> InquiryUnits => Set<InquiryUnit>();
    public DbSet<CrmConnection> CrmConnections => Set<CrmConnection>();
    public DbSet<CrmDelivery> CrmDeliveries => Set<CrmDelivery>();
    public DbSet<PrivacySettings> PrivacySettings => Set<PrivacySettings>();
    public DbSet<Brand> Brands => Set<Brand>();
    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();

    /// <summary>Read by the query filters. Empty matches nothing, so forgetting to enter a workspace returns no rows.</summary>
    private Guid? CurrentTenantId => tenant.TenantId;

    /// <summary>Every workspace's rows. Only for anonymous public pages, sign-in, setup and background jobs, which apply their own rules.</summary>
    internal IQueryable<T> AcrossTenants<T>() where T : class, ITenantOwned => Set<T>().IgnoreQueryFilters([TenantFilter]);

    /// <summary>What a code in a public address stands for. One that is switched off counts as none.</summary>
    internal IQueryable<SourceLink> ActiveLinks(Guid projectId, string code) =>
        AcrossTenants<SourceLink>().AsNoTracking().Where(l => l.ProjectId == projectId && l.Code == code && l.IsActive);

    /// <summary>Whether the link is a broker's who may see the buyers it brings.</summary>
    internal Task<bool> BrokerSeesBuyersAsync(SourceLink link, CancellationToken ct) =>
        AcrossTenants<BrokerAccess>().AnyAsync(a => a.ProjectId == link.ProjectId && a.BrokerId == link.BrokerId && a.SeeBuyers, ct);

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.ApplyConfigurationsFromAssembly(typeof(PropSelectDbContext).Assembly);

        var addFilter = typeof(PropSelectDbContext).GetMethod(nameof(AddTenantFilter), System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        foreach (var type in builder.Model.GetEntityTypes().Select(t => t.ClrType).Where(typeof(ITenantOwned).IsAssignableFrom).ToList())
            addFilter.MakeGenericMethod(type).Invoke(this, [builder]);
    }

    private void AddTenantFilter<T>(ModelBuilder builder) where T : class, ITenantOwned =>
        builder.Entity<T>().HasQueryFilter(TenantFilter, x => x.TenantId == CurrentTenantId);

    protected override void ConfigureConventions(ModelConfigurationBuilder conventions) =>
        conventions.Properties<DateTime>().HaveConversion<UtcConverter>();

    /// <summary>datetime2 has no time zone; mark values read back as UTC so JSON carries it.</summary>
    private sealed class UtcConverter() : ValueConverter<DateTime, DateTime>(
        v => v, v => DateTime.SpecifyKind(v, DateTimeKind.Utc));

    void IAppDb.ExpectVersion(object entity, string? version)
    {
        var bytes = new byte[8];
        if (version is null || !Convert.TryFromBase64String(version, bytes, out var length) || length != bytes.Length)
            throw new InvalidInputException("version", "required");
        Entry(entity).Property("RowVersion").OriginalValue = bytes;
    }

    private readonly List<Func<Guid, Guid?, AuditEntry>> _historyNotes = [];

    void IAppDb.AddHistoryNote(string entityType, Guid entityId, string label, Dictionary<string, string?[]> details) =>
        _historyNotes.Add((tenantId, userId) => new(tenantId, userId, AuditAction.Created, entityType, entityId, label, JsonSerializer.Serialize(details), DateTime.UtcNow));

    async Task IAppDb.SaveAsync(CancellationToken ct)
    {
        try
        {
            await SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ConflictException("changed");
        }
        catch (DbUpdateException e) when (e.InnerException is SqlException { Number: 2601 or 2627 } sql)
        {
            throw UniqueFields.FirstOrDefault(x => sql.Message.Contains(x.Index)) is (not null, var field)
                ? new InvalidInputException(field, "taken")
                : new ConflictException("changed");
        }
        catch (DbUpdateException e) when (e.InnerException is SqlException { Number: 547 })
        {
            throw new ConflictException("inUse");
        }
    }

    private static readonly (string Index, string Field)[] UniqueFields =
    [
        ("IX_Projects_Slug", "slug"),
        ("IX_Projects_Domain", "domain"),
        ("IX_Projects_TenantId_Code", "code"),
        ("IX_Buildings_ProjectId_Code", "code"),
        ("IX_Units_BuildingId_Number", "number"),
    ];

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken ct = default)
    {
        ChangeTracker.DetectChanges();
        if (tenant.TenantId is { } tenantId)
        {
            var changes = ChangeTracker.Entries<ITenantOwned>()
                .Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted).ToList();
            if (changes.Any(e => e.Entity.TenantId != tenantId))
                throw new InvalidOperationException("Refused to save a record of another workspace.");
            AuditEntries.AddRange(changes.Where(e => e.Entity is IAudited).Select(e => Describe(e, tenantId, tenant.UserId)).OfType<AuditEntry>().ToList());
            AuditEntries.AddRange(_historyNotes.Select(note => note(tenantId, tenant.UserId))); // Last, so a summary tops its details.
            _historyNotes.Clear();
        }
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, ct);
    }

    private static AuditEntry? Describe(EntityEntry<ITenantOwned> entry, Guid tenantId, Guid? userId)
    {
        string? changes = null;
        var record = (IAudited)entry.Entity;
        if (entry.State == EntityState.Modified)
        {
            var changed = entry.Properties.Select(p => (p.Metadata.Name, Property: p))
                .Concat(entry.ComplexProperties.SelectMany(c => c.Properties.Select(p => (Name: c.Metadata.Name + p.Metadata.Name, Property: p))))
                .Where(x => x.Property.IsModified && x.Name is not ("RowVersion" or "UpdatedAt") && !record.HiddenFromHistory.Contains(x.Name) && !Same(x.Property.OriginalValue, x.Property.CurrentValue))
                .ToDictionary(x => x.Name, x => new[] { Format(x.Property.OriginalValue), Format(x.Property.CurrentValue) });
            if (changed.Count == 0) return null;
            changes = JsonSerializer.Serialize(changed);
        }
        var action = entry.State switch
        {
            EntityState.Added => AuditAction.Created,
            EntityState.Deleted => AuditAction.Deleted,
            _ => AuditAction.Updated,
        };
        return new AuditEntry(tenantId, userId, action, entry.Metadata.ClrType.Name, entry.Entity.Id, record.AuditLabel, changes, DateTime.UtcNow);
    }

    private static bool Same(object? before, object? after) =>
        (before, after) switch
        {
            (IReadOnlyList<Room> x, IReadOnlyList<Room> y) => x.SequenceEqual(y),
            (IReadOnlyList<NearbyPlace> x, IReadOnlyList<NearbyPlace> y) => x.SequenceEqual(y),
            _ => Equals(before, after),
        };

    private static string? Format(object? value) => value switch
    {
        decimal d => d.ToString("0.##", CultureInfo.InvariantCulture),
        IReadOnlyList<Room> { Count: 0 } => null,
        IReadOnlyList<Room> rooms => string.Join(", ", rooms.Select(r => $"{r.NameEn} {Format(r.Area)}")),
        IReadOnlyList<NearbyPlace> { Count: 0 } => null,
        IReadOnlyList<NearbyPlace> places => string.Join(", ", places.Select(p => $"{p.NameEn} {p.Minutes}")),
        _ => Convert.ToString(value, CultureInfo.InvariantCulture),
    };
}
