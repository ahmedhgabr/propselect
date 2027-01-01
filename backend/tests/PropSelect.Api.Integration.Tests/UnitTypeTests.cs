using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace PropSelect.Api.Integration.Tests;

[Collection(nameof(ApiCollection))]
public class UnitTypeTests(ApiFixture api)
{
    private static object Room(string nameEn = "Kitchen", object? area = null, object? length = null, object? width = null) => new { nameEn, nameAr = "مطبخ", area = area ?? 9.5, length, width };

    private static async Task<JsonElement> ErrorsAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors");
    }

    [Fact]
    public async Task Types_stay_in_their_project()
    {
        var w = await Workspace.RegisterAsync(api);
        var x = await w.CreateInventoryAsync();
        var second = await w.CreateAsync("/projects", new { code = "P2", slug = $"p-{Guid.NewGuid():N}"[..20], nameEn = "Two", nameAr = "اثنان", locationEn = "Cairo", locationAr = "القاهرة", currency = "EGP", showPrices = true });
        Assert.Empty((await w.GetAsync($"/projects/{second}/unit-types")).EnumerateArray());
        var other = await w.CreateAsync($"/projects/{second}/unit-types", Workspace.TypeBody);

        Assert.Equal("required", (await ErrorsAsync(await w.SendAsync("POST", $"/buildings/{x.Building}/units", Workspace.UnitBody(other, "102")))).GetProperty("unitTypeId")[0].GetString());
        var building = await w.GetAsync($"/buildings/{x.Building}");
        Assert.Equal(x.Type, building.GetProperty("unitTypes").EnumerateArray().Single().GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task Buyers_see_the_rooms_in_order()
    {
        var w = await Workspace.RegisterAsync(api);
        var x = await w.CreateInventoryAsync();
        async Task<JsonElement> Shown() => (await Workspace.Browser(api).GetFromJsonAsync<JsonElement>($"/api/v1/public/projects/{x.Slug}/buildings/B1/units/101")).GetProperty("rooms");
        Assert.Equal(0, (await Shown()).GetArrayLength());

        (await w.SendAsync("PUT", $"/unit-types/{x.Type}/rooms", new { rooms = new[] { Room("Reception", 28), Room("Kitchen", 9.5, 3.8, 2.5) } })).EnsureSuccessStatusCode();
        var rooms = await Shown();
        Assert.Equal(["Reception", "Kitchen"], rooms.EnumerateArray().Select(r => r.GetProperty("nameEn").GetString()!));
        Assert.Equal(3.8m, rooms[1].GetProperty("length").GetDecimal());
        Assert.Equal(JsonValueKind.Null, rooms[0].GetProperty("length").ValueKind);

        var history = (await w.GetAsync("/activity")).GetProperty("items")[0];
        Assert.Equal("UnitType", history.GetProperty("entityType").GetString());
        Assert.Contains("Reception 28, Kitchen 9.5", history.GetProperty("changes").GetString());

        var sales = await w.JoinAsync(api, "salesManager");
        Assert.Equal(HttpStatusCode.Forbidden, await sales.StatusAsync("PUT", $"/unit-types/{x.Type}/rooms", new { rooms = Array.Empty<object>() }));
        (await w.SendAsync("PUT", $"/unit-types/{x.Type}/rooms", new { rooms = Array.Empty<object>() })).EnsureSuccessStatusCode();
        Assert.Equal(0, (await Shown()).GetArrayLength());
    }

    [Fact]
    public async Task Unusable_rooms_are_refused_by_row()
    {
        var w = await Workspace.RegisterAsync(api);
        var x = await w.CreateInventoryAsync();
        var errors = await ErrorsAsync(await w.SendAsync("PUT", $"/unit-types/{x.Type}/rooms", new { rooms = new[] { Room(), Room("", -1, 3) } }));
        Assert.Equal(["rooms.1.area", "rooms.1.nameEn", "rooms.1.width"], errors.EnumerateObject().Select(e => e.Name).Order());
        Assert.True((await ErrorsAsync(await w.SendAsync("PUT", $"/unit-types/{x.Type}/rooms", new { rooms = Enumerable.Repeat(Room(), 41) }))).TryGetProperty("rooms", out _));
        Assert.True((await ErrorsAsync(await w.SendAsync("PUT", $"/unit-types/{x.Type}/rooms", new { }))).TryGetProperty("rooms", out _));
    }

    [Fact]
    public async Task Upgrading_gives_every_project_its_own_types()
    {
        // A database of its own, as it was before types belonged to projects.
        await using var db = api.CreateDb();
        var target = new SqlConnectionStringBuilder(db.Database.GetConnectionString()) { InitialCatalog = $"PropSelectUpgrade{Guid.NewGuid():N}" };
        db.Database.SetConnectionString(target.ConnectionString);
        try
        {
            var migrator = db.GetService<IMigrator>();
            await migrator.MigrateAsync("Zones");
            await db.Database.ExecuteSqlRawAsync("""
                DECLARE @t uniqueidentifier = NEWID(), @lonely uniqueidentifier = NEWID(), @file uniqueidentifier = NEWID(), @now datetime2 = SYSUTCDATETIME();
                DECLARE @p1 uniqueidentifier = '00000000-0000-0000-0000-000000000001', @p2 uniqueidentifier = '00000000-0000-0000-0000-000000000002', @b1 uniqueidentifier = NEWID(), @b2 uniqueidentifier = NEWID();
                DECLARE @shared uniqueidentifier = NEWID(), @single uniqueidentifier = NEWID();
                INSERT Tenants (Id, Name, Slug, IsActive) VALUES (@t, 'T', 't', 1), (@lonely, 'L', 'l', 1);
                INSERT PlanFiles (Id, TenantId, ContentType, Content) VALUES (@file, @t, 'image/webp', 0x01);
                INSERT Projects (Id, TenantId, Code, Slug, NameEn, NameAr, LocationEn, LocationAr, CurrencyCode, ShowPrices, Status)
                VALUES (@p1, @t, 'P1', 'p1', 'x', 'x', 'x', 'x', 'EGP', 1, 'Draft'), (@p2, @t, 'P2', 'p2', 'x', 'x', 'x', 'x', 'EGP', 1, 'Draft');
                INSERT Buildings (Id, TenantId, ProjectId, Code, NameEn, NameAr, SortOrder) VALUES (@b1, @t, @p1, 'B1', 'x', 'x', 1), (@b2, @t, @p2, 'B1', 'x', 'x', 1);
                INSERT UnitTypes (Id, TenantId, NameEn, NameAr, FloorPlanFileId) VALUES (@shared, @t, 'Shared', 'x', @file), (@single, @t, 'Single', 'x', NULL), (NEWID(), @t, 'Unused', 'x', NULL), (NEWID(), @lonely, 'Nowhere', 'x', NULL);
                INSERT Units (Id, TenantId, BuildingId, UnitTypeId, Number, Area, Bedrooms, Bathrooms, Status, UpdatedAt)
                VALUES (NEWID(), @t, @b1, @shared, '1', 100, 1, 1, 'Available', @now), (NEWID(), @t, @b2, @shared, '1', 100, 1, 1, 'Available', @now),
                       (NEWID(), @t, @b2, @shared, '2', 100, 1, 1, 'Available', @now), (NEWID(), @t, @b2, @single, '3', 100, 1, 1, 'Available', @now);
                """);
            await migrator.MigrateAsync();

            var projects = await db.Projects.IgnoreQueryFilters().ToDictionaryAsync(p => p.Id, p => p.Code);
            var types = await db.UnitTypes.IgnoreQueryFilters().ToListAsync();
            Assert.Equal(["P1 Shared True", "P1 Unused False", "P2 Shared True", "P2 Single False"], types.Select(t => $"{projects[t.ProjectId]} {t.Name.En} {t.FloorPlanFileId is not null}").Order());
            Assert.All(types, t => Assert.Empty(t.Rooms));
            var units = await db.Units.IgnoreQueryFilters().ToListAsync();
            Assert.Equal(["P1 1 Shared P1", "P2 1 Shared P2", "P2 2 Shared P2", "P2 3 Single P2"],
                units.Select(u => (Unit: u, Type: types.Single(t => t.Id == u.UnitTypeId))).Select(x => $"{projects[x.Unit.ProjectId]} {x.Unit.Number} {x.Type.Name.En} {projects[x.Type.ProjectId]}").Order());
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }
}
