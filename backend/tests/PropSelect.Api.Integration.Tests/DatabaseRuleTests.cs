using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using PropSelect.Domain.Buildings;
using PropSelect.Domain.Inventory;
using PropSelect.Domain.Masterplans;
using PropSelect.Domain.Projects;

namespace PropSelect.Api.Integration.Tests;

/// <summary>SQL Server itself must refuse bad rows, whatever the application code does.</summary>
[Collection(nameof(ApiCollection))]
public class DatabaseRuleTests(ApiFixture api)
{
    private const int ConstraintConflict = 547, DuplicateIndexKey = 2601;
    private static readonly PlanPoint[] Triangle = [new(0, 0), new(1, 0), new(1, 1)];

    private async Task AssertRejected(object entity, int sqlError, string constraint)
    {
        await using var db = api.CreateDb();
        db.Add(entity);
        var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        var sql = Assert.IsType<SqlException>(error.InnerException);
        Assert.Equal(sqlError, sql.Number);
        Assert.Contains(constraint, sql.Message);
    }

    private async Task<TestData> NewData()
    {
        await using var db = api.CreateDb();
        return await TestData.CreateAsync(db);
    }

    [Fact]
    public async Task Building_cannot_join_another_tenants_project()
    {
        var (mine, theirs) = (await NewData(), await NewData());
        await AssertRejected(new Building(mine.Tenant.Id, theirs.Project.Id, "X", TestData.Text, 1), ConstraintConflict, "FK_Buildings_Projects");
    }

    [Fact]
    public async Task Unit_cannot_use_another_tenants_unit_type()
    {
        var (mine, theirs) = (await NewData(), await NewData());
        await AssertRejected(new Unit(mine.Tenant.Id, mine.Project.Id, mine.Building.Id, mine.Floor.Id, theirs.Type.Id, "1", 100, 2, 1, 1, UnitStatus.Available, DateTime.UtcNow),
            ConstraintConflict, "FK_Units_UnitTypes");
    }

    [Fact]
    public async Task Unit_cannot_use_another_projects_unit_type()
    {
        var data = await NewData();
        await using var db = api.CreateDb();
        var second = new Project(data.Tenant.Id, "P2", $"p-{Guid.NewGuid():N}"[..20], TestData.Text, TestData.Text, "EGP", true);
        db.Add(second);
        var other = new UnitType(data.Tenant.Id, second.Id, TestData.Text, null);
        db.Add(other);
        await db.SaveChangesAsync();
        await AssertRejected(new Unit(data.Tenant.Id, data.Project.Id, data.Building.Id, data.Floor.Id, other.Id, "1", 100, 2, 1, 1, UnitStatus.Available, DateTime.UtcNow),
            ConstraintConflict, "FK_Units_UnitTypes");
    }

    [Fact]
    public async Task Unit_floor_must_belong_to_its_building()
    {
        var data = await NewData();
        await using var db = api.CreateDb();
        var other = new Building(data.Tenant.Id, data.Project.Id, "B2", TestData.Text, 2);
        db.Add(other);
        await db.SaveChangesAsync();
        await AssertRejected(new Unit(data.Tenant.Id, data.Project.Id, other.Id, data.Floor.Id, data.Type.Id, "1", 100, 2, 1, 1, UnitStatus.Available, DateTime.UtcNow),
            ConstraintConflict, "FK_Units_Floors");
    }

    [Fact]
    public async Task Shape_and_building_must_belong_to_the_same_project()
    {
        var data = await NewData();
        await using var db = api.CreateDb();
        var secondProject = new Project(data.Tenant.Id, "P2", $"{data.Project.Slug}-2", TestData.Text, TestData.Text, "EGP", true);
        db.Add(secondProject);
        var elsewhere = new Building(data.Tenant.Id, secondProject.Id, "B1", TestData.Text, 1);
        db.Add(elsewhere);
        await db.SaveChangesAsync();
        await AssertRejected(new MasterplanShape(data.Tenant.Id, data.Project.Id, data.Plan.Id, elsewhere.Id, Triangle),
            ConstraintConflict, "FK_MasterplanShapes_Buildings");
    }

    [Fact]
    public async Task Unit_number_is_unique_within_a_building()
    {
        var data = await NewData();
        await using (var db = api.CreateDb())
        {
            db.Add(data.Unit("101"));
            await db.SaveChangesAsync();
        }
        await AssertRejected(data.Unit("101"), DuplicateIndexKey, "IX_Units_BuildingId_Number");
    }

    [Fact]
    public async Task Project_code_is_unique_within_a_tenant_only()
    {
        var data = await NewData();
        await NewData(); // Another tenant also uses P1, which is allowed.
        await AssertRejected(new Project(data.Tenant.Id, "P1", $"{data.Project.Slug}-x", TestData.Text, TestData.Text, "EGP", true),
            DuplicateIndexKey, "IX_Projects_TenantId_Code");
    }

    [Fact]
    public async Task A_project_has_one_draft_masterplan()
    {
        var data = await NewData();
        await AssertRejected(new Masterplan(data.Tenant.Id, data.Project.Id, 2, data.Plan.FileId, 100, 100, DateTime.UtcNow),
            DuplicateIndexKey, "IX_Masterplans_DraftPerProject");
    }

    [Fact]
    public async Task Concurrent_unit_updates_are_detected()
    {
        var data = await NewData();
        await using var first = api.CreateDb();
        var unit = data.Unit("1");
        first.Add(unit);
        await first.SaveChangesAsync();
        await using var second = api.CreateDb();
        var copy = await second.Units.IgnoreQueryFilters().SingleAsync(u => u.Id == unit.Id);

        first.Entry(unit).Property(u => u.Price).CurrentValue = 2_000_000m;
        await first.SaveChangesAsync();
        second.Entry(copy).Property(u => u.Price).CurrentValue = 3_000_000m;
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => second.SaveChangesAsync());
    }
}
