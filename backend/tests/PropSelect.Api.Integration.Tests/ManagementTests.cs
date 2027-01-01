using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace PropSelect.Api.Integration.Tests;

[Collection(nameof(ApiCollection))]
public class ManagementTests(ApiFixture api)
{
    [Fact]
    public async Task Buyers_get_the_whatsapp_number_only_while_the_project_has_one()
    {
        var a = await Workspace.RegisterAsync(api);
        var x = await a.CreateInventoryAsync();
        async Task<HttpResponseMessage> SetAsync(string? number) =>
            await a.SendAsync("PUT", $"/projects/{x.Project}", Workspace.ProjectBody(x.Slug, (await a.GetAsync($"/projects/{x.Project}")).GetProperty("version").GetString(), whatsApp: number));
        async Task<string?> SeenAsync() =>
            (await Workspace.Browser(api).GetFromJsonAsync<JsonElement>($"/api/v1/public/projects/{x.Slug}")).GetProperty("whatsApp").GetString();
        Assert.Null(await SeenAsync());

        (await SetAsync("٠١١١٢٣٤٥٦٧٨")).EnsureSuccessStatusCode();
        Assert.Equal("+201112345678", await SeenAsync());

        foreach (var wrong in new[] { "12345", "https://evil.example", "+20101234567?text=x" })
        {
            var r = await SetAsync(wrong);
            Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
            Assert.Equal("phone", (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors").GetProperty("whatsApp")[0].GetString());
        }
        Assert.Equal("+201112345678", await SeenAsync());

        (await SetAsync(" ")).EnsureSuccessStatusCode();
        Assert.Null(await SeenAsync());
    }

    private static async Task<string?> CodeAsync(HttpResponseMessage r) => (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString();

    private static async Task<string?> FieldErrorAsync(HttpResponseMessage r, string field) =>
        (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors").GetProperty(field)[0].GetString();

    [Fact]
    public async Task A_price_change_reaches_the_public_page_and_unpublishing_hides_it()
    {
        var a = await Workspace.RegisterAsync(api);
        var x = await a.CreateInventoryAsync();
        var version = (await a.UnitAsync(x)).GetProperty("version").GetString();
        (await a.SendAsync("PUT", $"/units/{x.Unit}/offer", new { price = 2_500_000, status = "available", version })).EnsureSuccessStatusCode();
        var page = await a.Http.GetFromJsonAsync<JsonElement>($"/api/v1/public/projects/{x.Slug}/buildings/B1/units/101");
        Assert.Equal(2_500_000, page.GetProperty("unit").GetProperty("price").GetDecimal());

        (await a.SendAsync("POST", $"/projects/{x.Project}/unpublish")).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.NotFound, (await a.Http.GetAsync($"/api/v1/public/projects/{x.Slug}")).StatusCode);
    }

    [Fact]
    public async Task A_change_based_on_old_data_is_refused()
    {
        var a = await Workspace.RegisterAsync(api);
        var x = await a.CreateInventoryAsync();
        var unitVersion = (await a.UnitAsync(x)).GetProperty("version").GetString();
        var projectVersion = (await a.GetAsync($"/projects/{x.Project}")).GetProperty("version").GetString();

        Assert.Equal(HttpStatusCode.OK, await a.StatusAsync("PUT", $"/units/{x.Unit}/offer", new { price = 1, status = "sold", version = unitVersion }));
        var stale = await a.SendAsync("PUT", $"/units/{x.Unit}/offer", new { price = 2, status = "available", version = unitVersion });
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.Equal("changed", await CodeAsync(stale));
        Assert.Equal("sold", (await a.UnitAsync(x)).GetProperty("status").GetString());

        Assert.Equal(HttpStatusCode.OK, await a.StatusAsync("PUT", $"/projects/{x.Project}", Workspace.ProjectBody(x.Slug, projectVersion, "Renamed")));
        Assert.Equal(HttpStatusCode.Conflict, await a.StatusAsync("PUT", $"/projects/{x.Project}", Workspace.ProjectBody(x.Slug, projectVersion, "Lost")));
        Assert.Equal(HttpStatusCode.BadRequest, await a.StatusAsync("PUT", $"/units/{x.Unit}/offer", new { price = 2, status = "available" }));
    }

    [Fact]
    public async Task Duplicates_are_reported_on_their_field()
    {
        var a = await Workspace.RegisterAsync(api);
        var x = await a.CreateInventoryAsync();
        Assert.Equal("taken", await FieldErrorAsync(await a.SendAsync("POST", $"/buildings/{x.Building}/units", Workspace.UnitBody(x.Type)), "number"));
        Assert.Equal("taken", await FieldErrorAsync(await a.SendAsync("POST", $"/projects/{x.Project}/buildings", Workspace.BuildingBody()), "code"));
        // Public addresses are shared by every workspace.
        var b = await Workspace.RegisterAsync(api);
        Assert.Equal("taken", await FieldErrorAsync(await b.SendAsync("POST", "/projects", Workspace.ProjectBody(x.Slug)), "slug"));
    }

    [Fact]
    public async Task Records_in_use_are_not_deleted()
    {
        var a = await Workspace.RegisterAsync(api);
        var x = await a.CreateInventoryAsync();
        foreach (var path in new[] { $"/units/{x.Unit}", $"/unit-types/{x.Type}", $"/buildings/{x.Building}" })
        {
            var r = await a.SendAsync("DELETE", path);
            Assert.True(r.StatusCode == HttpStatusCode.Conflict, path);
            Assert.Equal("inUse", await CodeAsync(r));
        }
        var spare = await a.CreateAsync($"/projects/{x.Project}/buildings", Workspace.BuildingBody("B2"));
        Assert.Equal(HttpStatusCode.OK, await a.StatusAsync("DELETE", $"/buildings/{spare}"));
    }

    [Fact]
    public async Task Floors_follow_the_range_but_never_drop_units()
    {
        var a = await Workspace.RegisterAsync(api);
        var x = await a.CreateInventoryAsync(); // Floors 0 to 2, one unit on floor 1.
        var r = await a.SendAsync("PUT", $"/buildings/{x.Building}", Workspace.BuildingBody(low: 2, high: 4));
        Assert.Equal("floorInUse", await CodeAsync(r));
        (await a.SendAsync("PUT", $"/buildings/{x.Building}", Workspace.BuildingBody(low: -1, high: 1))).EnsureSuccessStatusCode();
        Assert.Equal([-1, 0, 1], (await a.GetAsync($"/buildings/{x.Building}")).GetProperty("floors").EnumerateArray().Select(f => f.GetInt32()));
    }

    [Theory]
    [InlineData(null, 3)]
    [InlineData(3, null)]
    [InlineData(5, 3)]
    [InlineData(0, 100_000_000)]
    [InlineData(-100_000_000, 0)]
    public async Task Impossible_floor_ranges_are_refused(int? low, int? high)
    {
        var a = await Workspace.RegisterAsync(api);
        var project = await a.CreateAsync("/projects", Workspace.ProjectBody($"p-{Guid.NewGuid():N}"[..20]));
        Assert.Equal(HttpStatusCode.BadRequest, await a.StatusAsync("POST", $"/projects/{project}/buildings", Workspace.BuildingBody(low: low, high: high)));
    }

    [Fact]
    public async Task Villas_have_no_floor_and_apartments_need_one()
    {
        var a = await Workspace.RegisterAsync(api);
        var x = await a.CreateInventoryAsync();
        var villa = await a.CreateAsync($"/projects/{x.Project}/buildings", Workspace.BuildingBody("V1", null, null));
        await a.CreateAsync($"/buildings/{villa}/units", Workspace.UnitBody(x.Type, "V1", floor: null));
        Assert.Equal(HttpStatusCode.BadRequest, await a.StatusAsync("POST", $"/buildings/{villa}/units", Workspace.UnitBody(x.Type, "V2", floor: 0)));
        Assert.Equal(HttpStatusCode.BadRequest, await a.StatusAsync("POST", $"/buildings/{x.Building}/units", Workspace.UnitBody(x.Type, "102", floor: null)));
        Assert.Equal(HttpStatusCode.BadRequest, await a.StatusAsync("POST", $"/buildings/{x.Building}/units", Workspace.UnitBody(x.Type, "103", floor: 9)));
    }

    [Fact]
    public async Task An_empty_project_cannot_be_published()
    {
        var a = await Workspace.RegisterAsync(api);
        var project = await a.CreateAsync("/projects", Workspace.ProjectBody($"p-{Guid.NewGuid():N}"[..20]));
        Assert.Equal("noUnits", await CodeAsync(await a.SendAsync("POST", $"/projects/{project}/publish")));
    }

    [Fact]
    public async Task History_records_who_changed_what_without_buyer_details()
    {
        var a = await Workspace.RegisterAsync(api);
        var x = await a.CreateInventoryAsync();
        var version = (await a.UnitAsync(x)).GetProperty("version").GetString();
        (await a.SendAsync("PUT", $"/units/{x.Unit}/offer", new { price = 1_200_000, status = "reserved", version })).EnsureSuccessStatusCode();
        (await a.SendAsync("PUT", $"/inquiries/{x.Inquiry}/status", new { status = "contacted" })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, await a.StatusAsync("PUT", $"/units/{x.Unit}/offer", new { price = 9, status = "sold", version }));

        var history = (await a.GetAsync("/activity")).GetProperty("items").EnumerateArray().ToList();
        Assert.All(history, h => Assert.Equal("Test Owner", h.GetProperty("userName").GetString()));
        var unit = Assert.Single(history, h => h.GetProperty("entityType").GetString() == "Unit" && h.GetProperty("action").GetString() == "updated");
        Assert.Equal("101", unit.GetProperty("label").GetString());
        Assert.Equal("""{"Price":["1000000","1200000"],"Status":["Available","Reserved"]}""", unit.GetProperty("changes").GetString());
        Assert.Contains(history, h => h.GetProperty("entityType").GetString() == "Inquiry" && h.GetProperty("changes").GetString() == """{"Status":["New","Contacted"]}""");

        await using var db = api.CreateDb();
        Assert.False(await db.AuditEntries.IgnoreQueryFilters().AnyAsync(e => e.Changes!.Contains("Private") || e.Label.Contains("Private") || e.Changes.Contains("2010")));
    }

    [Fact]
    public async Task New_inquiries_are_counted_for_this_workspace_and_only_for_people_who_handle_them()
    {
        var w = await Workspace.RegisterAsync(api);
        var other = await Workspace.RegisterAsync(api);
        var x = await w.CreateInventoryAsync();
        async Task<int> CountAsync(Workspace of) => (await of.GetAsync("/inquiries/new-count")).GetProperty("count").GetInt32();
        Assert.Equal((1, 0), (await CountAsync(w), await CountAsync(other)));

        (await w.SendAsync("PUT", $"/inquiries/{x.Inquiry}/status", new { status = "contacted" })).EnsureSuccessStatusCode();
        Assert.Equal(0, await CountAsync(w));
        Assert.Equal(System.Net.HttpStatusCode.Forbidden, await (await w.JoinAsync(api, "viewer")).StatusAsync("GET", "/inquiries/new-count"));
        Assert.Equal(System.Net.HttpStatusCode.NotFound, (await other.Http.GetAsync(w.Root + "/inquiries/new-count")).StatusCode);
    }

    [Fact]
    public async Task Inquiries_can_be_filtered_by_status()
    {
        var a = await Workspace.RegisterAsync(api);
        var x = await a.CreateInventoryAsync();
        (await a.SendAsync("PUT", $"/inquiries/{x.Inquiry}/status", new { status = "closed" })).EnsureSuccessStatusCode();
        Assert.Equal(0, (await a.GetAsync("/inquiries?status=new")).GetProperty("total").GetInt32());
        Assert.Equal(HttpStatusCode.BadRequest, await a.StatusAsync("GET", "/inquiries?status=nonsense"));
        var item = (await a.GetAsync("/inquiries?status=closed")).GetProperty("items")[0];
        Assert.Equal("101", item.GetProperty("unitNumber").GetString());
        Assert.Equal("Private Buyer", item.GetProperty("fullName").GetString());
    }
}
