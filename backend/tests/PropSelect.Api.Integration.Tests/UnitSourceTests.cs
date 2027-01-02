using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using PropSelect.Infrastructure.Operations;

namespace PropSelect.Api.Integration.Tests;

[Collection(nameof(ApiCollection))]
public class UnitSourceTests(ApiFixture api)
{
    /// <summary>Serves one sheet the way Google does: the download is on another address, and a private one answers with a page.</summary>
    private sealed class FakeSheet : IAsyncDisposable
    {
        private readonly WebApplication _app;
        public object?[][] Rows = [];
        public string Mode = "";
        public string Url { get; }

        public FakeSheet()
        {
            var builder = WebApplication.CreateSlimBuilder();
            builder.Logging.ClearProviders();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            _app = builder.Build();
            _app.MapGet("/sheet", () => Mode switch
            {
                "private" => Results.Content("<html>Sign in</html>", "text/html"),
                "gone" => Results.NotFound(),
                "down" => Results.StatusCode(503),
                "csv" => Results.Text("a,b"),
                "huge" => Results.Bytes(new byte[5_000_001]),
                _ => Results.Redirect("/file"),
            });
            _app.MapGet("/file", () => Results.Bytes(Save()));
            _app.Start();
            Url = _app.Urls.First() + "/sheet";
        }

        private byte[] Save()
        {
            using var book = new XLWorkbook();
            book.AddWorksheet("Notes").Cell(1, 1).Value = "Ask Mona before changing anything";
            var sheet = book.AddWorksheet("Units");
            for (var r = 0; r < Rows.Length; r++) for (var c = 0; c < Rows[r].Length; c++) sheet.Cell(r + 1, c + 1).Value = XLCellValue.FromObject(Rows[r][c]);
            using var file = new MemoryStream();
            book.SaveAs(file);
            return file.ToArray();
        }

        public async ValueTask DisposeAsync() => await _app.DisposeAsync();
    }

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage r)
    {
        Assert.True(r.IsSuccessStatusCode, await r.Content.ReadAsStringAsync());
        return await r.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task<string?> CodeAsync(HttpResponseMessage r) => (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString();
    private static async Task<JsonElement> FeedAsync(Workspace w, Inventory x) => (await w.GetAsync($"/projects/{x.Project}/unit-source")).GetProperty("feed");
    private static async Task<JsonElement> PreviewAsync(Workspace w, Inventory x) => await JsonAsync(await w.SendAsync("POST", $"/projects/{x.Project}/unit-source/preview"));

    private static async Task TakeChargeAsync(Workspace w, Inventory x, int? hours)
    {
        var token = (await PreviewAsync(w, x)).GetProperty("token").GetString();
        (await w.SendAsync("POST", $"/projects/{x.Project}/unit-source/import", new { token })).EnsureSuccessStatusCode();
        (await w.SendAsync("PUT", $"/projects/{x.Project}/unit-source/run", new { inCharge = true, everyHours = hours })).EnsureSuccessStatusCode();
    }

    private async Task DueAsync(Inventory x)
    {
        await using (var db = api.CreateDb())
            await db.UnitFeeds.IgnoreQueryFilters().Where(f => f.ProjectId == x.Project).ExecuteUpdateAsync(s => s.SetProperty(f => f.NextReadAt, DateTime.UtcNow.AddMinutes(-1)));
        await api.Factory.Services.GetRequiredService<UnitSchedule>().ReadUnitsAsync(default);
    }

    private static async Task<decimal> BuyerPriceAsync(Workspace w, Inventory x) =>
        (await w.Http.GetFromJsonAsync<JsonElement>($"/api/v1/public/projects/{x.Slug}/buildings/B1/units/101")).GetProperty("unit").GetProperty("price").GetDecimal();

    [Fact]
    public async Task An_online_sheet_is_checked_once_and_then_keeps_prices_up_to_date()
    {
        await using var sheet = new FakeSheet { Rows = [["Block name", "Home", "Cash price", "Status"], ["B1", "101", 1_100_000, "Available"]] };
        var w = await Workspace.RegisterAsync(api);
        var x = await w.CreateInventoryAsync();
        (await w.SendAsync("PUT", $"/projects/{x.Project}/unit-source/sheet", new { url = sheet.Url })).EnsureSuccessStatusCode();

        // Its own headings are matched once, like an Excel file's.
        Assert.Equal(HttpStatusCode.BadRequest, await w.StatusAsync("POST", $"/projects/{x.Project}/unit-source/preview"));
        var headings = (await JsonAsync(await w.SendAsync("POST", $"/projects/{x.Project}/unit-source/sheet/headings"))).EnumerateArray().Select(h => h.GetProperty("key").GetString()).ToList();
        Assert.Equal(["block name", "home", "cash price", "status"], headings);
        string[] fields = ["building", "number", "price", "status"];
        (await w.SendAsync("PUT", $"/projects/{x.Project}/import/headings", new { headings = headings.Zip(fields, (key, field) => new { key, field }) })).EnsureSuccessStatusCode();
        Assert.Equal(1, (await PreviewAsync(w, x)).GetProperty("changed").GetInt32());
        await TakeChargeAsync(w, x, 1);
        Assert.Equal(1_100_000, await BuyerPriceAsync(w, x));

        sheet.Rows[1][2] = 1_250_000;
        await DueAsync(x);
        Assert.Equal(1_250_000, await BuyerPriceAsync(w, x));
        var unit = await w.UnitAsync(x);
        Assert.Equal("managedBySource", await CodeAsync(await w.SendAsync("PUT", $"/units/{x.Unit}/offer", new { price = 1, status = "available", version = unit.GetProperty("version").GetString() })));
        Assert.Equal("sheet", (await w.GetAsync($"/buildings/{x.Building}")).GetProperty("managed").GetProperty("by").GetString());

        // Whatever goes wrong, the last prices stay.
        foreach (var (mode, problem) in new[] { ("private", "sheetPrivate"), ("gone", "sheetGone"), ("down", "sheetSilent"), ("csv", "sheetFormat"), ("huge", "sheetTooLarge") })
        {
            sheet.Mode = mode;
            await DueAsync(x);
            Assert.Equal(problem, (await FeedAsync(w, x)).GetProperty("problem").GetString());
        }
        sheet.Mode = "";
        sheet.Rows = [["Block name", "Home", "Status"], ["B1", "101", "Sold"]]; // Without prices, they would be nobody's.
        await DueAsync(x);
        Assert.Equal("sourceChanged", (await FeedAsync(w, x)).GetProperty("problem").GetString());
        Assert.Equal(1_250_000, await BuyerPriceAsync(w, x));

        // Disconnecting Odoo is somebody else's business.
        Assert.Equal("otherSource", await CodeAsync(await w.SendAsync("PUT", $"/projects/{x.Project}/unit-source/system", new { name = "ERP" })));
        Assert.DoesNotContain(sheet.Url, (await w.GetAsync("/activity")).GetRawText());
        (await w.SendAsync("DELETE", $"/projects/{x.Project}/unit-source")).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.OK, await w.StatusAsync("PUT", $"/units/{x.Unit}/offer", new { price = 1, status = "available", version = (await w.UnitAsync(x)).GetProperty("version").GetString() }));
    }

    [Fact]
    public async Task Only_public_https_addresses_are_read()
    {
        await using var strict = api.CreateFactory(1000, allowPrivateCrm: false);
        var w = await Workspace.RegisterAsync(api, strict);
        var x = await w.CreateInventoryAsync();
        foreach (var url in new[] { "", "sheet", "http://sheets.example.com/x.xlsx", "file:///etc/passwd", "https://me:secret@sheets.example.com/x" })
            Assert.Equal(HttpStatusCode.BadRequest, await w.StatusAsync("PUT", $"/projects/{x.Project}/unit-source/sheet", new { url }));
        (await w.SendAsync("PUT", $"/projects/{x.Project}/unit-source/sheet", new { url = "https://127.0.0.1/x.xlsx" })).EnsureSuccessStatusCode();
        Assert.Equal("privateAddress", await CodeAsync(await w.SendAsync("POST", $"/projects/{x.Project}/unit-source/preview")));
    }

    [Fact]
    public async Task Another_system_sends_units_with_a_key_of_one_project()
    {
        var w = await Workspace.RegisterAsync(api);
        var x = await w.CreateInventoryAsync();
        var http = api.Factory.CreateClient();
        async Task<HttpResponseMessage> SendAsync(string? key, params object[] units)
        {
            using var request = new HttpRequestMessage(HttpMethod.Put, "/api/v1/units") { Content = JsonContent.Create(new { units }) };
            if (key is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
            return await http.SendAsync(request);
        }
        async Task<string> KeyAsync() => (await JsonAsync(await w.SendAsync("PUT", $"/projects/{x.Project}/unit-source/system", new { name = "Company ERP" }))).GetProperty("key").GetString()!;
        static object Home(string number, decimal price, string status = "available") => new { building = "B1", number, price, status };

        var key = await KeyAsync();
        Assert.Equal("nothingReceived", await CodeAsync(await w.SendAsync("POST", $"/projects/{x.Project}/unit-source/preview")));
        foreach (var wrong in new[] { null, "", "us_" + new string('0', 48), key + "0" }) Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(wrong, Home("101", 5))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(key)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(key, new { building = "B1", number = "101", price = 1, planPrices = new[] { new { downPaymentPercent = 99, years = 9, price = 1 } } })).StatusCode);

        // Nothing changes until a person has looked.
        var before = await BuyerPriceAsync(w, x);
        var first = await SendAsync(key, Home("101", 1_700_000), Home("102", 900_000));
        Assert.Equal(HttpStatusCode.Accepted, first.StatusCode);
        var answer = await JsonAsync(first);
        Assert.Equal(("waiting", 0, 1), (answer.GetProperty("state").GetString(), answer.GetProperty("changed").GetInt32(), answer.GetProperty("newUnits").GetInt32()));
        Assert.Equal(before, await BuyerPriceAsync(w, x));
        Assert.NotEqual(JsonValueKind.Null, (await FeedAsync(w, x)).GetProperty("lastReadAt").ValueKind);
        await TakeChargeAsync(w, x, 24);
        Assert.Equal(1_700_000, await BuyerPriceAsync(w, x));

        answer = await JsonAsync(await SendAsync(key, Home("101", 1_800_000, "notForSale"), Home("103", 1, "available"), Home("104", 1, "on hold")));
        Assert.Equal(("applied", 1, 2), (answer.GetProperty("state").GetString(), answer.GetProperty("changed").GetInt32(), answer.GetProperty("newUnits").GetInt32()));
        Assert.Equal("B1 104 status status on hold", string.Join(' ', answer.GetProperty("problems")[0].EnumerateObject().Select(p => p.Value.GetString())));
        Assert.Equal("notForSale", (await w.UnitAsync(x)).GetProperty("status").GetString());
        Assert.Equal("sourceChanged", await CodeAsync(await SendAsync(key, new { building = "B1", number = "101", price = 7 })));
        Assert.Equal(1_800_000, (await w.UnitAsync(x)).GetProperty("price").GetDecimal());
        Assert.Contains((await w.GetAsync("/activity")).GetProperty("items").EnumerateArray(), i => i.GetProperty("label").GetString() == "Company ERP");

        await DueAsync(x);
        Assert.Equal("sourceChanged", (await FeedAsync(w, x)).GetProperty("problem").GetString()); // Not silent, but still of no use.
        await JsonAsync(await SendAsync(key, Home("101", 1_800_000)));

        // Silence is noticed.
        await DueAsync(x);
        Assert.Equal("systemSilent", (await FeedAsync(w, x)).GetProperty("problem").GetString());
        await JsonAsync(await SendAsync(key, Home("101", 1_900_000)));
        Assert.Equal(JsonValueKind.Null, (await FeedAsync(w, x)).GetProperty("problem").ValueKind);

        // A new key ends the old one and leaves the system in charge. Without the source there is no way in.
        var next = await KeyAsync();
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(key, Home("101", 5))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(next, Home("101", 2_000_000))).StatusCode);
        Assert.DoesNotContain(next, (await w.GetAsync($"/projects/{x.Project}/unit-source")).GetRawText() + (await w.GetAsync("/activity")).GetRawText());
        (await w.SendAsync("DELETE", $"/projects/{x.Project}/unit-source")).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(next, Home("101", 5))).StatusCode);
    }

    [Theory]
    [InlineData("https://docs.google.com/spreadsheets/d/1AbC_d-9/edit?gid=12#gid=12", "https://docs.google.com/spreadsheets/d/1AbC_d-9/export?format=xlsx")]
    [InlineData("https://docs.google.com/spreadsheets/u/1/d/1AbC/edit", "https://docs.google.com/spreadsheets/d/1AbC/export?format=xlsx")]
    [InlineData("https://docs.google.com/spreadsheets/d/e/2PACX-1v/pubhtml?gid=0", "https://docs.google.com/spreadsheets/d/e/2PACX-1v/pub?output=xlsx")]
    [InlineData("https://www.dropbox.com/scl/fi/abc/units.xlsx?rlkey=k&dl=0", "https://www.dropbox.com/scl/fi/abc/units.xlsx?rlkey=k&dl=1")]
    [InlineData("https://acme.sharepoint.com/:x:/s/Sales/Ea?e=4", "https://acme.sharepoint.com/:x:/s/Sales/Ea?e=4&download=1")]
    [InlineData("https://files.example.com/units.xlsx", "https://files.example.com/units.xlsx")]
    public void The_address_of_a_page_becomes_the_address_of_its_file(string page, string file) => Assert.Equal(file, Infrastructure.Crm.OnlineSheets.FileOf(page));
}
