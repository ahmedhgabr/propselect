using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace PropSelect.Api.Integration.Tests;

[Collection(nameof(ApiCollection))]
public sealed class ReservationTests(ApiFixture api)
{
    private static DateOnly Day(int fromNow) => DateOnly.FromDateTime(DateTime.UtcNow).AddDays(fromNow);

    private static async Task<Guid> MeAsync(Workspace w) => (await w.GetAsync("/reservations/people")).EnumerateArray().Single(p => p.GetProperty("isYou").GetBoolean()).GetProperty("id").GetGuid();
    private static async Task<string> VersionAsync(Workspace w, Inventory x) => (await w.UnitAsync(x)).GetProperty("version").GetString()!;
    private static async Task<JsonElement[]> ListAsync(Workspace w) => [.. (await w.GetAsync("/reservations")).GetProperty("units").EnumerateArray()];

    [Fact]
    public async Task A_unit_is_held_by_one_salesperson_until_someone_releases_it()
    {
        var owner = await Workspace.RegisterAsync(api);
        var x = await owner.CreateInventoryAsync();
        var (first, second) = (await owner.JoinAsync(api, "salesManager"), await owner.JoinAsync(api, "projectManager"));
        var seen = await VersionAsync(first, x);
        Assert.Equal(HttpStatusCode.OK, await first.StatusAsync("PUT", $"/units/{x.Unit}/reservation", new { holderId = await MeAsync(first), endsOn = Day(3), note = "Deposit", version = seen }));
        // The second one still has the page from before.
        Assert.Equal(HttpStatusCode.Conflict, await second.StatusAsync("PUT", $"/units/{x.Unit}/reservation", new { holderId = await MeAsync(second), endsOn = Day(9), version = seen }));

        var unit = await second.UnitAsync(x);
        Assert.Equal(("reserved", "Test salesManager", "Deposit", false), (unit.GetProperty("status").GetString(), unit.GetProperty("reservation").GetProperty("holderName").GetString(),
            unit.GetProperty("reservation").GetProperty("note").GetString(), unit.GetProperty("reservation").GetProperty("isYou").GetBoolean()));
        var shown = await owner.Http.GetStringAsync($"/api/v1/public/projects/{x.Slug}/buildings/B1/units/101");
        Assert.Contains("\"reserved\"", shown);
        Assert.DoesNotContain("Deposit", shown);
        Assert.DoesNotContain("salesManager", shown);

        // Someone else may take over or extend it.
        Assert.Equal(HttpStatusCode.OK, await second.StatusAsync("PUT", $"/units/{x.Unit}/reservation", new { holderId = await MeAsync(second), endsOn = Day(9), version = await VersionAsync(second, x) }));
        Assert.Equal("Test projectManager", (await ListAsync(first)).Single().GetProperty("reservation").GetProperty("holderName").GetString());
        Assert.DoesNotContain("Deposit", (await owner.GetAsync("/activity")).GetRawText());

        Assert.Equal(HttpStatusCode.OK, await first.StatusAsync("POST", $"/units/{x.Unit}/release", new { version = await VersionAsync(first, x) }));
        Assert.Equal("available", (await first.UnitAsync(x)).GetProperty("status").GetString());
        Assert.Empty(await ListAsync(first));
    }

    [Fact]
    public async Task Any_other_status_ends_it_and_the_list_starts_with_the_soonest_end()
    {
        var w = await Workspace.RegisterAsync(api);
        var x = await w.CreateInventoryAsync();
        var later = await w.CreateAsync($"/buildings/{x.Building}/units", Workspace.UnitBody(x.Type, "102"));
        await w.CreateAsync($"/buildings/{x.Building}/units", Workspace.UnitBody(x.Type, "103", status: "reserved")); // Without saying by whom.
        var me = await MeAsync(w);
        async Task HoldAsync(Guid unit, int days) => Assert.Equal(HttpStatusCode.OK, await w.StatusAsync("PUT", $"/units/{unit}/reservation", new { holderId = me, endsOn = Day(days), version = await VersionAsync(w, x with { Unit = unit }) }));
        await HoldAsync(later, 30);
        await HoldAsync(x.Unit, 1);
        Assert.Equal("101 102 103", string.Join(" ", (await ListAsync(w)).Select(u => u.GetProperty("number").GetString())));
        Assert.Equal(1, (await w.GetAsync("/reservations/ending-count")).GetProperty("count").GetInt32());

        Assert.Equal(HttpStatusCode.OK, await w.StatusAsync("PUT", $"/units/{x.Unit}/offer", new { price = 1, status = "sold", version = await VersionAsync(w, x) }));
        Assert.Equal(HttpStatusCode.Conflict, await w.StatusAsync("PUT", $"/units/{x.Unit}/reservation", new { holderId = me, endsOn = Day(3), version = await VersionAsync(w, x) })); // Sold.
        Assert.Equal("102 103", string.Join(" ", (await ListAsync(w)).Select(u => u.GetProperty("number").GetString())));
        Assert.Equal(HttpStatusCode.OK, await w.StatusAsync("DELETE", $"/units/{later}"));
    }

    [Fact]
    public async Task It_needs_a_team_member_who_may_reserve_and_a_sensible_day()
    {
        var w = await Workspace.RegisterAsync(api);
        var x = await w.CreateInventoryAsync();
        var (me, version) = (await MeAsync(w), await VersionAsync(w, x));
        var viewer = await w.JoinAsync(api, "viewer");
        foreach (var body in new object[] { new { endsOn = Day(3), version }, new { holderId = Guid.NewGuid(), endsOn = Day(3), version }, new { holderId = me, version }, new { holderId = me, endsOn = Day(-3), version }, new { holderId = me, endsOn = Day(400), version }, new { holderId = me, endsOn = Day(3), version, note = new string('x', 301) } })
            Assert.Equal(HttpStatusCode.BadRequest, await w.StatusAsync("PUT", $"/units/{x.Unit}/reservation", body));
        Assert.Equal(HttpStatusCode.OK, await w.StatusAsync("PUT", $"/units/{x.Unit}/reservation", new { holderId = me, endsOn = Day(3), version }));
        Assert.Equal(HttpStatusCode.Forbidden, await viewer.StatusAsync("GET", "/reservations"));
        Assert.Equal(HttpStatusCode.Forbidden, await viewer.StatusAsync("PUT", $"/units/{x.Unit}/reservation", new { holderId = me, endsOn = Day(3), version }));
        Assert.Equal(JsonValueKind.Null, (await viewer.UnitAsync(x)).GetProperty("reservation").ValueKind);
    }
}
