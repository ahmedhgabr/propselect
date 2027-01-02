using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PropSelect.Domain.Buildings;
using PropSelect.Domain.Inventory;

namespace PropSelect.Api.Integration.Tests;

[Collection(nameof(ApiCollection))]
public class PublicApiTests(ApiFixture api)
{
    private readonly HttpClient _http = api.Factory.CreateClient();
    private const string Root = "/api/v1/public/projects";

    private async Task<TestData> NewProject(bool publish = true, bool showPrices = true)
    {
        await using var db = api.CreateDb();
        var data = await TestData.CreateAsync(db, publish, showPrices);
        db.AddRange(data.Unit("101"), data.Unit("102", UnitStatus.Sold, 987_654m), data.Unit("103", UnitStatus.NotForSale, 876_543m));
        await db.SaveChangesAsync();
        return data;
    }

    private static object Inquiry(Guid? id = null, string phone = "01012345678", string name = "Test Buyer", string? building = "B1", string? unit = "101", string website = "") =>
        new { submissionId = id ?? Guid.NewGuid(), type = "callback", fullName = name, phone, language = "ar", buildingCode = building, unitNumber = unit, website };

    private async Task<int> SavedInquiries(TestData data)
    {
        await using var db = api.CreateDb();
        return await db.Inquiries.IgnoreQueryFilters().CountAsync(i => i.ProjectId == data.Project.Id);
    }

    [Fact]
    public async Task Sample_project_covers_the_whole_journey()
    {
        var project = await _http.GetFromJsonAsync<JsonElement>($"{Root}/sample-gardens");
        Assert.Equal(12, project.GetProperty("buildings").GetArrayLength());
        Assert.Equal(12, project.GetProperty("masterplan").GetProperty("shapes").GetArrayLength());
        Assert.EndsWith("Z", project.GetProperty("inventoryUpdatedAt").GetString());

        var villa = await _http.GetFromJsonAsync<JsonElement>($"{Root}/sample-gardens/buildings/V1");
        Assert.Equal(0, villa.GetProperty("floors").GetArrayLength());
        Assert.Equal(1, villa.GetProperty("units").GetArrayLength());
    }

    [Theory]
    [InlineData("")]
    [InlineData("/buildings/B1")]
    [InlineData("/buildings/B1/units/101")]
    [InlineData("/units")]
    public async Task Unpublished_project_is_not_found(string path)
    {
        var data = await NewProject(publish: false);
        Assert.Equal(HttpStatusCode.NotFound, (await _http.GetAsync($"{Root}/{data.Project.Slug}{path}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _http.PostAsJsonAsync($"{Root}/{data.Project.Slug}/inquiries", Inquiry())).StatusCode);
    }

    [Fact]
    public async Task Suspended_tenant_is_not_public()
    {
        var data = await NewProject();
        await using var db = api.CreateDb();
        await db.Tenants.Where(t => t.Id == data.Tenant.Id).ExecuteUpdateAsync(s => s.SetProperty(t => t.IsActive, false));
        Assert.Equal(HttpStatusCode.NotFound, (await _http.GetAsync($"{Root}/{data.Project.Slug}")).StatusCode);
    }

    [Fact]
    public async Task Units_not_for_sale_and_sold_prices_never_leak()
    {
        var data = await NewProject();
        var url = $"{Root}/{data.Project.Slug}";
        var project = await _http.GetFromJsonAsync<JsonElement>(url);
        Assert.Equal(2, project.GetProperty("buildings")[0].GetProperty("totalUnits").GetInt32());
        Assert.Equal(1, project.GetProperty("buildings")[0].GetProperty("availableUnits").GetInt32());
        Assert.Equal(1_000_000m, project.GetProperty("buildings")[0].GetProperty("priceFrom").GetDecimal());

        var building = await _http.GetStringAsync($"{url}/buildings/B1");
        Assert.DoesNotContain("\"103\"", building);
        Assert.DoesNotContain("987654", building);
        Assert.DoesNotContain("876543", building);
        Assert.Equal(HttpStatusCode.NotFound, (await _http.GetAsync($"{url}/buildings/B1/units/103")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _http.PostAsJsonAsync($"{url}/inquiries", Inquiry(unit: "103"))).StatusCode);
    }

    [Fact]
    public async Task All_units_are_listed_across_buildings_without_private_ones()
    {
        var data = await NewProject();
        await using (var db = api.CreateDb())
        {
            var villa = new Building(data.Tenant.Id, data.Project.Id, "V1", TestData.Text, 2);
            var unused = new UnitType(data.Tenant.Id, data.Project.Id, new("Secret type", "نوع سري"), null);
            db.AddRange(villa, unused);
            await db.SaveChangesAsync();
            db.Add(new Unit(data.Tenant.Id, data.Project.Id, villa.Id, null, data.Type.Id, "V1", 300, 4, 5, 5_000_000m, UnitStatus.Available, DateTime.UtcNow));
            await db.SaveChangesAsync();
        }
        await NewProject(); // Another project's units must not appear.

        var response = await _http.GetAsync($"{Root}/{data.Project.Slug}/units");
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("987654", body);
        Assert.DoesNotContain("876543", body);
        Assert.DoesNotContain("Secret", body);
        var list = JsonDocument.Parse(body).RootElement;
        Assert.Equal(1, list.GetProperty("types").GetArrayLength());
        var units = list.GetProperty("units").EnumerateArray().ToList();
        Assert.Equal(["B1/101", "B1/102", "V1/V1"], units.Select(u => $"{u.GetProperty("building")}/{u.GetProperty("number")}"));
        Assert.Equal(1_000_000m, units[0].GetProperty("price").GetDecimal());
        Assert.Equal(JsonValueKind.Null, units[1].GetProperty("price").ValueKind);
        Assert.Equal(JsonValueKind.Null, units[2].GetProperty("floor").ValueKind);
    }

    [Fact]
    public async Task The_list_of_all_units_is_compressed()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"{Root}/sample-gardens/units");
        request.Headers.AcceptEncoding.ParseAdd("gzip");
        Assert.Contains("gzip", (await _http.SendAsync(request)).Content.Headers.ContentEncoding);
    }

    [Fact]
    public async Task Hidden_prices_are_absent_from_every_response()
    {
        var data = await NewProject(showPrices: false);
        var url = $"{Root}/{data.Project.Slug}";
        foreach (var path in new[] { url, $"{url}/units", $"{url}/buildings/B1", $"{url}/buildings/B1/units/101" })
            Assert.DoesNotContain("1000000", await _http.GetStringAsync(path));
        var unit = await _http.GetFromJsonAsync<JsonElement>($"{url}/buildings/B1/units/101");
        Assert.Equal(0, unit.GetProperty("paymentOptions").GetArrayLength());
    }

    [Fact]
    public async Task Responses_do_not_expose_internal_ids()
    {
        var data = await NewProject();
        var url = $"{Root}/{data.Project.Slug}";
        foreach (var path in new[] { url, $"{url}/units", $"{url}/buildings/B1", $"{url}/buildings/B1/units/101" })
        {
            var body = await _http.GetStringAsync(path);
            foreach (var id in new[] { data.Tenant.Id, data.Project.Id, data.Building.Id, data.Floor.Id, data.Type.Id })
                Assert.DoesNotContain(id.ToString(), body);
        }
    }

    [Fact]
    public async Task Repeated_submission_is_saved_once_with_its_unit()
    {
        var data = await NewProject();
        var id = Guid.NewGuid();
        var responses = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ =>
            _http.PostAsJsonAsync($"{Root}/{data.Project.Slug}/inquiries", Inquiry(id))));
        Assert.All(responses, r => Assert.Equal(HttpStatusCode.Accepted, r.StatusCode));

        await using var db = api.CreateDb();
        var saved = await db.Inquiries.IgnoreQueryFilters().SingleAsync(i => i.ProjectId == data.Project.Id);
        Assert.Equal("+201012345678", saved.Phone);
        Assert.Equal(data.Building.Id, saved.BuildingId);
        Assert.NotNull(saved.UnitId);
    }

    [Fact]
    public async Task Different_people_may_share_a_phone_number()
    {
        var data = await NewProject();
        await _http.PostAsJsonAsync($"{Root}/{data.Project.Slug}/inquiries", Inquiry(name: "One"));
        await _http.PostAsJsonAsync($"{Root}/{data.Project.Slug}/inquiries", Inquiry(name: "Two"));
        Assert.Equal(2, await SavedInquiries(data));
    }

    [Fact]
    public async Task Invalid_inquiry_names_each_bad_field_and_saves_nothing()
    {
        var data = await NewProject();
        var response = await _http.PostAsJsonAsync($"{Root}/{data.Project.Slug}/inquiries", Inquiry(phone: "123", name: " "));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var errors = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors");
        Assert.Equal("invalid", errors.GetProperty("phone")[0].GetString());
        Assert.Equal("required", errors.GetProperty("fullName")[0].GetString());
        Assert.Equal(0, await SavedInquiries(data));
    }

    [Fact]
    public async Task Malformed_json_is_a_bad_request() =>
        Assert.Equal(HttpStatusCode.BadRequest, (await _http.PostAsync($"{Root}/sample-gardens/inquiries",
            new StringContent("{\"type\":\"nonsense\"}", System.Text.Encoding.UTF8, "application/json"))).StatusCode);

    [Fact]
    public async Task Bot_submission_looks_accepted_but_is_not_saved()
    {
        var data = await NewProject();
        var response = await _http.PostAsJsonAsync($"{Root}/{data.Project.Slug}/inquiries", Inquiry(website: "spam.example"));
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Equal(0, await SavedInquiries(data));
    }

    [Fact]
    public async Task Too_many_inquiries_are_refused()
    {
        var data = await NewProject();
        await using var limited = api.CreateFactory(inquiriesPerMinute: 2);
        var http = limited.CreateClient();
        var url = $"{Root}/{data.Project.Slug}/inquiries";
        await http.PostAsJsonAsync(url, Inquiry());
        await http.PostAsJsonAsync(url, Inquiry());
        Assert.Equal(HttpStatusCode.TooManyRequests, (await http.PostAsJsonAsync(url, Inquiry())).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await http.GetAsync($"{Root}/{data.Project.Slug}")).StatusCode);
    }
}
