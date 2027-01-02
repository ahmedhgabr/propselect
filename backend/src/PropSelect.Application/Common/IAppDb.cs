using Microsoft.EntityFrameworkCore;
using PropSelect.Domain.Auditing;
using PropSelect.Domain.Branding;
using PropSelect.Domain.Brokers;
using PropSelect.Domain.Buildings;
using PropSelect.Domain.Crm;
using PropSelect.Domain.Identity;
using PropSelect.Domain.Inquiries;
using PropSelect.Domain.Inventory;
using PropSelect.Domain.Masterplans;
using PropSelect.Domain.Privacy;
using PropSelect.Domain.Projects;

namespace PropSelect.Application.Common;

/// <summary>Data of the current workspace. Records of other workspaces are filtered out.</summary>
public interface IAppDb
{
    DbSet<Project> Projects { get; }
    DbSet<ProjectPhoto> ProjectPhotos { get; }
    DbSet<PhotoSpot> PhotoSpots { get; }
    DbSet<PaymentPlan> PaymentPlans { get; }
    DbSet<PaymentPlanPrice> PaymentPlanPrices { get; }
    DbSet<Building> Buildings { get; }
    DbSet<Floor> Floors { get; }
    DbSet<FloorLayout> FloorLayouts { get; }
    DbSet<FloorLayoutShape> FloorLayoutShapes { get; }
    DbSet<UnitType> UnitTypes { get; }
    DbSet<Unit> Units { get; }
    DbSet<Reservation> Reservations { get; }
    DbSet<SourceLink> SourceLinks { get; }
    DbSet<BrokerAccess> BrokerAccesses { get; }
    DbSet<ReservationAsk> ReservationAsks { get; }
    DbSet<UnitFeed> UnitFeeds { get; }
    DbSet<UnitDelivery> UnitDeliveries { get; }
    DbSet<PriceChange> PriceChanges { get; }
    DbSet<PlanFile> PlanFiles { get; }
    DbSet<Masterplan> Masterplans { get; }
    DbSet<MasterplanShape> MasterplanShapes { get; }
    DbSet<MasterplanBorder> MasterplanBorders { get; }
    DbSet<Inquiry> Inquiries { get; }
    DbSet<InquiryUnit> InquiryUnits { get; }
    DbSet<CrmConnection> CrmConnections { get; }
    DbSet<CrmDelivery> CrmDeliveries { get; }
    DbSet<PrivacySettings> PrivacySettings { get; }
    DbSet<Brand> Brands { get; }
    DbSet<Membership> Memberships { get; }
    DbSet<Invitation> Invitations { get; }
    DbSet<AuditEntry> AuditEntries { get; }

    /// <summary>Makes the next save fail if someone else changed the record since this version was read.</summary>
    void ExpectVersion(object entity, string? version);

    /// <summary>Adds a summary line to the change history when the next save succeeds.</summary>
    void AddHistoryNote(string entityType, Guid entityId, string label, Dictionary<string, string?[]> details);

    /// <summary>Saves, turning database refusals into <see cref="ConflictException"/> or <see cref="InvalidInputException"/>.</summary>
    Task SaveAsync(CancellationToken ct);
}

public interface IUserDirectory
{
    Task<IReadOnlyDictionary<Guid, UserInfo>> FindAsync(IReadOnlyCollection<Guid> userIds, CancellationToken ct);
    Task<string> WorkspaceNameAsync(Guid tenantId, CancellationToken ct);
}

public sealed record UserInfo(string FullName, string Email);
