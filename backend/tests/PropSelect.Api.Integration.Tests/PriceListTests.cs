using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ClosedXML.Excel;

namespace PropSelect.Api.Integration.Tests;

/// <summary>Payment plans with their own price lists.</summary>
[Collection(nameof(ApiCollection))]
public class PriceListTests(ApiFixture api)
{
    /// <summary>A project with a plan on the main prices (10%, 5 years) and one with its own (40%, 2 years).</summary>
    private async Task<(Workspace W, Inventory X, Guid Own)> NewAsync()
    {
        var w = await Workspace.RegisterAsync(api);
        var x = await w.CreateInventoryAsync();
        (await w.SendAsync("POST", $"/projects/{x.Project}/payment-plans", new { downPaymentPercent = 40, years = 2, ownPrices = true })).EnsureSuccessStatusCode();
        return (w, x, (await PlansAsync(w, x)).Single(p => p.GetProperty("years").GetInt32() == 2).GetProperty("id").GetGuid());
    }

    private static async Task<List<JsonElement>> PlansAsync(Workspace w, Inventory x) => [.. (await w.GetAsync($"/projects/{x.Project}")).GetProperty("paymentPlans").EnumerateArray()];

    private static async Task<HttpResponseMessage> OfferAsync(Workspace w, Inventory x, string status, params object[] planPrices) =>
        await w.SendAsync("PUT", $"/units/{x.Unit}/offer", new { price = 1_000_000, status, version = (await w.UnitAsync(x)).GetProperty("version").GetString(), planPrices });

    private Task<JsonElement> PublicAsync(Inventory x, string path) => api.Factory.CreateClient().GetFromJsonAsync<JsonElement>($"/api/v1/public/projects/{x.Slug}{path}");

    private async Task<string> OptionsAsync(Inventory x) => string.Join(" ", (await PublicAsync(x, "/buildings/B1/units/101")).GetProperty("paymentOptions").EnumerateArray()
        .Select(o => $"{o.GetProperty("years")}:{o.GetProperty("price").GetDecimal():0}:{o.GetProperty("downPayment").GetDecimal():0}:{o.GetProperty("installment").GetDecimal():0}"));

    [Fact]
    public async Task A_plan_with_its_own_prices_is_offered_only_on_units_it_prices()
    {
        var (w, x, own) = await NewAsync();
        Assert.Equal("5:1000000:100000:45000", await OptionsAsync(x));

        (await OfferAsync(w, x, "available", new { planId = own, price = 900_000 })).EnsureSuccessStatusCode();
        Assert.Equal("5:1000000:100000:45000 2:900000:360000:67500", await OptionsAsync(x));
        var list = await PublicAsync(x, "/units");
        Assert.Equal("""[{"downPaymentPercent":10.00,"years":5,"installmentCount":20,"ownPrices":false},{"downPaymentPercent":40.00,"years":2,"installmentCount":8,"ownPrices":true}]""", list.GetProperty("plans").GetRawText());
        Assert.Equal(900_000, list.GetProperty("units")[0].GetProperty("planPrices")[0].GetDecimal());
        Assert.Equal(900_000, (await PublicAsync(x, "/buildings/B1")).GetProperty("units")[0].GetProperty("planPrices")[0].GetDecimal());
        Assert.Equal(1, (await PlansAsync(w, x))[1].GetProperty("pricedUnits").GetInt32());
        var change = (await w.GetAsync("/activity")).GetProperty("items").EnumerateArray().First(i => i.GetProperty("entityType").GetString() == "PaymentPlanPrice");
        Assert.Equal("101, 40% / 2", change.GetProperty("label").GetString());

        // Changing only the status keeps the price. A reserved unit's prices are not public.
        (await OfferAsync(w, x, "reserved")).EnsureSuccessStatusCode();
        Assert.Equal("", await OptionsAsync(x));
        Assert.DoesNotContain("900000", (await PublicAsync(x, "/units")).GetRawText() + (await PublicAsync(x, "/buildings/B1")).GetRawText());
        (await OfferAsync(w, x, "available")).EnsureSuccessStatusCode();
        Assert.EndsWith("2:900000:360000:67500", await OptionsAsync(x));

        (await OfferAsync(w, x, "available", new { planId = own, price = (decimal?)null })).EnsureSuccessStatusCode();
        Assert.Equal("5:1000000:100000:45000", await OptionsAsync(x));
    }

    [Fact]
    public async Task A_hidden_price_list_stays_hidden_and_goes_with_its_plan_or_unit()
    {
        var (w, x, own) = await NewAsync();
        (await OfferAsync(w, x, "available", new { planId = own, price = 912_345 })).EnsureSuccessStatusCode();
        var version = (await w.GetAsync($"/projects/{x.Project}")).GetProperty("version").GetString();
        (await w.SendAsync("PUT", $"/projects/{x.Project}", new { code = "P1", slug = x.Slug, nameEn = "P", nameAr = "م", locationEn = "C", locationAr = "ق", currency = "EGP", showPrices = false, version })).EnsureSuccessStatusCode();
        foreach (var path in new[] { "/units", "/buildings/B1", "/buildings/B1/units/101" })
        {
            var text = (await PublicAsync(x, path)).GetRawText();
            Assert.DoesNotContain("912345", text);
            Assert.DoesNotContain("40.00", text);
        }

        Assert.Equal(HttpStatusCode.OK, await w.StatusAsync("DELETE", $"/payment-plans/{own}"));
        Assert.Empty((await w.UnitAsync(x)).GetProperty("planPrices").EnumerateObject());
        Assert.Equal(HttpStatusCode.Conflict, (await OfferAsync(w, x, "available", new { planId = own, price = 1 })).StatusCode);
    }

    [Fact]
    public async Task Another_projects_plan_a_plan_on_main_prices_and_a_repeated_plan_are_refused()
    {
        var (w, x, own) = await NewAsync();
        var (_, _, foreign) = await NewAsync();
        foreach (var plan in new[] { foreign, x.Plan }) Assert.Equal(HttpStatusCode.Conflict, (await OfferAsync(w, x, "available", new { planId = plan, price = 5 })).StatusCode);
        var bad = await OfferAsync(w, x, "available", new { planId = own, price = -5 });
        Assert.Contains($"plan.{own}", await bad.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.BadRequest, await w.StatusAsync("POST", $"/projects/{x.Project}/payment-plans", new { downPaymentPercent = 40, years = 2 }));
    }

    [Theory]
    [InlineData("10% over 8 years", "Price (20 %, 4 years)", "offers")]
    [InlineData("السعر ١٠٪ على ٨ سنوات", "4 years - 20% DP", "everything")]
    public async Task Excel_has_a_column_for_each_price_list(string first, string second, string access)
    {
        var (owner, x, _) = await NewAsync();
        foreach (var (percent, years) in new[] { (10, 8), (20, 4) })
            (await owner.SendAsync("POST", $"/projects/{x.Project}/payment-plans", new { downPaymentPercent = percent, years, ownPrices = true })).EnsureSuccessStatusCode();
        var w = owner;
        if (access == "offers")
        {
            w = await owner.JoinAsync(api, "salesManager");
            var member = (await owner.GetAsync("/team")).GetProperty("members").EnumerateArray().Single(m => m.GetProperty("role").GetString() == "salesManager").GetProperty("id").GetGuid();
            (await owner.SendAsync("PUT", $"/team/members/{member}/access", new { role = "salesManager", importAccess = access })).EnsureSuccessStatusCode();
        }

        byte[] Sheet(params object?[][] rows)
        {
            using var book = new XLWorkbook();
            var sheet = book.AddWorksheet("Units");
            for (var r = 0; r < rows.Length; r++) for (var c = 0; c < rows[r].Length; c++) sheet.Cell(r + 1, c + 1).Value = XLCellValue.FromObject(rows[r][c]);
            using var stream = new MemoryStream();
            book.SaveAs(stream);
            return stream.ToArray();
        }
        async Task<JsonElement> PostAsync(byte[] file, string? token = null)
        {
            var form = new MultipartFormDataContent { { new ByteArrayContent(file), "file", "units.xlsx" } };
            if (token is not null) form.Add(new StringContent(token), "token");
            var r = await w.Http.PostAsync($"{w.Root}/projects/{x.Project}/import{(token is null ? "/preview" : "")}", form);
            var text = await r.Content.ReadAsStringAsync();
            Assert.True(r.IsSuccessStatusCode, text);
            return JsonDocument.Parse(text).RootElement;
        }

        var wrong = await PostAsync(Sheet(["Building", "Unit", first], ["B1", "101", "soon"]));
        Assert.Equal(("planPrice", "number"), (wrong.GetProperty("rows")[0].GetProperty("errors")[0].GetProperty("field").GetString(), wrong.GetProperty("rows")[0].GetProperty("errors")[0].GetProperty("code").GetString()));

        var file = Sheet(["Building", "Unit", first, second], ["B1", "101", 1_100_000, 950_000.555]);
        var preview = await PostAsync(file);
        Assert.Equal(["1100000", "950000.56"], preview.GetProperty("rows")[0].GetProperty("changes").EnumerateArray().Select(c => c.GetProperty("to").GetString()));
        await PostAsync(file, preview.GetProperty("token").GetString());
        Assert.Equal("5:1000000:100000:45000 8:1100000:110000:30938 4:950001:190000:47500", await OptionsAsync(x));

        // The downloaded file is read back as it is, in both languages.
        foreach (var lang in new[] { "en", "ar" })
        {
            var same = await PostAsync(await w.Http.GetByteArrayAsync($"{w.Root}/projects/{x.Project}/units.xlsx?lang={lang}"));
            Assert.Equal((1, 0), (same.GetProperty("unchanged").GetInt32(), same.GetProperty("ignoredColumns").GetArrayLength()));
        }

        file = Sheet(["Building", "Unit", first], ["B1", "101", null]);
        await PostAsync(file, (await PostAsync(file)).GetProperty("token").GetString());
        Assert.Equal("5:1000000:100000:45000 4:950001:190000:47500", await OptionsAsync(x));
    }

    [Fact]
    public async Task Buyers_see_delivery_and_finishing_and_Excel_fills_the_finishing()
    {
        var (w, x, _) = await NewAsync();
        var body = new { code = "B1", nameEn = "B", nameAr = "ب", lowestFloor = 0, highestFloor = 2, deliveryYear = 2028, deliveryQuarter = 3 };
        (await w.SendAsync("PUT", $"/buildings/{x.Building}", body)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.BadRequest, await w.StatusAsync("PUT", $"/buildings/{x.Building}", body with { deliveryQuarter = 5 }));

        using var book = new XLWorkbook();
        var sheet = book.AddWorksheet("Units");
        object[][] rows = [["Building", "Unit", "Finishing"], ["B1", "101", "نصف تشطيب"]];
        for (var r = 0; r < 2; r++) for (var c = 0; c < 3; c++) sheet.Cell(r + 1, c + 1).Value = XLCellValue.FromObject(rows[r][c]);
        using var stream = new MemoryStream();
        book.SaveAs(stream);
        MultipartFormDataContent Form() => new() { { new ByteArrayContent(stream.ToArray()), "file", "units.xlsx" } };
        var preview = await (await w.Http.PostAsync($"{w.Root}/projects/{x.Project}/import/preview", Form())).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("""[{"field":"finishing","from":null,"to":"semiFinished"}]""", preview.GetProperty("rows")[0].GetProperty("changes").GetRawText());
        var form = Form();
        form.Add(new StringContent(preview.GetProperty("token").GetString()!), "token");
        (await w.Http.PostAsync($"{w.Root}/projects/{x.Project}/import", form)).EnsureSuccessStatusCode();

        var unit = await PublicAsync(x, "/buildings/B1/units/101");
        Assert.Equal(("semiFinished", """{"year":2028,"quarter":3}"""), (unit.GetProperty("unit").GetProperty("finishing").GetString(), unit.GetProperty("delivery").GetRawText()));
        Assert.Equal("semiFinished", (await PublicAsync(x, "/units")).GetProperty("units")[0].GetProperty("finishing").GetString());
        Assert.Equal(2028, (await PublicAsync(x, "")).GetProperty("buildings")[0].GetProperty("delivery").GetProperty("year").GetInt32());
    }
}
