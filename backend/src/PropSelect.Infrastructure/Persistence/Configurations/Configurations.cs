using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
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

namespace PropSelect.Infrastructure.Persistence.Configurations;

// Foreign keys between tenant-owned tables always include TenantId, and ProjectId or
// BuildingId where a sibling must match. The database itself then rejects mixed-up rows.
// Deletes are restricted: SQL Server refuses multiple cascade paths, and removing a
// project should be a deliberate operation.

internal static class Shared
{
    public static void Localized<T>(this EntityTypeBuilder<T> b, System.Linq.Expressions.Expression<Func<T, LocalizedText?>> property, string prefix)
        where T : class
    {
        b.ComplexProperty(property!, p =>
        {
            p.Property(x => x!.En).HasColumnName(prefix + "En").HasMaxLength(LocalizedText.MaxLength);
            p.Property(x => x!.Ar).HasColumnName(prefix + "Ar").HasMaxLength(LocalizedText.MaxLength);
        });
    }

    public static void AsPoints(this PropertyBuilder<IReadOnlyList<PlanPoint>> property) => property.HasConversion(
        v => JsonSerializer.Serialize(v, JsonSerializerOptions.Default),
        v => JsonSerializer.Deserialize<PlanPoint[]>(v, JsonSerializerOptions.Default)!,
        new ValueComparer<IReadOnlyList<PlanPoint>>(
            (x, y) => x!.SequenceEqual(y!),
            v => v.Aggregate(0, (hash, p) => HashCode.Combine(hash, p)),
            v => v.ToArray()));

    /// <summary>Replaced as a whole, never changed in place.</summary>
    public static void AsJson<T>(this PropertyBuilder<T> property) => property.HasConversion(
        v => JsonSerializer.Serialize(v, JsonSerializerOptions.Default),
        v => JsonSerializer.Deserialize<T>(v, JsonSerializerOptions.Default)!);

    /// <summary>A short list that is only read and replaced as a whole.</summary>
    public static void AsJsonList<T>(this PropertyBuilder<IReadOnlyList<T>> property) => property.HasConversion(
        v => JsonSerializer.Serialize(v, JsonSerializerOptions.Default),
        v => JsonSerializer.Deserialize<T[]>(v, JsonSerializerOptions.Default)!,
        new ValueComparer<IReadOnlyList<T>>(
            (x, y) => x!.SequenceEqual(y!),
            v => v.Aggregate(0, (hash, r) => HashCode.Combine(hash, r)),
            v => v.ToArray()));
}

internal sealed class TenantConfiguration : IEntityTypeConfiguration<Tenant>
{
    public void Configure(EntityTypeBuilder<Tenant> b)
    {
        b.Property(x => x.Name).HasMaxLength(200);
        b.Property(x => x.Slug).HasMaxLength(40);
        b.HasIndex(x => x.Slug).IsUnique();
    }
}

internal sealed class ProjectConfiguration : IEntityTypeConfiguration<Project>
{
    public void Configure(EntityTypeBuilder<Project> b)
    {
        b.HasAlternateKey(x => new { x.TenantId, x.Id });
        b.Property(x => x.Code).HasMaxLength(40);
        b.Property(x => x.Slug).HasMaxLength(40);
        b.Property(x => x.WhatsApp).HasMaxLength(16).IsUnicode(false);
        b.Property(x => x.DescriptionEn).HasMaxLength(Project.MaxDescription);
        b.Property(x => x.DescriptionAr).HasMaxLength(Project.MaxDescription);
        b.Property(x => x.ZoneWordEn).HasMaxLength(Project.MaxZoneWord);
        b.Property(x => x.ZoneWordAr).HasMaxLength(Project.MaxZoneWord);
        b.Property(x => x.MapUrl).HasMaxLength(Project.MaxMapUrl);
        b.Property(x => x.Nearby).AsJsonList();
        b.Property(x => x.SheetHeadings).AsJsonList();
        b.Property(x => x.AllowedSites).AsJsonList();
        b.Property(x => x.Domain).HasMaxLength(Project.MaxDomain).IsUnicode(false);
        b.HasIndex(x => x.Domain).IsUnique().HasFilter("[DomainCheckedAt] IS NOT NULL");
        b.Property(x => x.PreviewKey).HasMaxLength(40).IsUnicode(false);
        b.Property(x => x.CurrencyCode).HasMaxLength(3).IsFixedLength().IsUnicode(false);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.RowVersion).IsRowVersion();
        b.Localized(x => x.Name, "Name");
        b.Localized(x => x.Location, "Location");
        b.HasIndex(x => x.Slug).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ProjectPhotoConfiguration : IEntityTypeConfiguration<ProjectPhoto>
{
    public void Configure(EntityTypeBuilder<ProjectPhoto> b)
    {
        b.HasOne<Project>().WithMany().HasForeignKey(x => new { x.TenantId, x.ProjectId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(10);
        b.Property(x => x.NoteEn).HasMaxLength(ProjectPhoto.MaxNote);
        b.Property(x => x.NoteAr).HasMaxLength(ProjectPhoto.MaxNote);
        b.HasOne<Building>().WithMany().HasForeignKey(x => new { x.TenantId, x.ProjectId, x.BuildingId })
            .HasPrincipalKey(x => new { x.TenantId, x.ProjectId, x.Id }).IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<UnitType>().WithMany().HasForeignKey(x => new { x.TenantId, x.ProjectId, x.UnitTypeId })
            .HasPrincipalKey(x => new { x.TenantId, x.ProjectId, x.Id }).IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<PhotoSpot>().WithMany().HasForeignKey(x => new { x.TenantId, x.ProjectId, x.SpotId })
            .HasPrincipalKey(x => new { x.TenantId, x.ProjectId, x.Id }).IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        b.ToTable(t => t.HasCheckConstraint("CK_ProjectPhotos_Real", "([Kind] = 'Real' AND [TakenOn] IS NOT NULL) OR (([Kind] IS NULL OR [Kind] = 'Render') AND [TakenOn] IS NULL AND [IsProgress] = 0)"));
        b.HasOne<PlanFile>().WithMany().HasForeignKey(x => new { x.TenantId, x.SmallFileId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<PlanFile>().WithMany().HasForeignKey(x => new { x.TenantId, x.LargeFileId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class PhotoSpotConfiguration : IEntityTypeConfiguration<PhotoSpot>
{
    public void Configure(EntityTypeBuilder<PhotoSpot> b)
    {
        b.HasAlternateKey(x => new { x.TenantId, x.ProjectId, x.Id });
        b.Localized(x => x.Name, "Name");
        b.HasOne<Project>().WithMany().HasForeignKey(x => new { x.TenantId, x.ProjectId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        b.ToTable(t => t.HasCheckConstraint("CK_PhotoSpots_Point", "([X] IS NULL AND [Y] IS NULL) OR ([X] BETWEEN 0 AND 1 AND [Y] BETWEEN 0 AND 1)"));
    }
}

internal sealed class PaymentPlanConfiguration : IEntityTypeConfiguration<PaymentPlan>
{
    public void Configure(EntityTypeBuilder<PaymentPlan> b)
    {
        b.HasAlternateKey(x => new { x.TenantId, x.ProjectId, x.Id });
        b.Property(x => x.DownPaymentPercent).HasPrecision(5, 2);
        b.HasOne<Project>().WithMany().HasForeignKey(x => new { x.TenantId, x.ProjectId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        b.ToTable(t =>
        {
            t.HasCheckConstraint("CK_PaymentPlans_DownPayment", "[DownPaymentPercent] >= 0 AND [DownPaymentPercent] < 100");
            t.HasCheckConstraint("CK_PaymentPlans_Years", "[Years] BETWEEN 1 AND 30");
        });
    }
}

internal sealed class PaymentPlanPriceConfiguration : IEntityTypeConfiguration<PaymentPlanPrice>
{
    public void Configure(EntityTypeBuilder<PaymentPlanPrice> b)
    {
        b.Ignore(x => x.AuditLabel);
        b.Property(x => x.Price).HasPrecision(18, 2);
        b.HasIndex(x => new { x.UnitId, x.PaymentPlanId }).IsUnique();
        // The exception to restricted deletes: a price means nothing without its plan and unit, and a plan can have thousands.
        b.HasOne<PaymentPlan>().WithMany().HasForeignKey(x => new { x.TenantId, x.ProjectId, x.PaymentPlanId })
            .HasPrincipalKey(x => new { x.TenantId, x.ProjectId, x.Id }).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<Unit>().WithMany().HasForeignKey(x => new { x.TenantId, x.ProjectId, x.UnitId })
            .HasPrincipalKey(x => new { x.TenantId, x.ProjectId, x.Id }).OnDelete(DeleteBehavior.Cascade);
        b.ToTable(t => t.HasCheckConstraint("CK_PaymentPlanPrices_Price", "[Price] > 0"));
    }
}

internal sealed class BuildingConfiguration : IEntityTypeConfiguration<Building>
{
    public void Configure(EntityTypeBuilder<Building> b)
    {
        b.HasAlternateKey(x => new { x.TenantId, x.Id });
        b.HasAlternateKey(x => new { x.TenantId, x.ProjectId, x.Id });
        b.Property(x => x.Code).HasMaxLength(40);
        b.Localized(x => x.Name, "Name");
        b.Property(x => x.Zone).HasMaxLength(Building.MaxZone);
        b.HasIndex(x => new { x.ProjectId, x.Code }).IsUnique();
        b.ToTable(t => t.HasCheckConstraint("CK_Buildings_Delivery", "([DeliveryYear] IS NULL AND [DeliveryQuarter] IS NULL) OR ([DeliveryYear] IS NOT NULL AND [DeliveryQuarter] BETWEEN 1 AND 4)"));
        b.HasOne<Project>().WithMany().HasForeignKey(x => new { x.TenantId, x.ProjectId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class FloorConfiguration : IEntityTypeConfiguration<Floor>
{
    public void Configure(EntityTypeBuilder<Floor> b)
    {
        b.HasAlternateKey(x => new { x.TenantId, x.BuildingId, x.Id });
        b.HasAlternateKey(x => new { x.TenantId, x.BuildingId, x.Number });
        b.HasIndex(x => new { x.BuildingId, x.Number }).IsUnique();
        b.HasOne<Building>().WithMany().HasForeignKey(x => new { x.TenantId, x.BuildingId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class FloorLayoutConfiguration : IEntityTypeConfiguration<FloorLayout>
{
    public void Configure(EntityTypeBuilder<FloorLayout> b)
    {
        b.HasAlternateKey(x => new { x.TenantId, x.BuildingId, x.Id });
        b.Property(x => x.RowVersion).IsRowVersion();
        b.HasIndex(x => new { x.BuildingId, x.Floor }).IsUnique();
        b.HasOne<Floor>().WithMany().HasForeignKey(x => new { x.TenantId, x.BuildingId, x.Floor })
            .HasPrincipalKey(x => new { x.TenantId, x.BuildingId, x.Number }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<PlanFile>().WithMany().HasForeignKey(x => new { x.TenantId, x.FileId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        b.ToTable(t => t.HasCheckConstraint("CK_FloorLayouts_Size", "[Width] > 0 AND [Height] > 0"));
    }
}

internal sealed class FloorLayoutShapeConfiguration : IEntityTypeConfiguration<FloorLayoutShape>
{
    public void Configure(EntityTypeBuilder<FloorLayoutShape> b)
    {
        b.Property(x => x.Points).AsPoints();
        b.HasIndex(x => new { x.FloorLayoutId, x.UnitId }).IsUnique();
        b.HasOne<FloorLayout>().WithMany().HasForeignKey(x => new { x.TenantId, x.BuildingId, x.FloorLayoutId })
            .HasPrincipalKey(x => new { x.TenantId, x.BuildingId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Unit>().WithMany().HasForeignKey(x => new { x.TenantId, x.BuildingId, x.UnitId })
            .HasPrincipalKey(x => new { x.TenantId, x.BuildingId, x.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class UnitTypeConfiguration : IEntityTypeConfiguration<UnitType>
{
    public void Configure(EntityTypeBuilder<UnitType> b)
    {
        b.HasAlternateKey(x => new { x.TenantId, x.ProjectId, x.Id });
        b.Property(x => x.Rooms).AsJsonList();
        b.Localized(x => x.Name, "Name");
        b.Property(x => x.FloorPlanUrl).HasMaxLength(500);
        b.HasOne<PlanFile>().WithMany().HasForeignKey(x => new { x.TenantId, x.FloorPlanFileId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id }).IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Project>().WithMany().HasForeignKey(x => new { x.TenantId, x.ProjectId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class UnitConfiguration : IEntityTypeConfiguration<Unit>
{
    public void Configure(EntityTypeBuilder<Unit> b)
    {
        b.HasAlternateKey(x => new { x.TenantId, x.BuildingId, x.Id });
        b.HasAlternateKey(x => new { x.TenantId, x.ProjectId, x.Id });
        b.Property(x => x.Number).HasMaxLength(40);
        b.Property(x => x.Area).HasPrecision(10, 2);
        b.Property(x => x.Price).HasPrecision(18, 2);
        b.Property(x => x.Finishing).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.RowVersion).IsRowVersion();
        b.HasIndex(x => new { x.BuildingId, x.Number }).IsUnique();
        b.HasOne<Building>().WithMany().HasForeignKey(x => new { x.TenantId, x.ProjectId, x.BuildingId })
            .HasPrincipalKey(x => new { x.TenantId, x.ProjectId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Floor>().WithMany().HasForeignKey(x => new { x.TenantId, x.BuildingId, x.FloorId })
            .HasPrincipalKey(x => new { x.TenantId, x.BuildingId, x.Id }).IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<UnitType>().WithMany().HasForeignKey(x => new { x.TenantId, x.ProjectId, x.UnitTypeId })
            .HasPrincipalKey(x => new { x.TenantId, x.ProjectId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        b.ToTable(t =>
        {
            t.HasCheckConstraint("CK_Units_Area", "[Area] > 0");
            t.HasCheckConstraint("CK_Units_Price", "[Price] IS NULL OR [Price] > 0");
            t.HasCheckConstraint("CK_Units_Rooms", "[Bedrooms] >= 0 AND [Bathrooms] >= 0");
        });
    }
}

internal sealed class ReservationConfiguration : IEntityTypeConfiguration<Reservation>
{
    public void Configure(EntityTypeBuilder<Reservation> b)
    {
        b.Ignore(x => x.AuditLabel);
        b.Property(x => x.Note).HasMaxLength(Reservation.MaxNote);
        b.HasIndex(x => x.UnitId).IsUnique(); // Two salespeople cannot hold the same unit.
        b.HasIndex(x => x.EndsOn);
        b.HasOne<Unit>().WithMany().HasForeignKey(x => new { x.TenantId, x.ProjectId, x.UnitId })
            .HasPrincipalKey(x => new { x.TenantId, x.ProjectId, x.Id }).OnDelete(DeleteBehavior.Cascade); // Means nothing without its unit.
        b.HasOne<AppUser>().WithMany().HasForeignKey(x => x.HolderId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<AppUser>().WithMany().HasForeignKey(x => x.BrokerId).IsRequired(false).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class BrokerAccessConfiguration : IEntityTypeConfiguration<BrokerAccess>
{
    public void Configure(EntityTypeBuilder<BrokerAccess> b)
    {
        b.Ignore(x => x.AuditLabel);
        b.Ignore(x => x.Switches);
        b.HasIndex(x => new { x.ProjectId, x.BrokerId }).IsUnique();
        b.HasOne<Project>().WithMany().HasForeignKey(x => new { x.TenantId, x.ProjectId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        // Nobody keeps access after leaving the workspace.
        b.HasOne<Membership>().WithMany().HasForeignKey(x => new { x.TenantId, x.BrokerId })
            .HasPrincipalKey(x => new { x.TenantId, x.UserId }).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class ReservationAskConfiguration : IEntityTypeConfiguration<ReservationAsk>
{
    public void Configure(EntityTypeBuilder<ReservationAsk> b)
    {
        b.Property(x => x.Note).HasMaxLength(ReservationAsk.MaxNote);
        b.Property(x => x.Answer).HasConversion<string>().HasMaxLength(20);
        b.HasIndex(x => new { x.UnitId, x.BrokerId }).IsUnique().HasFilter("[Answer] = 'Waiting'");
        b.HasOne<Unit>().WithMany().HasForeignKey(x => new { x.TenantId, x.ProjectId, x.UnitId })
            .HasPrincipalKey(x => new { x.TenantId, x.ProjectId, x.Id }).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<Membership>().WithMany().HasForeignKey(x => new { x.TenantId, x.BrokerId })
            .HasPrincipalKey(x => new { x.TenantId, x.UserId }).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class UnitFeedConfiguration : IEntityTypeConfiguration<UnitFeed>
{
    public void Configure(EntityTypeBuilder<UnitFeed> b)
    {
        b.Property(x => x.Model).HasMaxLength(UnitFeed.MaxName);
        b.Property(x => x.Url).HasMaxLength(UnitFeed.MaxUrl);
        b.Property(x => x.KeyHash).HasMaxLength(64).IsUnicode(false);
        b.HasIndex(x => x.KeyHash).IsUnique();
        b.Property(x => x.FilterField).HasMaxLength(UnitFeed.MaxName);
        b.Property(x => x.FilterValue).HasMaxLength(200);
        b.Property(x => x.FilterLabel).HasMaxLength(200);
        b.Property(x => x.Problem).HasMaxLength(40);
        b.Property(x => x.Matches).AsJsonList();
        b.Property(x => x.Statuses).AsJsonList();
        b.Property(x => x.Report).AsJson();
        b.Property(x => x.RowVersion).IsRowVersion();
        b.HasIndex(x => x.ProjectId).IsUnique();
        b.HasIndex(x => x.NextReadAt).HasFilter("[NextReadAt] IS NOT NULL");
        b.HasOne<Project>().WithMany().HasForeignKey(x => new { x.TenantId, x.ProjectId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class UnitDeliveryConfiguration : IEntityTypeConfiguration<UnitDelivery>
{
    public void Configure(EntityTypeBuilder<UnitDelivery> b)
    {
        b.Property(x => x.Id).ValueGeneratedNever();
        b.HasOne<UnitFeed>().WithOne().HasForeignKey<UnitDelivery>(x => new { x.TenantId, x.Id })
            .HasPrincipalKey<UnitFeed>(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class PriceChangeConfiguration : IEntityTypeConfiguration<PriceChange>
{
    public void Configure(EntityTypeBuilder<PriceChange> b)
    {
        b.Ignore(x => x.AuditLabel);
        b.Property(x => x.Scope).AsJson();
        b.Property(x => x.Percent).HasPrecision(6, 2);
        b.Property(x => x.Amount).HasPrecision(18, 2);
        b.Property(x => x.Problem).HasMaxLength(40);
        b.HasIndex(x => x.StartsOn).HasFilter("[DoneAt] IS NULL");
        b.HasOne<AppUser>().WithMany().HasForeignKey(x => x.CreatedBy).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Project>().WithMany().HasForeignKey(x => new { x.TenantId, x.ProjectId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class SourceLinkConfiguration : IEntityTypeConfiguration<SourceLink>
{
    public void Configure(EntityTypeBuilder<SourceLink> b)
    {
        b.HasAlternateKey(x => new { x.TenantId, x.ProjectId, x.Id });
        b.Property(x => x.Code).HasMaxLength(SourceLink.CodeLength).IsUnicode(false);
        b.Property(x => x.Name).HasMaxLength(SourceLink.MaxName);
        b.Property(x => x.WhatsApp).HasMaxLength(16).IsUnicode(false);
        b.HasIndex(x => new { x.ProjectId, x.Code }).IsUnique();
        b.HasIndex(x => new { x.ProjectId, x.BrokerId }).IsUnique().HasFilter("[BrokerId] IS NOT NULL"); // One each, so its address never changes.
        b.HasOne<AppUser>().WithMany().HasForeignKey(x => x.BrokerId).IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Project>().WithMany().HasForeignKey(x => new { x.TenantId, x.ProjectId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class PlanFileConfiguration : IEntityTypeConfiguration<PlanFile>
{
    public void Configure(EntityTypeBuilder<PlanFile> b)
    {
        b.HasAlternateKey(x => new { x.TenantId, x.Id });
        b.Property(x => x.ContentType).HasMaxLength(50);
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class MasterplanConfiguration : IEntityTypeConfiguration<Masterplan>
{
    public void Configure(EntityTypeBuilder<Masterplan> b)
    {
        b.HasAlternateKey(x => new { x.TenantId, x.ProjectId, x.Id });
        b.Property(x => x.RowVersion).IsRowVersion();
        b.HasIndex(x => new { x.ProjectId, x.Version }).IsUnique();
        b.HasIndex(x => x.ProjectId, "IX_Masterplans_DraftPerProject").IsUnique().HasFilter("[PublishedAt] IS NULL");
        b.HasOne<PlanFile>().WithMany().HasForeignKey(x => new { x.TenantId, x.FileId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Project>().WithMany().HasForeignKey(x => new { x.TenantId, x.ProjectId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        b.ToTable(t => t.HasCheckConstraint("CK_Masterplans_Size", "[Width] > 0 AND [Height] > 0"));
    }
}

internal sealed class MasterplanShapeConfiguration : IEntityTypeConfiguration<MasterplanShape>
{
    public void Configure(EntityTypeBuilder<MasterplanShape> b)
    {
        b.Property(x => x.Points).AsPoints();
        b.HasIndex(x => new { x.MasterplanId, x.BuildingId }).IsUnique();
        b.HasOne<Masterplan>().WithMany().HasForeignKey(x => new { x.TenantId, x.ProjectId, x.MasterplanId })
            .HasPrincipalKey(x => new { x.TenantId, x.ProjectId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Building>().WithMany().HasForeignKey(x => new { x.TenantId, x.ProjectId, x.BuildingId })
            .HasPrincipalKey(x => new { x.TenantId, x.ProjectId, x.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class MasterplanBorderConfiguration : IEntityTypeConfiguration<MasterplanBorder>
{
    public void Configure(EntityTypeBuilder<MasterplanBorder> b)
    {
        b.Property(x => x.Points).AsPoints();
        b.Property(x => x.Zone).HasMaxLength(Building.MaxZone);
        b.HasIndex(x => new { x.MasterplanId, x.Zone }).IsUnique();
        b.HasOne<Masterplan>().WithMany().HasForeignKey(x => new { x.TenantId, x.ProjectId, x.MasterplanId })
            .HasPrincipalKey(x => new { x.TenantId, x.ProjectId, x.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class InquiryConfiguration : IEntityTypeConfiguration<Inquiry>
{
    public void Configure(EntityTypeBuilder<Inquiry> b)
    {
        b.Property(x => x.Type).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.VisitTime).HasConversion<string>().HasMaxLength(10);
        b.Property(x => x.FullName).HasMaxLength(150);
        b.Property(x => x.Phone).HasMaxLength(16).IsUnicode(false);
        b.Property(x => x.Message).HasMaxLength(1000);
        b.Property(x => x.Note).HasMaxLength(Inquiry.MaxNote);
        b.Property(x => x.RowVersion).IsRowVersion();
        b.HasOne<AppUser>().WithMany().HasForeignKey(x => x.OwnerId).IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.Language).HasMaxLength(2).IsUnicode(false);
        b.HasAlternateKey(x => new { x.TenantId, x.Id });
        b.HasAlternateKey(x => new { x.TenantId, x.ProjectId, x.Id });
        b.HasIndex(x => new { x.ProjectId, x.SubmissionId }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.CreatedAt });
        b.HasOne<Project>().WithMany().HasForeignKey(x => new { x.TenantId, x.ProjectId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Building>().WithMany().HasForeignKey(x => new { x.TenantId, x.ProjectId, x.BuildingId })
            .HasPrincipalKey(x => new { x.TenantId, x.ProjectId, x.Id }).IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Unit>().WithMany().HasForeignKey(x => new { x.TenantId, x.BuildingId, x.UnitId })
            .HasPrincipalKey(x => new { x.TenantId, x.BuildingId, x.Id }).IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<SourceLink>().WithMany().HasForeignKey(x => new { x.TenantId, x.ProjectId, x.SourceLinkId })
            .HasPrincipalKey(x => new { x.TenantId, x.ProjectId, x.Id }).IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        b.ToTable(t => t.HasCheckConstraint("CK_Inquiries_UnitNeedsBuilding", "[UnitId] IS NULL OR [BuildingId] IS NOT NULL"));
    }
}

internal sealed class InquiryUnitConfiguration : IEntityTypeConfiguration<InquiryUnit>
{
    public void Configure(EntityTypeBuilder<InquiryUnit> b)
    {
        b.ToTable("InquiryUnits");
        b.HasIndex(x => new { x.InquiryId, x.UnitId }).IsUnique();
        // The list is part of the request, and goes with it.
        b.HasOne<Inquiry>().WithMany(x => x.Units).HasForeignKey(x => new { x.TenantId, x.ProjectId, x.InquiryId })
            .HasPrincipalKey(x => new { x.TenantId, x.ProjectId, x.Id }).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<Unit>().WithMany().HasForeignKey(x => new { x.TenantId, x.ProjectId, x.UnitId })
            .HasPrincipalKey(x => new { x.TenantId, x.ProjectId, x.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class CrmConnectionConfiguration : IEntityTypeConfiguration<CrmConnection>
{
    public void Configure(EntityTypeBuilder<CrmConnection> b)
    {
        b.Property(x => x.Url).HasMaxLength(300);
        b.Property(x => x.Database).HasMaxLength(100);
        b.Property(x => x.Login).HasMaxLength(256);
        b.Property(x => x.ProtectedKey).HasMaxLength(2000).IsUnicode(false);
        b.Property(x => x.Protocol).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.ServerVersion).HasMaxLength(60);
        b.Property(x => x.TeamName).HasMaxLength(200);
        b.Property(x => x.Language).HasMaxLength(2).IsUnicode(false);
        b.Property(x => x.State).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Problem).HasMaxLength(40);
        b.Property(x => x.RowVersion).IsRowVersion();
        b.HasIndex(x => x.TenantId).IsUnique();
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class CrmDeliveryConfiguration : IEntityTypeConfiguration<CrmDelivery>
{
    public void Configure(EntityTypeBuilder<CrmDelivery> b)
    {
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Problem).HasMaxLength(40);
        b.Property(x => x.ProblemDetail).HasMaxLength(500);
        b.Property(x => x.LeadUrl).HasMaxLength(400);
        b.HasIndex(x => new { x.TenantId, x.InquiryId }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.CreatedAt });
        // Only what the background sender looks for, so the queue stays small as sent inquiries add up.
        b.HasIndex(x => new { x.NextAttemptAt, x.TenantId }).HasFilter("[Status] = 'Waiting'").HasDatabaseName("IX_CrmDeliveries_Queue");
        b.HasOne<Inquiry>().WithMany().HasForeignKey(x => new { x.TenantId, x.InquiryId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class BrandConfiguration : IEntityTypeConfiguration<Brand>
{
    public void Configure(EntityTypeBuilder<Brand> b)
    {
        b.Property(x => x.Color).HasMaxLength(7).IsUnicode(false);
        b.HasIndex(x => x.TenantId).IsUnique();
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<PlanFile>().WithMany().HasForeignKey(x => new { x.TenantId, x.LogoFileId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id }).IsRequired(false).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class PrivacySettingsConfiguration : IEntityTypeConfiguration<PrivacySettings>
{
    public void Configure(EntityTypeBuilder<PrivacySettings> b)
    {
        b.ToTable("PrivacySettings");
        b.Property(x => x.PolicyUrl).HasMaxLength(300);
        b.HasIndex(x => x.TenantId).IsUnique();
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}
