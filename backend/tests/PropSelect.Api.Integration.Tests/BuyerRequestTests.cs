using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace PropSelect.Api.Integration.Tests;

[Collection(nameof(ApiCollection))]
public sealed class BuyerRequestTests(ApiFixture api)
{
    private static Task<HttpResponseMessage> AskAsync(Workspace w, Inventory x, object extra)
    {
        var body = JsonSerializer.SerializeToNode(new { submissionId = Guid.NewGuid(), type = "callback", fullName = "Mona", phone = "01012345678", language = "ar" })!.AsObject();
        foreach (var (name, value) in JsonSerializer.SerializeToNode(extra)!.AsObject().ToList()) body[name] = value?.DeepClone();
        return w.Http.PostAsJsonAsync($"/api/v1/public/projects/{x.Slug}/inquiries", body);
    }

    private static async Task<JsonElement> LatestAsync(Workspace w) => (await w.GetAsync("/inquiries")).GetProperty("items")[0];

    [Fact]
    public async Task A_request_can_carry_the_buyers_own_list()
    {
        var w = await Workspace.RegisterAsync(api);
        var x = await w.CreateInventoryAsync();
        await w.CreateAsync($"/buildings/{x.Building}/units", Workspace.UnitBody(x.Type, "102"));
        await w.CreateAsync($"/buildings/{x.Building}/units", Workspace.UnitBody(x.Type, "103", status: "notForSale"));
        object Unit(string number, string building = "B1") => new { buildingCode = building, number };

        // Units that are hidden or unknown by now don't stop the request.
        var sent = await AskAsync(w, x, new { units = new[] { Unit("102"), Unit("101"), Unit("101"), Unit("103"), Unit("101", "B9") } });
        Assert.Equal(HttpStatusCode.Accepted, sent.StatusCode);
        var item = await LatestAsync(w);
        Assert.Equal("B1 101, B1 102", string.Join(", ", item.GetProperty("units").EnumerateArray().Select(u => $"{u.GetProperty("buildingCode").GetString()} {u.GetProperty("number").GetString()}")));
        Assert.Equal(JsonValueKind.Null, item.GetProperty("unitNumber").ValueKind);

        Assert.Equal(HttpStatusCode.BadRequest, (await AskAsync(w, x, new { units = Enumerable.Range(0, 21).Select(i => Unit($"{i}")) })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await AskAsync(w, x, new { units = new object?[] { null } })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, await w.StatusAsync("DELETE", $"/inquiries/{item.GetProperty("id").GetGuid()}"));
    }

    [Fact]
    public async Task Buyers_waiting_for_a_unit_are_listed_once_it_is_available()
    {
        var w = await Workspace.RegisterAsync(api);
        var x = await w.CreateInventoryAsync();
        async Task SetAsync(string status) => (await w.SendAsync("PUT", $"/units/{x.Unit}/offer", new { price = 1, status, version = (await w.UnitAsync(x)).GetProperty("version").GetString() })).EnsureSuccessStatusCode();
        async Task<int> ReleasedAsync() => (await w.GetAsync("/inquiries/new-count")).GetProperty("released").GetInt32();
        await SetAsync("reserved");
        Assert.Equal(HttpStatusCode.Accepted, (await AskAsync(w, x, new { type = "availability", buildingCode = "B1", unitNumber = "101" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await AskAsync(w, x, new { type = "availability", buildingCode = "B1" })).StatusCode);
        Assert.Equal((1, 0), ((await w.UnitAsync(x)).GetProperty("waiting").GetInt32(), await ReleasedAsync()));

        await SetAsync("available");
        Assert.Equal(1, await ReleasedAsync());
        foreach (var filter in new[] { "released=true", $"unit={x.Unit}" })
        {
            var item = (await w.GetAsync("/inquiries?" + filter)).GetProperty("items").EnumerateArray().Single();
            Assert.Equal(("availability", "available"), (item.GetProperty("type").GetString(), item.GetProperty("unitStatus").GetString()));
        }
        // People who can't open requests don't learn about them here either.
        var manager = await w.JoinAsync(api, "projectManager");
        Assert.Equal(JsonValueKind.Null, (await manager.UnitAsync(x)).GetProperty("waiting").ValueKind);

        (await w.SendAsync("PUT", $"/inquiries/{(await LatestAsync(w)).GetProperty("id").GetGuid()}/status", new { status = "closed" })).EnsureSuccessStatusCode();
        Assert.Equal((0, 0), ((await w.UnitAsync(x)).GetProperty("waiting").GetInt32(), await ReleasedAsync()));
    }

    [Fact]
    public async Task A_visit_can_name_a_day_and_a_time_of_day()
    {
        var w = await Workspace.RegisterAsync(api);
        var x = await w.CreateInventoryAsync();
        static string Day(int days) => DateTime.UtcNow.AddDays(days).ToString("yyyy-MM-dd");
        Assert.Equal(HttpStatusCode.Accepted, (await AskAsync(w, x, new { type = "siteVisit", visitDay = Day(5), visitTime = "evening" })).StatusCode);
        var item = await LatestAsync(w);
        Assert.Equal((Day(5), "evening"), (item.GetProperty("visitDay").GetString(), item.GetProperty("visitTime").GetString()));
        foreach (var days in new[] { -3, 200 })
            Assert.Equal(HttpStatusCode.BadRequest, (await AskAsync(w, x, new { type = "siteVisit", visitDay = Day(days) })).StatusCode);
        // Chosen before the buyer changed their mind to a call.
        Assert.Equal(HttpStatusCode.Accepted, (await AskAsync(w, x, new { visitDay = Day(5) })).StatusCode);
        Assert.Equal(JsonValueKind.Null, (await LatestAsync(w)).GetProperty("visitDay").ValueKind);
    }

    [Fact]
    public async Task Buyers_see_the_map_link_and_places_nearby()
    {
        var w = await Workspace.RegisterAsync(api);
        var x = await w.CreateInventoryAsync();
        var place = new { nameEn = "Airport", nameAr = "المطار", minutes = 25 };
        (await w.SendAsync("PUT", $"/projects/{x.Project}/location", new { mapUrl = " https://maps.app.goo.gl/abc ", nearby = new[] { place } })).EnsureSuccessStatusCode();
        var seen = await w.Http.GetFromJsonAsync<JsonElement>($"/api/v1/public/projects/{x.Slug}");
        Assert.Equal(("https://maps.app.goo.gl/abc", 25), (seen.GetProperty("mapUrl").GetString(), seen.GetProperty("nearby")[0].GetProperty("minutes").GetInt32()));
        foreach (var bad in new object[] { new { mapUrl = "javascript:alert(1)" }, new { nearby = new[] { place with { minutes = 0 } } }, new { nearby = Enumerable.Repeat(place, 16) } })
            Assert.Equal(HttpStatusCode.BadRequest, await w.StatusAsync("PUT", $"/projects/{x.Project}/location", bad));
    }
}
