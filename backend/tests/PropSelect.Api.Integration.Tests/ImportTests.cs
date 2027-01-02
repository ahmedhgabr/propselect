using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;

namespace PropSelect.Api.Integration.Tests;

[Collection(nameof(ApiCollection))]
public class ImportTests(ApiFixture api)
{
    private static readonly object?[] Header = ["Building", "Unit", "Floor", "Type", "Area", "Bedrooms", "Bathrooms", "Price", "Status"];

    private static byte[] Save(XLWorkbook book)
    {
        using var stream = new MemoryStream();
        book.SaveAs(stream);
        return stream.ToArray();
    }

    private static byte[] Sheet(params object?[][] rows)
    {
        using var book = new XLWorkbook();
        var sheet = book.AddWorksheet("Units");
        for (var r = 0; r < rows.Length; r++)
            for (var c = 0; c < rows[r].Length; c++)
                sheet.Cell(r + 1, c + 1).Value = XLCellValue.FromObject(rows[r][c]);
        return Save(book);
    }

    [Fact]
    public async Task A_developers_own_headings_are_matched_once()
    {
        var (w, x) = await NewAsync();
        byte[] Own(decimal price) => Sheet(["Sales list"], ["Blk", "Apt ref", "Cash value", "Price", "Agent"], ["B1", "101", price, 5, "Sam"]);
        Assert.Equal("noColumns", await FileErrorAsync(await PostAsync(w, x.Project, Own(2_000_000))));
        var headings = (await (await w.Http.PostAsync($"{w.Root}/projects/{x.Project}/import/headings", new MultipartFormDataContent { { new ByteArrayContent(Own(2_000_000)), "file", "u.xlsx" } })).Content.ReadFromJsonAsync<JsonElement>()).EnumerateArray().ToList();
        Assert.Equal(["Blk|B1|", "Apt ref|101|", "Cash value|2000000|", "Price|5|price", "Agent|Sam|"], headings.Select(h => $"{h.GetProperty("text")}|{h.GetProperty("sample").GetString()!.Replace(",", "")}|{h.GetProperty("field")}"));

        Task<HttpStatusCode> MatchAsync(params (string Key, string? Field)[] m) => w.StatusAsync("PUT", $"/projects/{x.Project}/import/headings", new { headings = m.Select(h => new { key = h.Key, field = h.Field }) });
        Assert.Equal(HttpStatusCode.BadRequest, await MatchAsync(("blk", "building")));
        Assert.Equal(HttpStatusCode.BadRequest, await MatchAsync(("blk", "building"), ("apt ref", "number"), ("agent", "number")));
        Assert.Equal(HttpStatusCode.OK, await MatchAsync(("blk", "building"), ("apt ref", "number"), ("cash value", "price")));
        // The chosen column counts more than one we would recognise by its name.
        var p = await PreviewAsync(w, x.Project, Own(2_000_000));
        AssertCounts(p, 0, 1, 0, 0);
        Assert.Equal("2000000", p.GetProperty("rows")[0].GetProperty("changes")[0].GetProperty("to").GetString());
        Assert.Equal(["Price", "Agent"], p.GetProperty("ignoredColumns").EnumerateArray().Select(c => c.GetString()));
        AssertCounts(await PreviewAsync(w, x.Project, Sheet(["Building", "Unit", "Price"], ["B1", "101", 3])), 0, 1, 0, 0); // Files we know still work.
    }

    [Fact]
    public async Task Missing_buildings_floors_and_types_are_created_after_confirming()
    {
        var (w, x) = await NewAsync();
        var file = Sheet(Header,
            ["Block 7", "1", 0, "Duplex", 90, 2, 1, 5, "Available"], ["block 7", "2", 2, "Flat", 90, 2, 1, 5, "Available"],
            ["B1", "401", 4, "دوبلكس", 90, 2, 1, 5, "Available"], ["Villa 3", "V3", null, "Flat", 90, 2, 1, 5, "Available"]);
        var missing = (await PreviewAsync(w, x.Project, file)).GetProperty("missing");
        Assert.Equal("""{"buildings":[{"name":"Block 7","lowestFloor":0,"highestFloor":2},{"name":"Villa 3","lowestFloor":null,"highestFloor":null}],"floors":[{"buildingId":"B1","code":"B1","floors":[4]}],"types":["Duplex","دوبلكس"]}""",
            missing.GetRawText().Replace(x.Building.ToString(), "B1"));
        (await w.SendAsync("POST", $"/projects/{x.Project}/import/missing", new { buildings = missing.GetProperty("buildings"), floors = missing.GetProperty("floors"), types = new object[] { new { name = "Duplex", other = "دوبلكس كبير" }, new { name = "دوبلكس" } } })).EnsureSuccessStatusCode();
        var p = await PreviewAsync(w, x.Project, file);
        AssertCounts(p, 4, 0, 0, 0, 1);
        Assert.Equal("B1 · 101", p.GetProperty("notListed")[0].GetString());
        (await PostAsync(w, x.Project, file, Token(p))).EnsureSuccessStatusCode();
        var buildings = (await w.GetAsync($"/projects/{x.Project}")).GetProperty("buildings").EnumerateArray().Select(b => $"{b.GetProperty("code")} {b.GetProperty("lowestFloor")} {b.GetProperty("highestFloor")}");
        Assert.Equal(["B1 0 4", "Block-7 0 2", "Villa-3  "], buildings);

        // Someone who may only change prices is not offered it, and can't do it.
        var seller = await w.JoinAsync(api, "salesManager");
        var member = (await w.GetAsync("/team")).GetProperty("members").EnumerateArray().Single(m => m.GetProperty("role").GetString() == "salesManager").GetProperty("id").GetGuid();
        (await w.SendAsync("PUT", $"/team/members/{member}/access", new { role = "salesManager", importAccess = "offers" })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Forbidden, await seller.StatusAsync("POST", $"/projects/{x.Project}/import/missing", new { types = new[] { new { name = "X" } } }));
        Assert.Empty((await PreviewAsync(seller, x.Project, Sheet(Header, ["New", "1", 0, "New", 90, 2, 1, 5, "Available"]))).GetProperty("missing").GetProperty("buildings").EnumerateArray());
    }

    private static async Task<HttpResponseMessage> PostAsync(Workspace w, Guid project, byte[] file, string? token = null)
    {
        var form = new MultipartFormDataContent { { new ByteArrayContent(file), "file", "units.xlsx" } };
        if (token is not null) form.Add(new StringContent(token), "token");
        return await w.Http.PostAsync($"{w.Root}/projects/{project}/import{(token is null ? "/preview" : "")}", form);
    }

    private static async Task<JsonElement> PreviewAsync(Workspace w, Guid project, byte[] file)
    {
        var r = await PostAsync(w, project, file);
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.IsSuccessStatusCode, text);
        return JsonDocument.Parse(text).RootElement;
    }

    private static string Token(JsonElement preview) => preview.GetProperty("token").GetString()!;

    private static void AssertCounts(JsonElement p, int added, int changed, int unchanged, int problems, int notInFile = 0) =>
        Assert.Equal((added, changed, unchanged, problems, notInFile), (p.GetProperty("added").GetInt32(), p.GetProperty("changed").GetInt32(),
            p.GetProperty("unchanged").GetInt32(), p.GetProperty("problems").GetInt32(), p.GetProperty("notInFile").GetInt32()));

    private static async Task<string?> FileErrorAsync(HttpResponseMessage r)
    {
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        return (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors").GetProperty("file")[0].GetString();
    }

    private async Task<(Workspace W, Inventory X)> NewAsync()
    {
        var w = await Workspace.RegisterAsync(api);
        return (w, await w.CreateInventoryAsync()); // Unit 101 on floor 1 of building B1 with floors 0 to 2.
    }

    [Fact]
    public async Task Preview_saves_nothing_and_import_saves_exactly_what_was_shown()
    {
        var (w, x) = await NewAsync();
        var file = Sheet(Header, ["B1", 101, 1, "Flat", 100, 2, 1, 1_500_000, "Reserved"], ["B1", 201, 2, "Flat", 80.5, 1, 1, null, "Available"]);
        var preview = await PreviewAsync(w, x.Project, file);
        AssertCounts(preview, added: 1, changed: 1, unchanged: 0, problems: 0);
        Assert.Equal("""[{"field":"price","from":"1000000","to":"1500000"},{"field":"status","from":"available","to":"reserved"}]""", preview.GetProperty("rows")[0].GetProperty("changes").GetRawText());
        Assert.Equal(1_000_000, (await w.UnitAsync(x)).GetProperty("price").GetDecimal());

        (await PostAsync(w, x.Project, file, Token(preview))).EnsureSuccessStatusCode();
        var units = (await w.GetAsync($"/buildings/{x.Building}")).GetProperty("units");
        Assert.Equal(2, units.GetArrayLength());
        Assert.Equal(1_500_000, units[0].GetProperty("price").GetDecimal());
        Assert.Equal((2, 80.5m, JsonValueKind.Null), (units[1].GetProperty("floor").GetInt32(), units[1].GetProperty("area").GetDecimal(), units[1].GetProperty("price").ValueKind));
        AssertCounts(await PreviewAsync(w, x.Project, file), 0, 0, 2, 0);

        var history = (await w.GetAsync("/activity")).GetProperty("items");
        Assert.Equal(("Import", "units.xlsx", """{"Added":[null,"1"],"Changed":[null,"1"]}"""),
            (history[0].GetProperty("entityType").GetString(), history[0].GetProperty("label").GetString(), history[0].GetProperty("changes").GetString()));
        Assert.All(new[] { history[1], history[2] }, h => Assert.Equal("Unit", h.GetProperty("entityType").GetString()));
    }

    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public async Task An_exported_file_imports_back_without_changes(string lang)
    {
        var (w, x) = await NewAsync();
        var villa = await w.CreateAsync($"/projects/{x.Project}/buildings", Workspace.BuildingBody("V1", null, null));
        await w.CreateAsync($"/buildings/{villa}/units", Workspace.UnitBody(x.Type, "001", null, null, status: "notForSale"));
        var file = await w.Http.GetByteArrayAsync($"{w.Root}/projects/{x.Project}/units.xlsx?lang={lang}");
        AssertCounts(await PreviewAsync(w, x.Project, file), 0, 0, unchanged: 2, problems: 0);
    }

    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public async Task The_template_imports_once_its_buildings_and_types_are_created(string lang)
    {
        var (w, x) = await NewAsync();
        (await w.SendAsync("POST", $"/projects/{x.Project}/payment-plans", new { downPaymentPercent = 15, years = 7, ownPrices = true })).EnsureSuccessStatusCode();
        var file = await w.Http.GetByteArrayAsync($"{w.Root}/projects/{x.Project}/units-template.xlsx?lang={lang}");
        var missing = (await PreviewAsync(w, x.Project, file)).GetProperty("missing");
        Assert.Equal((2, 3), (missing.GetProperty("buildings").GetArrayLength(), missing.GetProperty("types").GetArrayLength()));
        (await w.SendAsync("POST", $"/projects/{x.Project}/import/missing", new { buildings = missing.GetProperty("buildings"), types = missing.GetProperty("types").EnumerateArray().Select(t => new { name = t.GetString() }) })).EnsureSuccessStatusCode();
        var preview = await PreviewAsync(w, x.Project, file);
        AssertCounts(preview, 5, 0, 0, 0, notInFile: 1);
        Assert.Empty(preview.GetProperty("ignoredColumns").EnumerateArray());
        (await PostAsync(w, x.Project, file, Token(preview))).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task Arabic_lists_with_a_title_merged_cells_and_local_number_formats_are_understood()
    {
        var (w, x) = await NewAsync();
        using var book = new XLWorkbook();
        book.AddWorksheet("غلاف").Cell(1, 1).Value = "قائمة الوحدات";
        var s = book.AddWorksheet("الوحدات");
        s.Cell("A1").Value = "قائمة وحدات المشروع";
        s.Range("A1:I1").Merge();
        string[] header = ["العمارة", "رقم الوحده", "الدور", "نوع الوحدة", "المساحة (م²)", "عدد غرف النوم", "الحمامات", "السعر (جنيه)", "الحالة", "ملاحظات"];
        for (var i = 0; i < header.Length; i++) s.Cell(3, i + 1).Value = header[i];
        s.Cell("A4").Value = "B1";
        s.Range("A4:A5").Merge();
        s.Cell("B4").Value = 1;
        s.Cell("B4").Style.NumberFormat.Format = "000";
        s.Cell("B5").Value = "٠٠٢";
        s.Cell("C4").Value = "الأرضي";
        s.Cell("C5").Value = "٠";
        for (var r = 4; r <= 5; r++)
        {
            s.Cell(r, 4).Value = "شقه";
            s.Cell(r, 5).Value = "١٢٠٫٥";
            s.Cell(r, 6).Value = 3;
            s.Cell(r, 7).Value = 2;
            s.Cell(r, 8).Value = "٥٬٢٤٤٬٠٠٠";
            s.Cell(r, 9).Value = "متاحة";
            s.Cell(r, 10).Value = "note";
        }
        var preview = await PreviewAsync(w, x.Project, Save(book));
        AssertCounts(preview, added: 2, changed: 0, unchanged: 0, problems: 0, notInFile: 1);
        Assert.Equal("ملاحظات", Assert.Single(preview.GetProperty("ignoredColumns").EnumerateArray()).GetString());
        var row = preview.GetProperty("rows")[0];
        Assert.Equal("001", row.GetProperty("number").GetString());
        Assert.Equal("002", preview.GetProperty("rows")[1].GetProperty("number").GetString());
        Assert.Contains("""{"field":"price","from":null,"to":"5244000"}""", row.GetProperty("changes").GetRawText());
        Assert.Contains("""{"field":"area","from":null,"to":"120.5"}""", row.GetProperty("changes").GetRawText());
    }

    [Fact]
    public async Task A_price_list_changes_only_prices()
    {
        var (w, x) = await NewAsync();
        var preview = await PreviewAsync(w, x.Project, Sheet(["Building", "Unit", "Price"], ["b1", 101, 2_000_000.004]));
        AssertCounts(preview, 0, 1, 0, 0);
        Assert.Equal("""[{"field":"price","from":"1000000","to":"2000000"}]""", preview.GetProperty("rows")[0].GetProperty("changes").GetRawText());
        // The same file cannot create a unit, because most of its details are missing.
        var added = await PreviewAsync(w, x.Project, Sheet(["Building", "Unit", "Price"], ["B1", 102, 1]));
        Assert.Equal(["floor", "type", "area", "bedrooms", "bathrooms", "status"],
            added.GetProperty("rows")[0].GetProperty("errors").EnumerateArray().Select(e => e.GetProperty("field").GetString()));
    }

    [Fact]
    public async Task Every_problem_is_listed_and_one_problem_stops_the_whole_import()
    {
        var (w, x) = await NewAsync();
        var file = Sheet(Header,
            ["B1", 201, 2, "Flat", 80, 1, 1, 5, "Available"],
            ["B9", 1, 1, "Flat", 80, 1, 1, 5, "Available"],
            ["B1", 201, 2, "Flat", 80, 1, 1, 5, "Available"],
            ["B1", "2 A", 9, "Castle", "120,5", 1.5, -1, "lots", "Maybe"],
            ["B1", 202, null, "Flat", 0, 1, 1, 0, null]);
        var preview = await PreviewAsync(w, x.Project, file);
        AssertCounts(preview, added: 1, changed: 0, unchanged: 0, problems: 4, notInFile: 1);
        string Errors(int row) => string.Join(" ", preview.GetProperty("rows").EnumerateArray().Single(r => r.GetProperty("row").GetInt32() == row)
            .GetProperty("errors").EnumerateArray().Select(e => $"{e.GetProperty("field")}:{e.GetProperty("code")}"));
        Assert.Equal("building:unknownBuilding", Errors(3));
        Assert.Equal("number:duplicate", Errors(4));
        Assert.Equal("number:code floor:unknownFloor type:unknownType area:number bedrooms:invalid bathrooms:invalid price:number status:status", Errors(5));
        Assert.Equal("floor:required area:invalid price:invalid status:required", Errors(6));

        var r = await PostAsync(w, x.Project, file, Token(preview));
        Assert.Equal(HttpStatusCode.Conflict, r.StatusCode);
        Assert.Equal(1, (await w.GetAsync($"/buildings/{x.Building}")).GetProperty("units").GetArrayLength());
    }

    [Fact]
    public async Task Broken_formulas_are_reported_instead_of_clearing_values()
    {
        var (w, x) = await NewAsync();
        using var book = new XLWorkbook();
        var s = book.AddWorksheet("Units");
        s.Cell("A1").Value = "Building"; s.Cell("B1").Value = "Unit"; s.Cell("C1").Value = "Price";
        s.Cell("A2").Value = "B1"; s.Cell("B2").Value = 101; s.Cell("C2").Value = XLError.CellReference;
        var preview = await PreviewAsync(w, x.Project, Save(book));
        Assert.Equal("number", preview.GetProperty("rows")[0].GetProperty("errors")[0].GetProperty("code").GetString());
    }

    [Fact]
    public async Task An_import_stops_when_a_unit_changed_after_the_preview()
    {
        var (w, x) = await NewAsync();
        var file = Sheet(["Building", "Unit", "Price"], ["B1", 101, 3_000_000]);
        var preview = await PreviewAsync(w, x.Project, file);
        var version = (await w.UnitAsync(x)).GetProperty("version").GetString();
        // Only the status changes, so the price shown in the preview is still right. The unit is not the one that was reviewed.
        (await w.SendAsync("PUT", $"/units/{x.Unit}/offer", new { price = 1_000_000, status = "sold", version })).EnsureSuccessStatusCode();

        var r = await PostAsync(w, x.Project, file, Token(preview));
        Assert.Equal(HttpStatusCode.Conflict, r.StatusCode);
        Assert.Equal("previewOutdated", (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
        Assert.Equal(1_000_000, (await w.UnitAsync(x)).GetProperty("price").GetDecimal());
        Assert.Equal(HttpStatusCode.Conflict, (await PostAsync(w, x.Project, Sheet(["Building", "Unit", "Price"], ["B1", 101, 9]), Token(preview))).StatusCode);
    }

    [Fact]
    public async Task Importing_the_same_preview_at_once_adds_each_unit_once()
    {
        var (w, x) = await NewAsync();
        object?[][] rows = [Header, .. Enumerable.Range(300, 50).Select(n => new object?[] { "B1", n, 2, "Flat", 80, 1, 1, 5, "Available" })];
        var file = Sheet(rows);
        var preview = await PreviewAsync(w, x.Project, file);
        AssertCounts(preview, 50, 0, 0, 0, 1);
        var token = Token(preview);
        var results = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => PostAsync(w, x.Project, file, token)));
        var bodies = await Task.WhenAll(results.Select(async r => $"{(int)r.StatusCode} {await r.Content.ReadAsStringAsync()}"));
        Assert.True(results.Count(r => r.IsSuccessStatusCode) == 1, string.Join("\n", bodies));
        Assert.All(results.Where(r => !r.IsSuccessStatusCode), r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode));
        Assert.Equal(51, (await w.GetAsync($"/buildings/{x.Building}")).GetProperty("units").GetArrayLength());
    }

    [Fact]
    public async Task Unusable_files_are_refused_with_a_reason()
    {
        var (w, x) = await NewAsync();
        async Task<string?> Reason(byte[] file) => await FileErrorAsync(await PostAsync(w, x.Project, file));
        Assert.Equal("notExcel", await Reason("Building,Unit\nB1,101"u8.ToArray()));
        Assert.Equal("notExcel", await Reason([0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1])); // Old .xls, or password protected.
        Assert.Equal("noColumns", await Reason(Sheet(["Name", "Phone"], ["a", "b"])));
        Assert.Equal("noRows", await Reason(Sheet(Header)));
        Assert.Equal("duplicateColumn", await Reason(Sheet(["Building", "Unit", "Price", "Total price"], ["B1", 101, 1, 2])));
        var valid = Sheet(Header, ["B1", 101, 1, "Flat", 100, 2, 1, 1, "Sold"]);
        Assert.Equal("notExcel", await Reason(valid[..(valid.Length / 2)]));

        using var bomb = new MemoryStream();
        using (var zip = new ZipArchive(bomb, ZipArchiveMode.Create, leaveOpen: true))
        {
            using (var part = zip.CreateEntry("xl/workbook.xml").Open()) part.Write("<x/>"u8);
            using var big = zip.CreateEntry("xl/worksheets/sheet1.xml", CompressionLevel.SmallestSize).Open();
            for (var i = 0; i < 60; i++) big.Write(new byte[1_000_000]);
        }
        Assert.True(bomb.Length < 200_000);
        Assert.Equal("tooLarge", await Reason(bomb.ToArray()));
        Assert.Contains((await PostAsync(w, x.Project, new byte[5_050_000])).StatusCode, new[] { HttpStatusCode.BadRequest, HttpStatusCode.RequestEntityTooLarge });
    }

    [Fact]
    public async Task Five_thousand_units_import_together_and_more_are_refused()
    {
        var (w, x) = await NewAsync();
        object?[][] Rows(int count) => [Header, .. Enumerable.Range(1000, count).Select(n => new object?[] { "B1", n, 2, "Flat", 80, 1, 1, 5_000_000 + n, "Available" })];
        var file = Sheet(Rows(5000));
        var preview = await PreviewAsync(w, x.Project, file);
        AssertCounts(preview, 5000, 0, 0, 0, 1);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        (await PostAsync(w, x.Project, file, Token(preview))).EnsureSuccessStatusCode();
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(20), $"Import took {clock.Elapsed}");
        Assert.Equal("tooManyRows", await FileErrorAsync(await PostAsync(w, x.Project, Sheet(Rows(5001)))));
        var history = await w.GetAsync("/activity?page=2");
        Assert.True(history.GetProperty("hasMore").GetBoolean());
    }

    [Fact]
    public async Task Import_needs_the_role_the_header_and_the_right_workspace()
    {
        var (w, x) = await NewAsync();
        var file = Sheet(["Building", "Unit", "Price"], ["B1", 101, 3]);
        var sales = await w.JoinAsync(api, "salesManager");
        Assert.Equal(HttpStatusCode.Forbidden, (await PostAsync(sales, x.Project, file)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, await sales.StatusAsync("GET", $"/projects/{x.Project}/units.xlsx"));

        var (other, own) = await NewAsync();
        Assert.Equal(HttpStatusCode.NotFound, (await PostAsync(other, x.Project, file)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PostAsync(other, x.Project, file, "t")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, await other.StatusAsync("GET", $"/projects/{x.Project}/units.xlsx"));
        Assert.Equal(HttpStatusCode.NotFound, (await PostAsync(new(other.Http, w.Slug), x.Project, file)).StatusCode);

        // The same building code in another workspace is that workspace's own building.
        await PostAsync(other, own.Project, file, Token(await PreviewAsync(other, own.Project, file)));
        Assert.Equal(1_000_000, (await w.UnitAsync(x)).GetProperty("price").GetDecimal());

        w.Http.DefaultRequestHeaders.Remove("X-PropSelect");
        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync(w, x.Project, file)).StatusCode);
    }

    [Fact]
    public async Task A_file_that_frees_a_held_unit_says_so_and_ends_the_reservation()
    {
        var (w, x) = await NewAsync();
        var me = (await w.GetAsync("/reservations/people"))[0].GetProperty("id").GetGuid();
        var version = (await w.UnitAsync(x)).GetProperty("version").GetString();
        (await w.SendAsync("PUT", $"/units/{x.Unit}/reservation", new { holderId = me, endsOn = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(5), version })).EnsureSuccessStatusCode();
        var file = Sheet(["Building", "Unit", "Status"], ["B1", "101", "Available"]);
        var preview = await PreviewAsync(w, x.Project, file);
        Assert.Equal(1, preview.GetProperty("released").GetInt32());
        (await PostAsync(w, x.Project, file, Token(preview))).EnsureSuccessStatusCode();
        Assert.Equal(JsonValueKind.Null, (await w.UnitAsync(x)).GetProperty("reservation").ValueKind);
        Assert.Empty((await w.GetAsync("/reservations")).GetProperty("units").EnumerateArray());
    }

    private static async Task<Guid> MemberIdAsync(Workspace owner, string role) =>
        (await owner.GetAsync("/team")).GetProperty("members").EnumerateArray().Single(m => m.GetProperty("role").GetString() == role).GetProperty("id").GetGuid();

    private static async Task GrantAsync(Workspace owner, Guid member, string role, string? importAccess) =>
        (await owner.SendAsync("PUT", $"/team/members/{member}/access", new { role, importAccess })).EnsureSuccessStatusCode();

    private static async Task<string?> LevelAsync(Workspace w) =>
        (await w.Http.GetFromJsonAsync<JsonElement>("/api/v1/account")).GetProperty("workspaces")[0].GetProperty("importAccess").GetString();

    [Theory]
    [InlineData("owner", "everything")]
    [InlineData("administrator", "everything")]
    [InlineData("projectManager", "everything")]
    [InlineData("salesManager", "none")]
    [InlineData("viewer", "none")]
    public async Task Each_role_starts_with_its_own_import_level(string role, string level)
    {
        var (w, x) = await NewAsync();
        var member = await w.JoinAsync(api, role);
        Assert.Equal(level, await LevelAsync(member));
        var expected = level == "none" ? HttpStatusCode.Forbidden : HttpStatusCode.OK;
        var file = Sheet(["Building", "Unit", "Price"], ["B1", 101, 3]);
        Assert.Equal(expected, (await PostAsync(member, x.Project, file)).StatusCode);
        if (level == "none") Assert.Equal(expected, (await PostAsync(member, x.Project, file, "token")).StatusCode);
    }

    [Fact]
    public async Task Price_access_changes_only_price_and_status_whatever_the_file_holds()
    {
        var (w, x) = await NewAsync();
        var viewer = await w.JoinAsync(api, "viewer");
        var id = await MemberIdAsync(w, "viewer");
        await GrantAsync(w, id, "viewer", "offers");
        Assert.Equal("offers", await LevelAsync(viewer));

        // Floor, type and area differ, and the type does not even exist.
        var file = Sheet(Header, ["B1", 101, 2, "Castle", 555, 9, 9, 1_250_000, "Reserved"]);
        var preview = await PreviewAsync(viewer, x.Project, file);
        AssertCounts(preview, 0, 1, 0, 0);
        Assert.Equal("""["floor","type","area","bedrooms","bathrooms"]""", preview.GetProperty("restrictedColumns").GetRawText());
        Assert.Equal(["price", "status"], preview.GetProperty("rows")[0].GetProperty("changes").EnumerateArray().Select(c => c.GetProperty("field").GetString()));
        (await PostAsync(viewer, x.Project, file, Token(preview))).EnsureSuccessStatusCode();
        var unit = await w.UnitAsync(x);
        Assert.Equal((1_250_000m, "reserved", 100m, 2, 1), (unit.GetProperty("price").GetDecimal(), unit.GetProperty("status").GetString(),
            unit.GetProperty("area").GetDecimal(), unit.GetProperty("bedrooms").GetInt32(), unit.GetProperty("floor").GetInt32()));

        // Import access does not open the normal forms.
        var version = unit.GetProperty("version").GetString();
        Assert.Equal(HttpStatusCode.Forbidden, await viewer.StatusAsync("PUT", $"/units/{x.Unit}/offer", new { price = 5, status = "sold", version }));
        Assert.Equal(HttpStatusCode.Forbidden, await viewer.StatusAsync("PUT", $"/units/{x.Unit}", Workspace.UnitBody(x.Type, version: version)));

        var entry = (await w.GetAsync("/activity")).GetProperty("items").EnumerateArray().Single(e => e.GetProperty("entityType").GetString() == "Membership");
        Assert.Equal("""{"ImportAccess":["None","Offers"]}""", entry.GetProperty("changes").GetString());
    }

    [Fact]
    public async Task Price_access_cannot_add_units_and_needs_a_price_or_status_column()
    {
        var (w, x) = await NewAsync();
        var sales = await w.JoinAsync(api, "salesManager");
        await GrantAsync(w, await MemberIdAsync(w, "salesManager"), "salesManager", "offers");
        var file = Sheet(Header, ["B1", 102, 1, "Flat", 100, 2, 1, 5, "Available"], ["B1", 101, 1, "Flat", 100, 2, 1, 5, "Available"]);
        var preview = await PreviewAsync(sales, x.Project, file);
        AssertCounts(preview, 0, 1, 0, 1);
        Assert.Equal("newUnit", Assert.Single(preview.GetProperty("rows")[0].GetProperty("errors").EnumerateArray()).GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.Conflict, (await PostAsync(sales, x.Project, file, Token(preview))).StatusCode);
        Assert.Equal("noOfferColumns", await FileErrorAsync(await PostAsync(sales, x.Project, Sheet(["Building", "Unit", "Area"], ["B1", 101, 5]))));
    }

    [Fact]
    public async Task Access_taken_away_after_the_preview_stops_the_import()
    {
        var (w, x) = await NewAsync();
        var manager = await w.JoinAsync(api, "projectManager");
        var id = await MemberIdAsync(w, "projectManager");
        var file = Sheet(Header, ["B1", 101, 1, "Flat", 90, 2, 1, 7, "Available"]);
        var token = Token(await PreviewAsync(manager, x.Project, file));
        await GrantAsync(w, id, "projectManager", "offers");
        Assert.Equal(HttpStatusCode.Conflict, (await PostAsync(manager, x.Project, file, token)).StatusCode);
        await GrantAsync(w, id, "projectManager", "none");
        Assert.Equal(HttpStatusCode.Forbidden, (await PostAsync(manager, x.Project, file, token)).StatusCode);
        Assert.Equal((100m, 1_000_000m), ((await w.UnitAsync(x)).GetProperty("area").GetDecimal(), (await w.UnitAsync(x)).GetProperty("price").GetDecimal()));
    }

    [Fact]
    public async Task Only_team_managers_give_access_and_a_demotion_leaves_none_behind()
    {
        var w = await Workspace.RegisterAsync(api);
        var sales = await w.JoinAsync(api, "salesManager");
        var id = await MemberIdAsync(w, "salesManager");
        Assert.Equal(HttpStatusCode.Forbidden, await sales.StatusAsync("PUT", $"/team/members/{id}/access", new { role = "salesManager", importAccess = "everything" }));
        Assert.Equal(HttpStatusCode.BadRequest, await w.StatusAsync("PUT", $"/team/members/{id}/access", new { role = "salesManager", importAccess = "all" }));

        await GrantAsync(w, id, "administrator", "none");
        Assert.Equal("everything", await LevelAsync(sales)); // Administrators always import.
        await GrantAsync(w, id, "salesManager", null);
        Assert.Equal("none", await LevelAsync(sales));
    }
}
