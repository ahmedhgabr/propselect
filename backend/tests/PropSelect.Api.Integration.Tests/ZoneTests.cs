using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ClosedXML.Excel;

namespace PropSelect.Api.Integration.Tests;

[Collection(nameof(ApiCollection))]
public class ZoneTests(ApiFixture api)
{
    private static readonly byte[] Drawing = "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 200 100\"><rect x=\"20\" y=\"20\" width=\"40\" height=\"30\"/></svg>"u8.ToArray();
    private static object[] Square(double x = 0.1) => [new { x, y = 0.1 }, new { x = x + 0.2, y = 0.1 }, new { x = x + 0.2, y = 0.4 }];

    /// <summary>A published project with buildings B1 (which has unit 101) and B2, and a word for its zones.</summary>
    private async Task<(Workspace W, Inventory X, Guid Second)> NewAsync(string? en = "Zone", string? ar = "منطقة")
    {
        var w = await Workspace.RegisterAsync(api);
        var x = await w.CreateInventoryAsync();
        var second = await w.CreateAsync($"/projects/{x.Project}/buildings", Building("B2"));
        if (en is not null) (await NameAsync(w, x, en, ar)).EnsureSuccessStatusCode();
        return (w, x, second);
    }

    private static object Building(string code, string? zone = null) => new { code, nameEn = "Building", nameAr = "مبنى", lowestFloor = 0, highestFloor = 2, zone };

    private static async Task<HttpResponseMessage> NameAsync(Workspace w, Inventory x, string? en, string? ar) => await w.SendAsync("PUT", $"/projects/{x.Project}", new
    {
        code = "P1", slug = x.Slug, nameEn = "Project", nameAr = "مشروع", locationEn = "Cairo", locationAr = "القاهرة", currency = "EGP", showPrices = true,
        zoneWordEn = en, zoneWordAr = ar, version = (await w.GetAsync($"/projects/{x.Project}")).GetProperty("version").GetString(),
    });

    private static async Task<IEnumerable<string?>> ZonesAsync(Workspace w, Inventory x) =>
        (await w.GetAsync($"/projects/{x.Project}")).GetProperty("buildings").EnumerateArray().Select(b => b.GetProperty("zone").GetString()).ToList();

    private static async Task<string?> AssignAsync(Workspace w, Inventory x, string? zone, params Guid[] buildingIds)
    {
        var r = await w.SendAsync("PUT", $"/projects/{x.Project}/zones", new { buildingIds, zone });
        r.EnsureSuccessStatusCode();
        return (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("zone").GetString();
    }

    private static Task<HttpResponseMessage> RenameAsync(Workspace w, Inventory x, string from, string to) => w.SendAsync("POST", $"/projects/{x.Project}/zones/rename", new { from, to });

    private static async Task<string?> ErrorAsync(HttpResponseMessage r, string field)
    {
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        return (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors").GetProperty(field)[0].GetString();
    }

    private static Task<HttpResponseMessage> UploadAsync(Workspace w, Inventory x, string? rowVersion = null)
    {
        var form = new MultipartFormDataContent { { new ByteArrayContent(Drawing), "file", "plan.svg" } };
        if (rowVersion is not null) form.Add(new StringContent(rowVersion), "rowVersion");
        return w.Http.PostAsync($"{w.Root}/projects/{x.Project}/masterplan/upload", form);
    }

    private static async Task<JsonElement> DraftAsync(Workspace w, Inventory x) => (await w.GetAsync($"/projects/{x.Project}/masterplan")).GetProperty("draft");

    private static async Task<HttpResponseMessage> SaveAsync(Workspace w, Inventory x, object? borders) => await w.SendAsync("PUT", $"/projects/{x.Project}/masterplan/draft",
        new { rowVersion = (await DraftAsync(w, x)).GetProperty("rowVersion").GetString(), shapes = new[] { new { buildingId = x.Building, points = Square() } }, borders });

    private static async Task PublishAsync(Workspace w, Inventory x) => (await w.SendAsync("POST", $"/projects/{x.Project}/masterplan/draft/publish",
        new { rowVersion = (await DraftAsync(w, x)).GetProperty("rowVersion").GetString() })).EnsureSuccessStatusCode();

    private static IEnumerable<string?> Borders(JsonElement plan) => plan.GetProperty("borders").EnumerateArray().Select(b => b.GetProperty("zone").GetString()).ToList();
    private static Task<JsonElement> PublicAsync(Workspace w, Inventory x, string rest = "") => w.Http.GetFromJsonAsync<JsonElement>($"/api/v1/public/projects/{x.Slug}{rest}");

    [Fact]
    public async Task Buyers_see_zones_in_the_project_s_own_words_only_while_it_uses_them()
    {
        var (w, x, second) = await NewAsync("Group", "مجموعة");
        Assert.Equal("91", await AssignAsync(w, x, " 91 ", x.Building));
        var project = await PublicAsync(w, x);
        Assert.Equal("مجموعة", project.GetProperty("zoneWord").GetProperty("ar").GetString());
        Assert.Equal(["91", null], project.GetProperty("buildings").EnumerateArray().Select(b => b.GetProperty("zone").GetString()));
        Assert.Equal("Group 91", (await PublicAsync(w, x, "/buildings/B1")).GetProperty("zone").GetProperty("en").GetString());
        Assert.Equal("مجموعة 91", (await PublicAsync(w, x, "/buildings/B1/units/101")).GetProperty("zone").GetProperty("ar").GetString());
        Assert.Equal(JsonValueKind.Null, (await PublicAsync(w, x, "/buildings/B2")).GetProperty("zone").ValueKind);
        Assert.Equal("Group 91", (await w.GetAsync("/inquiries")).GetProperty("items")[0].GetProperty("zone").GetProperty("en").GetString());

        // Without a word nothing is shown, but the names are there again when the project uses zones again.
        (await NameAsync(w, x, "", null)).EnsureSuccessStatusCode();
        (await w.SendAsync("PUT", $"/buildings/{x.Building}", Building("B1"))).EnsureSuccessStatusCode();
        project = await PublicAsync(w, x);
        Assert.Equal(JsonValueKind.Null, project.GetProperty("zoneWord").ValueKind);
        Assert.DoesNotContain("\"91\"", project.GetRawText());
        Assert.Equal(JsonValueKind.Null, (await PublicAsync(w, x, "/buildings/B1")).GetProperty("zone").ValueKind);
        Assert.Equal(["91", null], await ZonesAsync(w, x));

        Assert.Equal("required", await ErrorAsync(await NameAsync(w, x, "Zone", ""), "zoneWordAr"));
        Assert.Equal("tooLong", await ErrorAsync(await NameAsync(w, x, new string('z', 31), "منطقة"), "zoneWordEn"));
    }

    [Fact]
    public async Task One_zone_has_one_spelling_and_a_rename_never_joins_two()
    {
        var (w, x, second) = await NewAsync();
        await AssignAsync(w, x, "North", x.Building);
        Assert.Equal("North", await AssignAsync(w, x, "NORTH", second));
        (await w.SendAsync("PUT", $"/buildings/{second}", Building("B2", "north"))).EnsureSuccessStatusCode();
        Assert.Equal(["North", "North"], await ZonesAsync(w, x));

        (await RenameAsync(w, x, "North", "NORTH")).EnsureSuccessStatusCode();
        Assert.Equal(["NORTH", "NORTH"], await ZonesAsync(w, x));
        await AssignAsync(w, x, "South", second);
        Assert.Equal("taken", await ErrorAsync(await RenameAsync(w, x, "NORTH", "south"), "to"));
        Assert.Equal("required", await ErrorAsync(await RenameAsync(w, x, "NORTH", " "), "to"));
        Assert.Equal(HttpStatusCode.NotFound, (await RenameAsync(w, x, "East", "West")).StatusCode);
        Assert.Null(await AssignAsync(w, x, "", x.Building, second));
        Assert.Equal([null, null], await ZonesAsync(w, x));
        Assert.Equal("tooLong", await ErrorAsync(await w.SendAsync("PUT", $"/projects/{x.Project}/zones", new { buildingIds = new[] { second }, zone = new string('9', 31) }), "zone"));
        Assert.Equal("tooLong", await ErrorAsync(await w.SendAsync("PUT", $"/buildings/{second}", Building("B2", new string('9', 31))), "zone"));
    }

    [Fact]
    public async Task An_adjusted_border_stays_with_its_version_and_follows_a_rename()
    {
        var (w, x, second) = await NewAsync();
        await AssignAsync(w, x, "91", x.Building);
        (await UploadAsync(w, x)).EnsureSuccessStatusCode();
        // A border of a zone that no building has is left out.
        (await SaveAsync(w, x, new[] { new { zone = "91", points = Square() }, new { zone = "92", points = Square(0.5) } })).EnsureSuccessStatusCode();
        Assert.Equal(["91"], Borders(await DraftAsync(w, x)));
        Assert.Equal(JsonValueKind.Null, (await PublicAsync(w, x)).GetProperty("masterplan").ValueKind);
        await PublishAsync(w, x);
        Assert.Equal(["91"], Borders((await PublicAsync(w, x)).GetProperty("masterplan")));

        (await RenameAsync(w, x, "91", "A")).EnsureSuccessStatusCode();
        Assert.Equal(["A"], Borders((await PublicAsync(w, x)).GetProperty("masterplan")));

        // A new version starts with the borders, and changing them there leaves buyers' version alone.
        (await w.SendAsync("POST", $"/projects/{x.Project}/masterplan/draft", new { version = 1 })).EnsureSuccessStatusCode();
        var draft = await DraftAsync(w, x);
        Assert.Equal(["A"], Borders(draft));
        (await UploadAsync(w, x, draft.GetProperty("rowVersion").GetString())).EnsureSuccessStatusCode(); // Same proportions.
        (await SaveAsync(w, x, null)).EnsureSuccessStatusCode();
        Assert.Equal(["A"], Borders(await DraftAsync(w, x)));
        Assert.Equal("invalid", await ErrorAsync(await SaveAsync(w, x, new[] { new { zone = "A", points = Square() }, new { zone = "a", points = Square() } }), "borders"));
        Assert.Equal("invalid", await ErrorAsync(await SaveAsync(w, x, new[] { new { zone = "A", points = Square(0.95) } }), "borders"));
        (await SaveAsync(w, x, Array.Empty<object>())).EnsureSuccessStatusCode();
        Assert.Empty(Borders(await DraftAsync(w, x)));
        Assert.Equal(["A"], Borders((await PublicAsync(w, x)).GetProperty("masterplan")));
        (await SaveAsync(w, x, new[] { new { zone = "A", points = Square() } })).EnsureSuccessStatusCode();
        (await w.SendAsync("POST", $"/projects/{x.Project}/masterplan/draft/discard", new { rowVersion = (await DraftAsync(w, x)).GetProperty("rowVersion").GetString() })).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task Excel_files_fill_in_zones_and_disagreeing_rows_are_a_problem()
    {
        var (w, x, second) = await NewAsync("Block", "بلوك");
        await AssignAsync(w, x, "Old", second);
        object?[] header = ["Building", "Block", "Unit", "Floor", "Type", "Area", "Bedrooms", "Bathrooms", "Price", "Status"];
        object?[] Row(string building, object? zone, int unit) => [building, zone, unit, 1, "Flat", 100, 2, 1, 1_000_000, "Available"];

        var bad = await PreviewAsync(w, x, header, Row("B1", 91, 101), Row("B1", 92, 102));
        var error = bad.GetProperty("rows").EnumerateArray().Single(r => r.GetProperty("kind").GetString() == "problem").GetProperty("errors")[0];
        Assert.Equal(("zone", "otherZone"), (error.GetProperty("field").GetString(), error.GetProperty("code").GetString()));

        // An empty cell changes nothing. The change is shown once per building.
        object?[][] good = [header, Row("B1", null, 101), Row("B1", "٩١", 102), Row("B1", 91, 103), Row("B2", null, 201)];
        var preview = await PreviewAsync(w, x, good);
        var moves = preview.GetProperty("rows").EnumerateArray().SelectMany(r => r.GetProperty("changes").EnumerateArray()).Where(c => c.GetProperty("field").GetString() == "zone").ToList();
        Assert.Equal("91", Assert.Single(moves).GetProperty("to").GetString());
        Assert.Equal([null, "Old"], await ZonesAsync(w, x));
        (await PostAsync(w, x, Sheet(good), preview.GetProperty("token").GetString())).EnsureSuccessStatusCode();
        Assert.Equal(["91", "Old"], await ZonesAsync(w, x));

        // A file for zones alone changes only them, and the downloaded list can be imported again as it is.
        object?[][] alone = [["Building", "Unit", "Block"], ["B1", 101, "New"]];
        preview = await PreviewAsync(w, x, alone);
        Assert.Equal(1, preview.GetProperty("changed").GetInt32());
        (await PostAsync(w, x, Sheet(alone), preview.GetProperty("token").GetString())).EnsureSuccessStatusCode();
        Assert.Equal(["New", "Old"], await ZonesAsync(w, x));
        foreach (var language in new[] { "en", "ar" })
        {
            var again = await ReadAsync(await PostAsync(w, x, await w.Http.GetByteArrayAsync($"{w.Root}/projects/{x.Project}/units.xlsx?lang={language}")));
            Assert.Equal((0, 0, 4), (again.GetProperty("problems").GetInt32(), again.GetProperty("changed").GetInt32(), again.GetProperty("unchanged").GetInt32()));
            Assert.Contains("zone", again.GetProperty("columns").EnumerateArray().Select(c => c.GetString()));
        }
    }

    [Fact]
    public async Task Price_only_import_access_cannot_move_buildings_between_zones()
    {
        var (w, x, _) = await NewAsync();
        await AssignAsync(w, x, "91", x.Building);
        var sales = await w.JoinAsync(api, "salesManager");
        var member = (await w.GetAsync("/team")).GetProperty("members").EnumerateArray().Single(m => m.GetProperty("role").GetString() == "salesManager").GetProperty("id").GetGuid();
        (await w.SendAsync("PUT", $"/team/members/{member}/access", new { role = "salesManager", importAccess = "offers" })).EnsureSuccessStatusCode();
        object?[][] file = [["Building", "Unit", "Zone", "Price"], ["B1", 101, "92", 1_250_000]];
        var preview = await PreviewAsync(sales, x, file);
        Assert.Equal("""["zone"]""", preview.GetProperty("restrictedColumns").GetRawText());
        (await PostAsync(sales, x, Sheet(file), preview.GetProperty("token").GetString())).EnsureSuccessStatusCode();
        Assert.Equal(["91", null], await ZonesAsync(w, x));
        Assert.Equal(1_250_000m, (await w.UnitAsync(x)).GetProperty("price").GetDecimal());
    }

    [Fact]
    public async Task A_project_without_zones_ignores_a_zone_column()
    {
        var (w, x, _) = await NewAsync(null);
        var preview = await PreviewAsync(w, x, ["Building", "Unit", "Zone"], ["B1", 101, "91"]);
        Assert.Equal(0, preview.GetProperty("changed").GetInt32());
        Assert.Equal("Zone", preview.GetProperty("ignoredColumns")[0].GetString());
    }

    [Fact]
    public async Task Zones_need_the_right_role_and_workspace()
    {
        var (w, x, second) = await NewAsync();
        await AssignAsync(w, x, "91", x.Building);
        var viewer = await w.JoinAsync(api, "viewer");
        var other = await Workspace.RegisterAsync(api);
        var own = await other.CreateInventoryAsync();
        foreach (var (who, expected) in new[] { (viewer, HttpStatusCode.Forbidden), (other, HttpStatusCode.NotFound) })
        {
            Assert.Equal(expected, await who.StatusAsync("PUT", $"/projects/{x.Project}/zones", new { buildingIds = new[] { x.Building }, zone = "92" }));
            Assert.Equal(expected, await who.StatusAsync("POST", $"/projects/{x.Project}/zones/rename", new { from = "91", to = "92" }));
        }
        // Someone else's building cannot be slipped into one's own project.
        Assert.Equal(HttpStatusCode.NotFound, await other.StatusAsync("PUT", $"/projects/{own.Project}/zones", new { buildingIds = new[] { own.Building, x.Building }, zone = "92" }));
        Assert.Equal(["91", null], await ZonesAsync(w, x));
        Assert.Equal([null], await ZonesAsync(other, own));
    }

    private static byte[] Sheet(object?[][] rows)
    {
        using var book = new XLWorkbook();
        var sheet = book.AddWorksheet("Units");
        for (var r = 0; r < rows.Length; r++)
            for (var c = 0; c < rows[r].Length; c++)
                sheet.Cell(r + 1, c + 1).Value = XLCellValue.FromObject(rows[r][c]);
        using var stream = new MemoryStream();
        book.SaveAs(stream);
        return stream.ToArray();
    }

    private static Task<HttpResponseMessage> PostAsync(Workspace w, Inventory x, byte[] file, string? token = null)
    {
        var form = new MultipartFormDataContent { { new ByteArrayContent(file), "file", "units.xlsx" } };
        if (token is not null) form.Add(new StringContent(token), "token");
        return w.Http.PostAsync($"{w.Root}/projects/{x.Project}/import{(token is null ? "/preview" : "")}", form);
    }

    private static async Task<JsonElement> PreviewAsync(Workspace w, Inventory x, params object?[][] rows) => await ReadAsync(await PostAsync(w, x, Sheet(rows)));

    private static async Task<JsonElement> ReadAsync(HttpResponseMessage r)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.IsSuccessStatusCode, text);
        return JsonDocument.Parse(text).RootElement;
    }
}
