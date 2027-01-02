using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PropSelect.Infrastructure.Mail;
using PropSelect.Infrastructure.Operations;

namespace PropSelect.Api.Integration.Tests;

[Collection(nameof(ApiCollection))]
public class UnitFeedTests(ApiFixture api)
{
    private static Dictionary<string, object> Home(string number, object price, string state = "free", string block = "B1", int site = 7) => new()
    {
        ["x_block"] = new object[] { 3, block }, ["x_name"] = number, ["x_kind"] = "Flat", ["x_floor"] = 1, ["x_price"] = price, ["x_state"] = state,
        ["x_site"] = new object[] { site, "Site " + site }, ["x_area"] = 100.0, ["x_rooms"] = 2,
    };

    private static object Match(string field, string source) => new { field, source };
    private static readonly object[] Everything = [Match("building", "x_block"), Match("number", "x_name"), Match("type", "x_kind"), Match("floor", "x_floor"), Match("price", "x_price"), Match("status", "x_state"), Match("area", "x_area"), Match("bedrooms", "x_rooms"), Match("bathrooms", "x_rooms")];
    private static object Feed(object[]? matches = null) => new { model = "x_home", filterField = "x_site", filterValue = "7", filterLabel = "Site 7", matches = matches ?? Everything, statuses = new[] { new { value = "free", status = "available" }, new { value = "gone", status = "sold" } } };

    private async Task<(Workspace W, Inventory X)> NewAsync(FakeOdoo odoo, HttpClient? browser = null)
    {
        var w = await Workspace.RegisterAsync(api);
        var x = await w.CreateInventoryAsync();
        (await w.SendAsync("PUT", "/integrations/odoo", odoo.Form())).EnsureSuccessStatusCode();
        (await w.SendAsync("PUT", $"/projects/{x.Project}/unit-source/odoo", Feed())).EnsureSuccessStatusCode();
        return (w, x);
    }

    private static async Task<JsonElement> PreviewAsync(Workspace w, Inventory x)
    {
        var r = await w.SendAsync("POST", $"/projects/{x.Project}/unit-source/preview");
        Assert.True(r.IsSuccessStatusCode, await r.Content.ReadAsStringAsync());
        return await r.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task ImportAsync(Workspace w, Inventory x)
    {
        var token = (await PreviewAsync(w, x)).GetProperty("token").GetString();
        (await w.SendAsync("POST", $"/projects/{x.Project}/unit-source/import", new { token })).EnsureSuccessStatusCode();
    }

    private static async Task TakeChargeAsync(Workspace w, Inventory x)
    {
        await ImportAsync(w, x);
        (await w.SendAsync("PUT", $"/projects/{x.Project}/unit-source/run", new { inCharge = true, everyHours = 1 })).EnsureSuccessStatusCode();
    }

    private async Task FollowAsync(Inventory x, IServiceProvider? services = null)
    {
        await using (var db = api.CreateDb())
            await db.UnitFeeds.IgnoreQueryFilters().Where(f => f.ProjectId == x.Project).ExecuteUpdateAsync(s => s.SetProperty(f => f.NextReadAt, DateTime.UtcNow.AddMinutes(-1)));
        await (services ?? api.Factory.Services).GetRequiredService<UnitSchedule>().ReadUnitsAsync(default);
    }

    private static async Task<JsonElement> FeedAsync(Workspace w, Inventory x) => (await w.GetAsync($"/projects/{x.Project}/unit-source")).GetProperty("feed");
    private static async Task<string?> ProblemAsync(HttpResponseMessage r) => (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString();

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Fields_are_matched_and_units_come_through_the_same_check(bool json2)
    {
        await using var odoo = FakeOdoo.Start(json2);
        for (var i = 0; i < 510; i++) odoo.Homes.Add(Home($"N-{i}", 500_000)); // More than one page.
        odoo.Homes.Add(Home("101", 1_200_000.5));
        odoo.Homes.Add(Home("102", 0, "held")); // Not matched, but "Reserved" is a word we know.
        odoo.Homes.Add(Home("201", 9, site: 8));
        odoo.Homes.Add(Home("Garage 4", 1));
        var (w, x) = await NewAsync(odoo);
        Assert.Equal("x_home", (await w.GetAsync("/integrations/odoo/models"))[0].GetProperty("name").GetString());
        var fields = (await w.GetAsync("/integrations/odoo/models/x_home/fields")).EnumerateArray().Select(f => f.GetProperty("name").GetString()).ToList();
        Assert.Contains("x_price", fields);
        Assert.DoesNotContain("x_picture", fields);
        Assert.Equal(["7 Site 7", "8 Site 8"], (await w.GetAsync("/integrations/odoo/models/x_home/fields/x_site/values")).EnumerateArray().Select(v => $"{v.GetProperty("value").GetString()} {v.GetProperty("label").GetString()}"));
        Assert.Equal(3, (await w.GetAsync("/integrations/odoo/models/x_home/fields/x_state/values")).GetArrayLength());

        var p = await PreviewAsync(w, x);
        Assert.Equal((511, 1, 1, 0), (p.GetProperty("added").GetInt32(), p.GetProperty("changed").GetInt32(), p.GetProperty("problems").GetInt32(), p.GetProperty("notInFile").GetInt32()));
        Assert.Equal(HttpStatusCode.Conflict, await w.StatusAsync("PUT", $"/projects/{x.Project}/unit-source/run", new { inCharge = true, everyHours = 1 })); // Nobody has confirmed it yet.
        await ImportAsync(w, x);
        var units = (await w.GetAsync($"/buildings/{x.Building}")).GetProperty("units").EnumerateArray().ToDictionary(u => u.GetProperty("number").GetString()!);
        Assert.Equal(1_200_000.5m, units["101"].GetProperty("price").GetDecimal());
        Assert.Equal(("reserved", JsonValueKind.Null), (units["102"].GetProperty("status").GetString(), units["102"].GetProperty("price").ValueKind));
        Assert.DoesNotContain("201", units.Keys);
        Assert.Equal(1, (await FeedAsync(w, x)).GetProperty("report").GetProperty("problems").GetInt32());
    }

    [Fact]
    public async Task Odoo_in_charge_changes_prices_for_buyers_and_nobody_else_can()
    {
        await using var odoo = FakeOdoo.Start();
        odoo.Homes.Add(Home("101", 1_000_000));
        var (w, x) = await NewAsync(odoo);
        await TakeChargeAsync(w, x);
        async Task<JsonElement> BuyerAsync() => await w.Http.GetFromJsonAsync<JsonElement>($"/api/v1/public/projects/{x.Slug}/buildings/B1/units/101");

        odoo.Homes[0] = Home("101", 1_500_000);
        odoo.Homes.Add(Home("102", 5)); // New units wait for a person.
        await FollowAsync(x);
        Assert.Equal(1_500_000, (await BuyerAsync()).GetProperty("unit").GetProperty("price").GetDecimal());
        var feed = await FeedAsync(w, x);
        Assert.Equal((1, 0, 1, 0), (feed.GetProperty("report").GetProperty("changed").GetInt32(), feed.GetProperty("report").GetProperty("problems").GetInt32(), feed.GetProperty("report").GetProperty("newUnits").GetInt32(), feed.GetProperty("report").GetProperty("missingCount").GetInt32()));
        Assert.Contains((await w.GetAsync("/activity")).GetProperty("items").EnumerateArray(), i => i.GetProperty("userName").ValueKind == JsonValueKind.Null && i.GetProperty("label").GetString() == "Odoo");

        var unit = await w.UnitAsync(x);
        var version = unit.GetProperty("version").GetString();
        foreach (var body in new object[] { new { price = 1, status = "available", version }, new { price = 1_500_000, status = "sold", version } })
            Assert.Equal("managedByOdoo", await ProblemAsync(await w.SendAsync("PUT", $"/units/{x.Unit}/offer", body)));
        var me = (await w.GetAsync("/reservations/people"))[0].GetProperty("id").GetGuid();
        Assert.Equal("managedByOdoo", await ProblemAsync(await w.SendAsync("PUT", $"/units/{x.Unit}/reservation", new { holderId = me, endsOn = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(3), version })));
        Assert.Equal("managedByOdoo", await ProblemAsync(await w.SendAsync("POST", $"/projects/{x.Project}/price-changes/preview", new { mainPrice = true, percent = 5 })));
        Assert.Equal(HttpStatusCode.OK, await w.StatusAsync("PUT", $"/units/{x.Unit}", Workspace.UnitBody(x.Type, price: 1_500_000, version: version))); // The rest is still edited here.

        odoo.Homes.RemoveAt(0);
        await FollowAsync(x);
        Assert.Equal("B1 · 101", (await FeedAsync(w, x)).GetProperty("report").GetProperty("missing")[0].GetString());
        Assert.Equal(1_500_000, (await BuyerAsync()).GetProperty("unit").GetProperty("price").GetDecimal()); // Reported, never deleted.

        // Without the connection nobody would be left to change prices.
        Assert.Equal(HttpStatusCode.OK, await w.StatusAsync("DELETE", "/integrations/odoo"));
        Assert.Equal(HttpStatusCode.OK, await w.StatusAsync("PUT", $"/units/{x.Unit}/offer", new { price = 2, status = "sold", version = (await w.UnitAsync(x)).GetProperty("version").GetString() }));
    }

    [Fact]
    public async Task When_Odoo_is_silent_the_last_prices_stay_and_the_team_is_told_once()
    {
        var mail = new PilotTests.Outbox();
        await using var app = api.CreateFactory(1000, change: b => b.ConfigureTestServices(s => s.AddSingleton<IMailer>(mail)));
        await using var odoo = FakeOdoo.Start();
        odoo.Homes.Add(Home("101", 1_100_000));
        var (w, x) = await NewAsync(odoo);
        await TakeChargeAsync(w, x);
        var read = (await FeedAsync(w, x)).GetProperty("lastReadAt").GetDateTime();
        odoo.Down = true;
        for (var i = 0; i < 3; i++) await FollowAsync(x, app.Services);
        var feed = await FeedAsync(w, x);
        Assert.Equal(("unreachable", read), (feed.GetProperty("problem").GetString(), feed.GetProperty("lastReadAt").GetDateTime()));
        Assert.Single(mail.Sent, m => m.Kind == "unit source");
        Assert.InRange((await w.Http.GetFromJsonAsync<JsonElement>($"/api/v1/public/projects/{x.Slug}")).GetProperty("inventoryUpdatedAt").GetDateTime(), read, read.AddSeconds(1));

        odoo.Down = false;
        odoo.Homes.Clear(); // An empty answer is a fault too, not news that everything is gone.
        await FollowAsync(x, app.Services);
        Assert.Equal("emptyList", (await FeedAsync(w, x)).GetProperty("problem").GetString());
        odoo.Homes.Add(Home("101", 1_100_000));
        await FollowAsync(x, app.Services);
        Assert.Equal(JsonValueKind.Null, (await FeedAsync(w, x)).GetProperty("problem").ValueKind);
    }

    [Fact]
    public async Task Only_those_who_manage_the_connection_can_set_it_up()
    {
        await using var odoo = FakeOdoo.Start();
        var (w, x) = await NewAsync(odoo);
        var manager = await w.JoinAsync(api, "projectManager");
        foreach (var (method, path) in new[] { ("GET", ""), ("PUT", "/odoo"), ("PUT", "/sheet"), ("POST", "/sheet/headings"), ("PUT", "/system"), ("DELETE", ""), ("PUT", "/run"), ("POST", "/preview"), ("POST", "/import") })
            Assert.True(await manager.StatusAsync(method, $"/projects/{x.Project}/unit-source{path}", method == "GET" ? null : new { }) == HttpStatusCode.Forbidden, method + path);
        Assert.Equal(HttpStatusCode.Forbidden, await manager.StatusAsync("GET", "/integrations/odoo/models"));
        Assert.Equal(HttpStatusCode.BadRequest, await w.StatusAsync("PUT", $"/projects/{x.Project}/unit-source/odoo", Feed([Match("number", "x_name")])));
        (await w.SendAsync("PUT", $"/projects/{x.Project}/unit-source/odoo", Feed([Match("number", "x_name"), Match("building", "x_gone")]))).EnsureSuccessStatusCode();
        Assert.Equal("noField", await ProblemAsync(await w.SendAsync("POST", $"/projects/{x.Project}/unit-source/preview")));
    }
}
