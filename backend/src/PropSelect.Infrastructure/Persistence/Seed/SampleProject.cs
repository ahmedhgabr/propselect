using Microsoft.EntityFrameworkCore;
using PropSelect.Domain.Buildings;
using PropSelect.Domain.Common;
using PropSelect.Domain.Identity;
using PropSelect.Domain.Inventory;
using PropSelect.Domain.Masterplans;
using PropSelect.Domain.Projects;

namespace PropSelect.Infrastructure.Persistence.Seed;

/// <summary>A fictional project for development and demos. Every name, price and status is invented.</summary>
public static class SampleProject
{
    public const string Slug = "sample-gardens";
    private const double Width = 1600, Height = 1000;

    // Outlines match the buildings drawn in sample-masterplan.svg.
    private static readonly (string Code, double[] Outline)[] ApartmentBuildings =
    [
        ("A1", [170, 150, 390, 150, 390, 270, 170, 270]),
        ("A2", [460, 150, 680, 150, 680, 270, 460, 270]),
        ("A3", [170, 350, 290, 350, 290, 570, 170, 570]),
        ("B1", [920, 150, 1140, 150, 1140, 270, 920, 270]),
        ("B2", [1210, 150, 1430, 150, 1430, 270, 1210, 270]),
        ("B3", [1310, 350, 1430, 350, 1430, 570, 1310, 570]),
    ];

    private static readonly (string Code, double[] Outline)[] Villas =
        [.. Enumerable.Range(0, 6).Select(i =>
        {
            double x = 250 + i * 190;
            return ($"V{i + 1}", new[] { x, 760, x + 130, 760, x + 130, 870, x, 870 });
        })];

    public static async Task EnsureAsync(PropSelectDbContext db, DateTime nowUtc, CancellationToken ct = default)
    {
        if (await db.AcrossTenants<Project>().SingleOrDefaultAsync(p => p.Slug == Slug, ct) is { } existing)
        {
            // Databases from before Milestone 4 lost the sample's drawing in the upgrade.
            if (await db.AcrossTenants<Masterplan>().AnyAsync(m => m.ProjectId == existing.Id, ct)) return;
            var restored = AddPlan(db, existing, nowUtc);
            var ids = await db.AcrossTenants<Building>().Where(b => b.ProjectId == existing.Id).ToDictionaryAsync(b => b.Code, b => b.Id, ct);
            foreach (var (code, outline) in ApartmentBuildings.Concat(Villas))
                if (ids.TryGetValue(code, out var id)) db.Add(Shape(restored, id, outline));
            await db.SaveChangesAsync(ct);
            return;
        }

        var tenant = new Tenant("Sample Developer (fictional)", "sample-developer");
        db.Add(tenant); // EF assigns the ID here, so later rows can refer to it.
        var project = new Project(tenant.Id, "SG", Slug, new("Sample Gardens", "حدائق النموذج"),
            new("Fictional demo project", "مشروع تجريبي غير حقيقي"), "EGP", showPrices: true);
        project.Publish();
        db.Add(project);
        db.Add(new PaymentPlan(tenant.Id, project.Id, 10, 8, 1));
        db.Add(new PaymentPlan(tenant.Id, project.Id, 25, 5, 2));
        // Cheaper in total, but only for some of the units.
        var quick = new PaymentPlan(tenant.Id, project.Id, 40, 2, 3, hasOwnPrices: true);
        db.Add(quick);

        var plan = AddPlan(db, project, nowUtc);

        UnitType Type(string en, string ar, string file, params Room[] rooms)
        {
            var type = new UnitType(tenant.Id, project.Id, new(en, ar), $"/samples/{file}");
            type.SetRooms(rooms);
            db.Add(type);
            return type;
        }
        var two = Type("Two-bedroom apartment", "شقة غرفتين نوم", "plan-2br.svg",
            new("Reception", "ريسبشن", 32, null, null), new("Kitchen", "مطبخ", 9, 3, 3), new("Main bedroom", "غرفة النوم الرئيسية", 16, 4.2m, 3.8m),
            new("Bedroom", "غرفة نوم", 12.6m, 3.6m, 3.5m), new("Bathroom", "حمام", 6, 3, 2));
        var three = Type("Three-bedroom apartment", "شقة ثلاث غرف نوم", "plan-3br.svg",
            new("Reception", "ريسبشن", 42, null, null), new("Kitchen", "مطبخ", 12, 4, 3), new("Main bedroom", "غرفة النوم الرئيسية", 20, 5, 4),
            new("Bedroom", "غرفة نوم", 14, 4, 3.5m), new("Bedroom", "غرفة نوم", 14, 4, 3.5m), new("Bathroom", "حمام", 6, 3, 2), new("Bathroom", "حمام", 5, 2.5m, 2));
        var villa = Type("Standalone villa", "فيلا مستقلة", "plan-villa.svg");

        Building AddBuilding(string code, string en, string ar, double[] outline, int order)
        {
            var building = new Building(tenant.Id, project.Id, code, new($"{en} {code}", $"{ar} {code}"), order);
            building.SetDelivery(nowUtc.Year + 1 + order / 40 % 2, order / 20 % 4 + 1);
            db.Add(building);
            db.Add(Shape(plan, building.Id, outline));
            return building;
        }

        var n = 0;
        foreach (var (code, outline) in ApartmentBuildings)
        {
            var building = AddBuilding(code, "Building", "مبنى", outline, n);
            for (var level = 0; level <= 4; level++)
            {
                var floor = new Floor(tenant.Id, building.Id, level);
                db.Add(floor);
                for (var door = 1; door <= 4; door++)
                {
                    var large = door % 2 == 0;
                    var area = (large ? 158m : 112m) + door * 2 + (n % 3) * 3;
                    var price = Math.Round(area * (46_000m + level * 900m + n % 6 * 400m) / 1000m) * 1000m;
                    var unit = new Unit(tenant.Id, project.Id, building.Id, floor.Id, (large ? three : two).Id, $"{level}0{door}",
                        area, large ? 3 : 2, large ? 3 : 2, price, Status(n), nowUtc);
                    unit.SetFinishing(large ? Finishing.FullyFinished : Finishing.SemiFinished);
                    db.Add(unit);
                    if (level < 3) db.Add(new PaymentPlanPrice(tenant.Id, project.Id, quick.Id, unit.Id, Math.Round(price * 0.94m / 1000m) * 1000m));
                    n++;
                }
            }
        }

        foreach (var (code, outline) in Villas)
        {
            var building = AddBuilding(code, "Villa", "فيلا", outline, 1000 + n);
            db.Add(new Unit(tenant.Id, project.Id, building.Id, null, villa.Id, code, 290m + n % 4 * 15, 4, 5,
                18_500_000m + n % 5 * 650_000m, n % 3 == 0 ? UnitStatus.Sold : UnitStatus.Available, nowUtc));
            n++;
        }

        await db.SaveChangesAsync(ct);
    }

    private static Masterplan AddPlan(PropSelectDbContext db, Project project, DateTime nowUtc)
    {
        using var stream = typeof(SampleProject).Assembly.GetManifestResourceStream("sample-masterplan.svg")!;
        using var content = new MemoryStream();
        stream.CopyTo(content);
        var drawing = new Drawings.PlanDrawings().Read(content.ToArray());
        var file = new PlanFile(project.TenantId, drawing.ContentType, drawing.Content);
        db.Add(file);
        var plan = new Masterplan(project.TenantId, project.Id, 1, file.Id, drawing.Width, drawing.Height, nowUtc);
        plan.Publish(nowUtc);
        db.Add(plan);
        return plan;
    }

    private static MasterplanShape Shape(Masterplan plan, Guid buildingId, double[] outline) =>
        new(plan.TenantId, plan.ProjectId, plan.Id, buildingId, [.. outline.Chunk(2).Select(p => new PlanPoint(p[0] / Width, p[1] / Height))]);

    // How many of each building's 20 units are available.
    private static readonly int[] AvailablePerBuilding = [8, 4, 11, 2, 6, 14];

    /// <summary>A fixed, varied mix so the demo looks the same every time.</summary>
    private static UnitStatus Status(int n)
    {
        var available = AvailablePerBuilding[n / 20];
        var slot = n * 7 % 20;
        if (slot == 19) return UnitStatus.NotForSale;
        return slot < available ? UnitStatus.Available : slot < available + 3 ? UnitStatus.Reserved : UnitStatus.Sold;
    }
}
