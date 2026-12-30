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

    // Outlines match the buildings drawn in web/public/samples/masterplan.svg.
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
        if (await db.AcrossTenants<Project>().AnyAsync(p => p.Slug == Slug, ct)) return;

        var tenant = new Tenant("Sample Developer (fictional)", "sample-developer");
        db.Add(tenant); // EF assigns the ID here, so later rows can refer to it.
        var project = new Project(tenant.Id, "SG", Slug, new("Sample Gardens", "حدائق النموذج"),
            new("Fictional demo project", "مشروع تجريبي غير حقيقي"), "EGP", showPrices: true);
        project.Publish();
        db.Add(project);
        db.Add(new PaymentPlan(tenant.Id, project.Id, 10, 8, 1));
        db.Add(new PaymentPlan(tenant.Id, project.Id, 25, 5, 2));

        var plan = new Masterplan(tenant.Id, project.Id, 1, "/samples/masterplan.svg", (int)Width, (int)Height, isCurrent: true);
        db.Add(plan);

        UnitType Type(string en, string ar, string file)
        {
            var type = new UnitType(tenant.Id, new(en, ar), $"/samples/{file}");
            db.Add(type);
            return type;
        }
        var two = Type("Two-bedroom apartment", "شقة غرفتين نوم", "plan-2br.svg");
        var three = Type("Three-bedroom apartment", "شقة ثلاث غرف نوم", "plan-3br.svg");
        var villa = Type("Standalone villa", "فيلا مستقلة", "plan-villa.svg");

        Building AddBuilding(string code, string en, string ar, double[] outline, int order)
        {
            var building = new Building(tenant.Id, project.Id, code, new($"{en} {code}", $"{ar} {code}"), order);
            db.Add(building);
            var points = outline.Chunk(2).Select(p => new PlanPoint(p[0] / Width, p[1] / Height)).ToArray();
            db.Add(new MasterplanShape(tenant.Id, project.Id, plan.Id, building.Id, points));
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
                    db.Add(new Unit(tenant.Id, building.Id, floor.Id, (large ? three : two).Id, $"{level}0{door}",
                        area, large ? 3 : 2, large ? 3 : 2, price, Status(n), nowUtc));
                    n++;
                }
            }
        }

        foreach (var (code, outline) in Villas)
        {
            var building = AddBuilding(code, "Villa", "فيلا", outline, 1000 + n);
            db.Add(new Unit(tenant.Id, building.Id, null, villa.Id, code, 290m + n % 4 * 15, 4, 5,
                18_500_000m + n % 5 * 650_000m, n % 3 == 0 ? UnitStatus.Sold : UnitStatus.Available, nowUtc));
            n++;
        }

        await db.SaveChangesAsync(ct);
    }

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
