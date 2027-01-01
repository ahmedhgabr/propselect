using PropSelect.Domain.Buildings;
using PropSelect.Domain.Common;
using PropSelect.Domain.Identity;
using PropSelect.Domain.Inventory;
using PropSelect.Domain.Masterplans;
using PropSelect.Domain.Projects;
using PropSelect.Infrastructure.Persistence;

namespace PropSelect.Api.Integration.Tests;

/// <summary>One tenant with one project, building, floor, unit type and masterplan.</summary>
public sealed class TestData
{
    public static readonly LocalizedText Text = new("Name", "اسم");

    public required Tenant Tenant { get; init; }
    public required Project Project { get; init; }
    public required Building Building { get; init; }
    public required Floor Floor { get; init; }
    public required UnitType Type { get; init; }
    public required Masterplan Plan { get; init; }

    public static async Task<TestData> CreateAsync(PropSelectDbContext db, bool publish = true, bool showPrices = true)
    {
        var key = Guid.NewGuid().ToString("N")[..12];
        var tenant = new Tenant("Test", $"t-{key}");
        db.Add(tenant);
        var project = new Project(tenant.Id, "P1", $"p-{key}", Text, Text, "EGP", showPrices);
        if (publish) project.Publish();
        db.Add(project);
        var building = new Building(tenant.Id, project.Id, "B1", Text, 1);
        db.Add(building);
        var floor = new Floor(tenant.Id, building.Id, 0);
        var type = new UnitType(tenant.Id, project.Id, Text, null);
        var file = new PlanFile(tenant.Id, PlanFile.WebP, [1]);
        db.Add(file);
        var plan = new Masterplan(tenant.Id, project.Id, 1, file.Id, 100, 100, DateTime.UtcNow);
        db.AddRange(floor, type, plan, new PaymentPlan(tenant.Id, project.Id, 10, 5, 1));
        await db.SaveChangesAsync();
        return new() { Tenant = tenant, Project = project, Building = building, Floor = floor, Type = type, Plan = plan };
    }

    public Unit Unit(string number, UnitStatus status = UnitStatus.Available, decimal? price = 1_000_000m) =>
        new(Tenant.Id, Project.Id, Building.Id, Floor.Id, Type.Id, number, 100, 2, 1, price, status, DateTime.UtcNow);
}
