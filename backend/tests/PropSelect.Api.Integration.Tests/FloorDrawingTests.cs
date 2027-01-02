using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PropSelect.Domain.Buildings;

namespace PropSelect.Api.Integration.Tests;

[Collection(nameof(ApiCollection))]
public class FloorDrawingTests(ApiFixture api)
{
    private static readonly object[] Square = [new { x = 0.1, y = 0.1 }, new { x = 0.3, y = 0.1 }, new { x = 0.3, y = 0.3 }];

    private static byte[] Svg(int width = 200, string color = "#ccc") =>
        Encoding.UTF8.GetBytes($"<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 {width} 100\"><rect width=\"40\" height=\"30\" fill=\"{color}\"/></svg>");

    private static Task<HttpResponseMessage> UploadAsync(Workspace w, Inventory x, int floor, byte[]? file = null, string? rowVersion = null)
    {
        var form = new MultipartFormDataContent { { new ByteArrayContent(file ?? Svg()), "file", "floor.svg" } };
        if (rowVersion is not null) form.Add(new StringContent(rowVersion), "rowVersion");
        return w.Http.PostAsync($"{w.Root}/buildings/{x.Building}/floor-drawings/{floor}/upload", form);
    }

    private static async Task<JsonElement?> DrawingAsync(Workspace w, Inventory x, int floor)
    {
        var found = (await w.GetAsync($"/buildings/{x.Building}/floor-drawings")).EnumerateArray().Where(d => d.GetProperty("floor").GetInt32() == floor).ToList();
        return found.Count == 0 ? null : found[0];
    }

    private static async Task<string> VersionAsync(Workspace w, Inventory x, int floor) => (await DrawingAsync(w, x, floor))!.Value.GetProperty("rowVersion").GetString()!;

    private static async Task<HttpResponseMessage> MarkAsync(Workspace w, Inventory x, int floor, params Guid[] units) =>
        await w.SendAsync("PUT", $"/buildings/{x.Building}/floor-drawings/{floor}/shapes", new { rowVersion = await VersionAsync(w, x, floor), shapes = units.Select(u => new { unitId = u, points = Square }) });

    private static async Task<HttpResponseMessage> ShowAsync(Workspace w, Inventory x, int floor, bool visible = true) =>
        await w.SendAsync("PUT", $"/buildings/{x.Building}/floor-drawings/{floor}/visible", new { rowVersion = await VersionAsync(w, x, floor), visible });

    private async Task<JsonElement[]> PublicAsync(Inventory x) =>
        [.. (await Workspace.Browser(api).GetFromJsonAsync<JsonElement>($"/api/v1/public/projects/{x.Slug}/buildings/B1")).GetProperty("floorDrawings").EnumerateArray()];

    private static string Numbers(JsonElement drawing) => string.Join(",", drawing.GetProperty("shapes").EnumerateArray().Select(s => s.GetProperty("unitNumber").GetString()));

    private static async Task<string?> CodeAsync(HttpResponseMessage r)
    {
        Assert.Equal(HttpStatusCode.Conflict, r.StatusCode);
        return (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString();
    }

    /// <summary>Floor 1 has a drawing with unit 101 marked. Nothing is shown yet.</summary>
    private async Task<(Workspace W, Inventory X)> NewAsync()
    {
        var w = await Workspace.RegisterAsync(api);
        var x = await w.CreateInventoryAsync();
        (await UploadAsync(w, x, 1)).EnsureSuccessStatusCode();
        (await MarkAsync(w, x, 1, x.Unit)).EnsureSuccessStatusCode();
        return (w, x);
    }

    [Fact]
    public async Task Buyers_see_a_floor_only_while_it_is_shown()
    {
        var (w, x) = await NewAsync();
        var buyer = Workspace.Browser(api);
        var file = (await DrawingAsync(w, x, 1))!.Value.GetProperty("fileId").GetGuid();
        var url = $"/api/v1/public/projects/{x.Slug}/floor-plans/{file}";
        Assert.Empty(await PublicAsync(x));
        Assert.Equal(HttpStatusCode.NotFound, (await buyer.GetAsync(url)).StatusCode);

        (await ShowAsync(w, x, 1)).EnsureSuccessStatusCode();
        var shown = Assert.Single(await PublicAsync(x));
        Assert.Equal((1, url, "101"), (shown.GetProperty("floor").GetInt32(), shown.GetProperty("imageUrl").GetString(), Numbers(shown)));
        Assert.Equal("image/svg+xml", (await buyer.GetAsync(url)).Content.Headers.ContentType!.MediaType);
        // The status is the unit's own, and nothing internal is given away.
        Assert.DoesNotContain(x.Unit.ToString(), shown.GetRawText());
        Assert.DoesNotContain("available", shown.GetRawText());

        (await ShowAsync(w, x, 1, false)).EnsureSuccessStatusCode();
        Assert.Empty(await PublicAsync(x));
        Assert.Equal(HttpStatusCode.NotFound, (await buyer.GetAsync(url)).StatusCode);

        (await ShowAsync(w, x, 1)).EnsureSuccessStatusCode();
        (await w.SendAsync("POST", $"/projects/{x.Project}/unpublish")).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.NotFound, (await buyer.GetAsync(url)).StatusCode);
    }

    [Fact]
    public async Task Units_that_are_not_for_sale_or_moved_away_are_not_shown()
    {
        var (w, x) = await NewAsync();
        var second = await w.CreateAsync($"/buildings/{x.Building}/units", Workspace.UnitBody(x.Type, "102"));
        var hidden = await w.CreateAsync($"/buildings/{x.Building}/units", Workspace.UnitBody(x.Type, "103", status: "notForSale"));
        (await MarkAsync(w, x, 1, x.Unit, second, hidden)).EnsureSuccessStatusCode();
        (await ShowAsync(w, x, 1)).EnsureSuccessStatusCode();
        Assert.Equal("101,102", Numbers((await PublicAsync(x)).Single()));

        var version = (await w.UnitAsync(x)).GetProperty("version").GetString();
        (await w.SendAsync("PUT", $"/units/{x.Unit}", Workspace.UnitBody(x.Type, "101", floor: 2, version: version))).EnsureSuccessStatusCode();
        Assert.Equal("102", Numbers((await PublicAsync(x)).Single()));
        Assert.Equal(2, (await DrawingAsync(w, x, 1))!.Value.GetProperty("shapes").GetArrayLength());

        // An editor that still has the unit open can save. A unit that is gone leaves no shape behind.
        (await MarkAsync(w, x, 1, x.Unit, second)).EnsureSuccessStatusCode();
        Assert.Equal(1, (await DrawingAsync(w, x, 1))!.Value.GetProperty("shapes").GetArrayLength());
        (await w.SendAsync("DELETE", $"/units/{second}")).EnsureSuccessStatusCode();
        Assert.Empty(await PublicAsync(x));
    }

    [Fact]
    public async Task Unusable_changes_are_refused()
    {
        var (w, x) = await NewAsync();
        Assert.Equal(HttpStatusCode.NotFound, (await UploadAsync(w, x, 9)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await UploadAsync(w, x, 2, "not a drawing"u8.ToArray())).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await MarkAsync(w, x, 1, x.Unit, x.Unit)).StatusCode);

        (await UploadAsync(w, x, 2)).EnsureSuccessStatusCode();
        Assert.Equal("noUnitShapes", await CodeAsync(await ShowAsync(w, x, 2)));

        var old = await VersionAsync(w, x, 1);
        (await MarkAsync(w, x, 1, x.Unit)).EnsureSuccessStatusCode();
        Assert.Equal("changed", await CodeAsync(await w.SendAsync("PUT", $"/buildings/{x.Building}/floor-drawings/1/shapes", new { rowVersion = old, shapes = Array.Empty<object>() })));
        Assert.Equal("changed", await CodeAsync(await UploadAsync(w, x, 1, rowVersion: old)));
    }

    [Fact]
    public async Task A_new_drawing_keeps_the_shapes_only_if_it_has_the_same_proportions()
    {
        var (w, x) = await NewAsync();
        (await ShowAsync(w, x, 1)).EnsureSuccessStatusCode();
        (await UploadAsync(w, x, 1, Svg(color: "#abc"), await VersionAsync(w, x, 1))).EnsureSuccessStatusCode();
        Assert.Equal("101", Numbers((await PublicAsync(x)).Single()));

        var answer = await (await UploadAsync(w, x, 1, Svg(width: 100), await VersionAsync(w, x, 1))).Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(answer.GetProperty("shapesRemoved").GetBoolean());
        Assert.Empty(await PublicAsync(x));
        Assert.False((await DrawingAsync(w, x, 1))!.Value.GetProperty("isVisible").GetBoolean());
    }

    [Fact]
    public async Task A_floor_is_copied_to_the_units_the_person_matched()
    {
        var (w, x) = await NewAsync();
        var above = await w.CreateAsync($"/buildings/{x.Building}/units", Workspace.UnitBody(x.Type, "201", floor: 2));
        var ground = await w.CreateAsync($"/buildings/{x.Building}/units", Workspace.UnitBody(x.Type, "G1", floor: 0));
        async Task<HttpResponseMessage> Copy(bool visible, params object[] floors) =>
            await w.SendAsync("POST", $"/buildings/{x.Building}/floor-drawings/1/copy", new { rowVersion = await VersionAsync(w, x, 1), visible, floors });
        object To(int floor, Guid unit, string? rowVersion = null) => new { floor, rowVersion, units = new[] { new { from = x.Unit, to = unit } } };

        // All floors or none: the second match is a unit of another floor.
        Assert.Equal("changed", await CodeAsync(await Copy(true, To(2, above), To(0, above))));
        Assert.Null(await DrawingAsync(w, x, 2));
        Assert.Equal(HttpStatusCode.BadRequest, (await Copy(true, To(1, x.Unit))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Copy(true)).StatusCode);

        (await Copy(true, To(2, above), To(0, ground))).EnsureSuccessStatusCode();
        Assert.Equal(["G1", "201"], (await PublicAsync(x)).Select(Numbers)); // The copied floor itself was never shown.
        Assert.Equal((await DrawingAsync(w, x, 1))!.Value.GetProperty("fileId").GetGuid(), (await DrawingAsync(w, x, 2))!.Value.GetProperty("fileId").GetGuid());

        // A floor that already has a drawing is replaced only by someone who saw it.
        Assert.Equal("changed", await CodeAsync(await Copy(false, To(2, above))));
        (await Copy(false, To(2, above, await VersionAsync(w, x, 2)))).EnsureSuccessStatusCode();
        Assert.Equal(["G1"], (await PublicAsync(x)).Select(Numbers));
    }

    [Fact]
    public async Task All_drawings_are_copied_to_other_buildings_whose_units_match()
    {
        var (w, x) = await NewAsync();
        var above = await w.CreateAsync($"/buildings/{x.Building}/units", Workspace.UnitBody(x.Type, "201", floor: 2));
        (await UploadAsync(w, x, 2)).EnsureSuccessStatusCode();
        (await MarkAsync(w, x, 2, above)).EnsureSuccessStatusCode();
        var other = await w.CreateAsync($"/projects/{x.Project}/unit-types", new { nameEn = "Studio", nameAr = "استوديو" });
        async Task<Guid> Building(string code, params (string Number, int Floor, Guid Type)[] units)
        {
            var id = await w.CreateAsync($"/projects/{x.Project}/buildings", Workspace.BuildingBody(code));
            foreach (var u in units) await w.CreateAsync($"/buildings/{id}/units", Workspace.UnitBody(u.Type, u.Number, u.Floor));
            return id;
        }
        var same = await Building("B2", ("B2-101", 1, x.Type), ("201", 2, x.Type));
        var runsOn = await Building("B3", ("7", 1, x.Type), ("8", 2, other));
        var different = await Building("B4", ("1", 1, x.Type), ("2", 1, x.Type));
        async Task<Dictionary<Guid, JsonElement>> Matches() => (await w.GetAsync($"/buildings/{x.Building}/floor-drawings/buildings")).EnumerateArray().ToDictionary(m => m.GetProperty("id").GetGuid());
        static string Counts(JsonElement m) => string.Join(",", new[] { "marked", "matched", "otherType", "replaces" }.Select(n => m.GetProperty(n).GetInt32()).Append(m.GetProperty("byOrder").GetArrayLength()));
        Task<HttpResponseMessage> Copy(bool visible, params (Guid Id, JsonElement Match)[] to) =>
            w.SendAsync("POST", $"/buildings/{x.Building}/floor-drawings/buildings", new { visible, buildings = to.Select(t => new { id = t.Id, token = t.Match.GetProperty("token").GetString() }) });

        var found = await Matches();
        Assert.Equal(("2,2,0,0,0", "2,2,1,0,2", "2,0,0,0,0"), (Counts(found[same]), Counts(found[runsOn]), Counts(found[different])));
        Assert.Equal(HttpStatusCode.BadRequest, (await Copy(true)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Copy(true, (same, found[same]), (same, found[same]))).StatusCode);

        // All buildings or none.
        Assert.Equal("changed", await CodeAsync(await Copy(true, (same, found[same]), (different, found[different]))));
        Assert.Null(await DrawingAsync(w, x with { Building = same }, 1));

        (await Copy(true, (same, found[same]), (runsOn, found[runsOn]))).EnsureSuccessStatusCode();
        var shown = (await Workspace.Browser(api).GetFromJsonAsync<JsonElement>($"/api/v1/public/projects/{x.Slug}/buildings/B2")).GetProperty("floorDrawings").EnumerateArray().Select(Numbers);
        Assert.Equal(["B2-101", "201"], shown);
        Assert.Equal((await DrawingAsync(w, x, 1))!.Value.GetProperty("fileId").GetGuid(), (await DrawingAsync(w, x with { Building = runsOn }, 1))!.Value.GetProperty("fileId").GetGuid());

        // What was confirmed before is out of date now, because these buildings have drawings.
        Assert.Equal("changed", await CodeAsync(await Copy(false, (same, found[same]))));
        found = await Matches();
        Assert.Equal("2,2,0,2,0", Counts(found[same]));
        (await Copy(false, (same, found[same]))).EnsureSuccessStatusCode();
        var copy = (await DrawingAsync(w, x with { Building = same }, 1))!.Value;
        Assert.Equal((false, 1), (copy.GetProperty("isVisible").GetBoolean(), copy.GetProperty("shapes").GetArrayLength()));

        // So is a list from before the copied building itself changed.
        found = await Matches();
        (await MarkAsync(w, x, 1, x.Unit)).EnsureSuccessStatusCode();
        Assert.Equal("changed", await CodeAsync(await Copy(false, (same, found[same]))));
        Assert.Equal(HttpStatusCode.Forbidden, await (await w.JoinAsync(api, "salesManager")).StatusAsync("GET", $"/buildings/{x.Building}/floor-drawings/buildings"));
    }

    [Fact]
    public async Task Drawings_go_with_their_floor_and_files_with_their_last_use()
    {
        var (w, x) = await NewAsync();
        var above = await w.CreateAsync($"/buildings/{x.Building}/units", Workspace.UnitBody(x.Type, "201", floor: 2));
        (await w.SendAsync("POST", $"/buildings/{x.Building}/floor-drawings/1/copy", new { rowVersion = await VersionAsync(w, x, 1), visible = false, floors = new[] { new { floor = 2, units = new[] { new { from = x.Unit, to = above } } } } })).EnsureSuccessStatusCode();
        var file = (await DrawingAsync(w, x, 1))!.Value.GetProperty("fileId").GetGuid();
        async Task<bool> Stored()
        {
            await using var db = api.CreateDb();
            return await db.PlanFiles.IgnoreQueryFilters().AnyAsync(f => f.Id == file);
        }

        (await w.SendAsync("DELETE", $"/units/{above}")).EnsureSuccessStatusCode();
        (await w.SendAsync("PUT", $"/buildings/{x.Building}", Workspace.BuildingBody(high: 1))).EnsureSuccessStatusCode();
        Assert.Null(await DrawingAsync(w, x, 2));
        Assert.True(await Stored());
        (await w.SendAsync("POST", $"/buildings/{x.Building}/floor-drawings/1/remove", new { rowVersion = await VersionAsync(w, x, 1) })).EnsureSuccessStatusCode();
        Assert.False(await Stored());

        var empty = await w.CreateAsync($"/projects/{x.Project}/buildings", Workspace.BuildingBody("B2"));
        (await UploadAsync(w, x with { Building = empty }, 1)).EnsureSuccessStatusCode();
        (await w.SendAsync("DELETE", $"/buildings/{empty}")).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task Only_people_who_manage_projects_change_drawings()
    {
        var (w, x) = await NewAsync();
        var sales = await w.JoinAsync(api, "salesManager");
        Assert.Equal(HttpStatusCode.OK, await sales.StatusAsync("GET", $"/buildings/{x.Building}/floor-drawings"));
        Assert.Equal(HttpStatusCode.Forbidden, (await UploadAsync(sales, x, 2)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await MarkAsync(sales, x, 1)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await ShowAsync(sales, x, 1)).StatusCode);

        var outsider = await Workspace.RegisterAsync(api);
        var file = (await DrawingAsync(w, x, 1))!.Value.GetProperty("fileId").GetGuid();
        Assert.Equal(HttpStatusCode.NotFound, (await UploadAsync(outsider, x, 1)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, await outsider.StatusAsync("GET", $"/buildings/{x.Building}/floor-drawings/files/{file}"));
        Assert.Equal(HttpStatusCode.OK, await sales.StatusAsync("GET", $"/buildings/{x.Building}/floor-drawings/files/{file}"));
    }

    [Fact]
    public async Task The_database_refuses_a_shape_for_another_buildings_unit()
    {
        var (w, x) = await NewAsync();
        var second = await w.CreateAsync($"/projects/{x.Project}/buildings", Workspace.BuildingBody("B2"));
        var other = await w.CreateAsync($"/buildings/{second}/units", Workspace.UnitBody(x.Type));
        await using var db = api.CreateDb();
        var layout = await db.FloorLayouts.IgnoreQueryFilters().SingleAsync(l => l.BuildingId == x.Building);
        db.FloorLayoutShapes.Add(new FloorLayoutShape(layout.TenantId, x.Building, layout.Id, other, [new(0, 0), new(1, 0), new(1, 1)]));
        var refused = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        Assert.Contains("FK_FloorLayoutShapes_Units", refused.InnerException!.Message);
    }
}
