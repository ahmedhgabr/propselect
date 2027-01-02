using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PropSelect.Infrastructure.Operations;

namespace PropSelect.Api.Integration.Tests;

[Collection(nameof(ApiCollection))]
public class PriceChangeTests(ApiFixture api)
{
    private sealed record Setup(Workspace W, Inventory X)
    {
        public string Path => $"/projects/{X.Project}/price-changes";
        public async Task<JsonElement> PreviewAsync(object input) => await (await W.SendAsync("POST", Path + "/preview", input)).EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>();
        public async Task<string> PricesAsync() => string.Join(" ", (await W.GetAsync($"/buildings/{X.Building}")).GetProperty("units").EnumerateArray().Select(u => $"{u.GetProperty("number")}:{u.GetProperty("price")}"));
    }

    /// <summary>101 and 201 are available, 102 is reserved, 202 has no price.</summary>
    private async Task<Setup> NewAsync()
    {
        var w = await Workspace.RegisterAsync(api);
        var x = await w.CreateInventoryAsync();
        await w.CreateAsync($"/buildings/{x.Building}/units", Workspace.UnitBody(x.Type, "102", status: "reserved"));
        await w.CreateAsync($"/buildings/{x.Building}/units", Workspace.UnitBody(x.Type, "201", 2, 2_000_001));
        await w.CreateAsync($"/buildings/{x.Building}/units", Workspace.UnitBody(x.Type, "202", 2, null));
        return new(w, x);
    }

    [Fact]
    public async Task Prices_change_as_previewed_for_the_chosen_units()
    {
        var s = await NewAsync();
        var p = await s.PreviewAsync(new { mainPrice = true, percent = 5 });
        Assert.Equal([1_050_000m, 2_100_001m], p.GetProperty("prices").EnumerateArray().Select(x => x.GetProperty("to").GetDecimal()));
        var token = p.GetProperty("token").GetString();
        Assert.Equal(HttpStatusCode.Conflict, await s.W.StatusAsync("POST", s.Path, new { mainPrice = true, percent = 6, token }));
        Assert.Equal(HttpStatusCode.OK, await s.W.StatusAsync("POST", s.Path, new { mainPrice = true, percent = 5, token }));
        Assert.Equal("101:1050000.00 102:1000000.00 201:2100001.00 202:", await s.PricesAsync());
        Assert.Equal(HttpStatusCode.Conflict, await s.W.StatusAsync("POST", s.Path, new { mainPrice = true, percent = 5, token })); // Pressing twice doesn't raise twice.

        var second = new { mainPrice = true, amount = -50_000, floors = new[] { 2 }, buildings = new[] { s.X.Building }, types = new[] { s.X.Type }, token = "" };
        token = (await s.PreviewAsync(second)).GetProperty("token").GetString();
        Assert.Equal(HttpStatusCode.OK, await s.W.StatusAsync("POST", s.Path, new { second.mainPrice, second.amount, second.floors, second.buildings, second.types, token }));
        Assert.Equal("101:1050000.00 102:1000000.00 201:2050001.00 202:", await s.PricesAsync());
        Assert.Equal(2, (await s.W.GetAsync(s.Path)).GetArrayLength());
        Assert.Equal(1, (await s.PreviewAsync(new { mainPrice = true, amount = -2_000_000 })).GetProperty("tooLow").GetInt32());
        foreach (var bad in new object[] { new { mainPrice = true }, new { percent = 5 }, new { mainPrice = true, percent = 5, amount = 5 }, new { mainPrice = true, percent = -100 }, new { mainPrice = true, percent = 5, startsOn = "2020-01-01" }, new { mainPrice = true, percent = 5, buildings = new[] { Guid.NewGuid() } } })
            Assert.True(await s.W.StatusAsync("POST", s.Path + "/preview", bad) == HttpStatusCode.BadRequest, JsonSerializer.Serialize(bad));
        Assert.Equal(HttpStatusCode.Forbidden, await (await s.W.JoinAsync(api, "viewer")).StatusAsync("GET", s.Path));
    }

    [Fact]
    public async Task A_plans_own_prices_can_change_alone()
    {
        var s = await NewAsync();
        (await s.W.SendAsync("POST", $"/projects/{s.X.Project}/payment-plans", new { downPaymentPercent = 20, years = 7, ownPrices = true })).EnsureSuccessStatusCode();
        var plan = (await s.W.GetAsync($"/projects/{s.X.Project}")).GetProperty("paymentPlans").EnumerateArray().Single(p => p.GetProperty("years").GetInt32() == 7).GetProperty("id").GetGuid();
        (await s.W.SendAsync("PUT", $"/units/{s.X.Unit}/offer", new { price = 1_000_000, status = "available", version = (await s.W.UnitAsync(s.X)).GetProperty("version").GetString(), planPrices = new[] { new { planId = plan, price = 3_000_000 } } })).EnsureSuccessStatusCode();
        var token = (await s.PreviewAsync(new { plans = new[] { plan }, percent = -10 })).GetProperty("token").GetString();
        Assert.Equal(HttpStatusCode.OK, await s.W.StatusAsync("POST", s.Path, new { plans = new[] { plan }, percent = -10, token }));
        var unit = await s.W.UnitAsync(s.X);
        Assert.Equal((1_000_000, 2_700_000), (unit.GetProperty("price").GetDecimal(), unit.GetProperty("planPrices").GetProperty(plan.ToString()).GetDecimal()));
    }

    [Fact]
    public async Task A_planned_change_happens_by_itself_on_its_day()
    {
        var s = await NewAsync();
        var startsOn = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(3);
        for (var i = 0; i < 2; i++)
        {
            var token = (await s.PreviewAsync(new { mainPrice = true, percent = 5, startsOn })).GetProperty("token").GetString();
            Assert.Equal(HttpStatusCode.OK, await s.W.StatusAsync("POST", s.Path, new { mainPrice = true, percent = 5, startsOn, token }));
        }
        var schedule = api.Factory.Services.GetRequiredService<UnitSchedule>();
        await schedule.ChangePricesAsync(default);
        Assert.StartsWith("101:1000000.00", await s.PricesAsync());

        var planned = await s.W.GetAsync(s.Path);
        var stranger = await Workspace.RegisterAsync(api);
        Assert.Equal(HttpStatusCode.NotFound, await stranger.StatusAsync("DELETE", $"/price-changes/{planned[0].GetProperty("id")}"));
        Assert.Equal(HttpStatusCode.OK, await s.W.StatusAsync("DELETE", $"/price-changes/{planned[0].GetProperty("id")}"));
        await using (var db = api.CreateDb())
            await db.PriceChanges.IgnoreQueryFilters().Where(c => c.ProjectId == s.X.Project).ExecuteUpdateAsync(c => c.SetProperty(p => p.StartsOn, new DateOnly(2026, 1, 1)));
        await schedule.ChangePricesAsync(default);
        await schedule.ChangePricesAsync(default);
        Assert.Equal("101:1050000.00 102:1000000.00 201:2100001.00 202:", await s.PricesAsync());
        Assert.Equal(2, (await s.W.GetAsync(s.Path))[0].GetProperty("changed").GetInt32());
        Assert.Contains((await s.W.GetAsync("/activity")).GetProperty("items").EnumerateArray(), i => i.GetProperty("entityType").GetString() == "Unit" && i.GetProperty("userName").GetString() == "Test Owner" && i.GetProperty("action").GetString() == "updated");
    }
}
