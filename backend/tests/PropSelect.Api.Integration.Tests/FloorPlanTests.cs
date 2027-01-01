using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace PropSelect.Api.Integration.Tests;

[Collection(nameof(ApiCollection))]
public class FloorPlanTests(ApiFixture api)
{
    private static byte[] Svg(string color = "#ccc") =>
        Encoding.UTF8.GetBytes($"<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 200 100\"><script>alert(1)</script><rect width=\"40\" height=\"30\" fill=\"{color}\"/></svg>");

    private static Task<HttpResponseMessage> UploadAsync(Workspace w, Guid type, byte[] file) =>
        w.Http.PostAsync($"{w.Root}/unit-types/{type}/floor-plan", new MultipartFormDataContent { { new ByteArrayContent(file), "file", "plan.png" } });

    private static async Task<Guid?> FileAsync(Workspace w, Inventory x, Guid type)
    {
        var found = (await w.GetAsync($"/projects/{x.Project}/unit-types")).EnumerateArray().Single(t => t.GetProperty("id").GetGuid() == type).GetProperty("floorPlanFileId");
        return found.ValueKind == JsonValueKind.Null ? null : found.GetGuid();
    }

    private async Task<string?> PublicUrlAsync(Inventory x, string unit) =>
        (await Workspace.Browser(api).GetFromJsonAsync<JsonElement>($"/api/v1/public/projects/{x.Slug}/buildings/B1/units/{unit}")).GetProperty("floorPlanUrl").GetString();

    private async Task<(Workspace W, Inventory X, Guid Type)> NewAsync()
    {
        var w = await Workspace.RegisterAsync(api);
        var x = await w.CreateInventoryAsync();
        var type = await w.CreateAsync($"/projects/{x.Project}/unit-types", new { nameEn = "Studio", nameAr = "استوديو" });
        await w.CreateAsync($"/buildings/{x.Building}/units", Workspace.UnitBody(type, "901"));
        await w.SendAsync("POST", $"/projects/{x.Project}/publish");
        return (w, x, type);
    }

    [Fact]
    public async Task Buyers_see_the_current_floor_plan_and_only_that_one()
    {
        var (w, x, type) = await NewAsync();
        Assert.Null(await PublicUrlAsync(x, "901"));

        var uploaded = await UploadAsync(w, type, Svg());
        Assert.True((await uploaded.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("partsLeftOut").GetBoolean());
        var first = (await PublicUrlAsync(x, "901"))!;
        var buyer = Workspace.Browser(api);
        var shown = await buyer.GetAsync(first);
        Assert.Equal("image/svg+xml", shown.Content.Headers.ContentType!.MediaType);
        Assert.Contains("sandbox", shown.Headers.GetValues("Content-Security-Policy").Single());
        Assert.DoesNotContain("script", await shown.Content.ReadAsStringAsync());

        (await UploadAsync(w, type, Svg("#abc"))).EnsureSuccessStatusCode();
        var second = (await PublicUrlAsync(x, "901"))!;
        Assert.Contains("#abc", await buyer.GetStringAsync(second));
        Assert.Equal(HttpStatusCode.NotFound, (await buyer.GetAsync(first)).StatusCode);

        (await w.SendAsync("POST", $"/projects/{x.Project}/unpublish")).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.NotFound, (await buyer.GetAsync(second)).StatusCode);
        (await w.SendAsync("POST", $"/projects/{x.Project}/publish")).EnsureSuccessStatusCode();

        (await w.SendAsync("DELETE", $"/unit-types/{type}/floor-plan")).EnsureSuccessStatusCode();
        Assert.Null(await PublicUrlAsync(x, "901"));
        Assert.Equal(HttpStatusCode.NotFound, (await buyer.GetAsync(second)).StatusCode);
    }

    [Fact]
    public async Task A_floor_plan_that_no_public_unit_uses_stays_private()
    {
        var (w, x, _) = await NewAsync();
        var unused = await w.CreateAsync($"/projects/{x.Project}/unit-types", new { nameEn = "Secret", nameAr = "سري" });
        (await UploadAsync(w, unused, Svg())).EnsureSuccessStatusCode();
        var url = $"/api/v1/public/projects/{x.Slug}/floor-plans/{await FileAsync(w, x, unused)}";
        Assert.Equal(HttpStatusCode.NotFound, (await Workspace.Browser(api).GetAsync(url)).StatusCode);

        await w.CreateAsync($"/buildings/{x.Building}/units", Workspace.UnitBody(unused, "902", status: "notForSale"));
        Assert.Equal(HttpStatusCode.NotFound, (await Workspace.Browser(api).GetAsync(url)).StatusCode);

        await w.CreateAsync($"/buildings/{x.Building}/units", Workspace.UnitBody(unused, "903"));
        Assert.Equal(HttpStatusCode.OK, (await Workspace.Browser(api).GetAsync(url)).StatusCode);
    }

    [Fact]
    public async Task Floor_plans_and_masterplans_do_not_delete_each_others_files()
    {
        var (w, x, type) = await NewAsync();
        (await UploadAsync(w, type, Svg())).EnsureSuccessStatusCode();
        var plan = $"/projects/{x.Project}/masterplan";
        (await w.Http.PostAsync($"{w.Root}{plan}/upload", new MultipartFormDataContent { { new ByteArrayContent(Svg()), "file", "plan.svg" } })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.OK, await w.StatusAsync("GET", $"/unit-types/{type}/floor-plan/{await FileAsync(w, x, type)}"));

        (await UploadAsync(w, type, Svg("#abc"))).EnsureSuccessStatusCode();
        var draft = (await w.GetAsync(plan)).GetProperty("draft");
        Assert.Equal(HttpStatusCode.OK, await w.StatusAsync("GET", $"{plan}/files/{draft.GetProperty("fileId").GetGuid()}"));

        // Nothing is left behind once both are gone.
        (await w.SendAsync("POST", $"{plan}/draft/discard", new { rowVersion = draft.GetProperty("rowVersion").GetString() })).EnsureSuccessStatusCode();
        var spare = await w.CreateAsync($"/projects/{x.Project}/unit-types", new { nameEn = "Spare", nameAr = "إضافي" });
        (await UploadAsync(w, spare, Svg())).EnsureSuccessStatusCode();
        (await w.SendAsync("DELETE", $"/unit-types/{spare}")).EnsureSuccessStatusCode();
        await using var db = api.CreateDb();
        var tenant = (await db.Tenants.SingleAsync(t => t.Slug == w.Slug)).Id;
        Assert.Equal(1, await db.PlanFiles.IgnoreQueryFilters().CountAsync(f => f.TenantId == tenant));
    }

    [Fact]
    public async Task Roles_other_workspaces_and_unusable_files_are_refused()
    {
        var (w, x, type) = await NewAsync();
        (await UploadAsync(w, type, Svg())).EnsureSuccessStatusCode();
        var file = await FileAsync(w, x, type);
        var sales = await w.JoinAsync(api, "salesManager");
        Assert.Equal(HttpStatusCode.OK, await sales.StatusAsync("GET", $"/unit-types/{type}/floor-plan/{file}"));
        var (other, _, own) = await NewAsync();
        foreach (var (who, expected) in new[] { (sales, HttpStatusCode.Forbidden), (other, HttpStatusCode.NotFound) })
        {
            Assert.Equal(expected, (await UploadAsync(who, type, Svg())).StatusCode);
            Assert.Equal(expected, await who.StatusAsync("DELETE", $"/unit-types/{type}/floor-plan"));
        }
        Assert.Equal(HttpStatusCode.NotFound, await other.StatusAsync("GET", $"/unit-types/{type}/floor-plan/{file}"));
        Assert.Equal(HttpStatusCode.NotFound, await other.StatusAsync("GET", $"/unit-types/{own}/floor-plan/{file}"));

        var refused = await UploadAsync(w, type, "%PDF-1.7"u8.ToArray());
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Equal("pdf", (await refused.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors").GetProperty("file")[0].GetString());
        Assert.Equal(file, await FileAsync(w, x, type)); // The old plan stays.
    }
}
