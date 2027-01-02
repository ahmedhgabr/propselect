using Microsoft.AspNetCore.Mvc.Testing;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace PropSelect.Api.Integration.Tests;

/// <summary>A signed-in browser working in one workspace.</summary>
public sealed class Workspace(HttpClient http, string slug)
{
    public const string Password = "correct horse battery";

    public HttpClient Http => http;
    public string Slug => slug;
    public string Root => $"/api/v1/workspaces/{slug}";

    public static HttpClient Browser(ApiFixture api, WebApplicationFactory<Program>? site = null)
    {
        var http = (site ?? api.Factory).CreateClient();
        http.DefaultRequestHeaders.Add("X-PropSelect", "1");
        return http;
    }

    public static string NewEmail() => $"{Guid.NewGuid():N}@example.test";

    public static async Task<Workspace> RegisterAsync(ApiFixture api, WebApplicationFactory<Program>? site = null)
    {
        var http = Browser(api, site);
        (await http.PostAsJsonAsync("/api/v1/account/register", new { fullName = "Test Owner", email = NewEmail(), password = Password, workspaceName = "Test Homes" })).EnsureSuccessStatusCode();
        var account = await http.GetFromJsonAsync<JsonElement>("/api/v1/account");
        return new(http, account.GetProperty("workspaces")[0].GetProperty("slug").GetString()!);
    }

    /// <summary>Invites a new person and signs them in through the link.</summary>
    public async Task<Workspace> JoinAsync(ApiFixture api, string role)
    {
        var token = await InviteAsync(NewEmail(), role);
        var joined = Browser(api);
        (await joined.PostAsJsonAsync("/api/v1/account/invitation/accept", new { token, fullName = $"Test {role}", password = Password })).EnsureSuccessStatusCode();
        return new(joined, slug);
    }

    public async Task<string> InviteAsync(string email, string role)
    {
        var response = await SendAsync("POST", "/team/invitations", new { email, role });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString()!;
    }

    public Task<HttpResponseMessage> SendAsync(string method, string path, object? body = null) =>
        http.SendAsync(new(new(method), Root + path) { Content = body is null ? null : JsonContent.Create(body) });

    public async Task<HttpStatusCode> StatusAsync(string method, string path, object? body = null) => (await SendAsync(method, path, body)).StatusCode;

    public Task<JsonElement> GetAsync(string path) => http.GetFromJsonAsync<JsonElement>(Root + path);

    public async Task<Guid> CreateAsync(string path, object body)
    {
        var response = await SendAsync("POST", path, body);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    public static object ProjectBody(string slug, string? version = null, string nameEn = "Project", string? whatsApp = null) =>
        new { code = "P1", slug, nameEn, nameAr = "مشروع", locationEn = "Cairo", locationAr = "القاهرة", currency = "EGP", showPrices = true, whatsApp, version };

    public static object BuildingBody(string code = "B1", int? low = 0, int? high = 2) =>
        new { code, nameEn = "Building", nameAr = "مبنى", lowestFloor = low, highestFloor = high };

    public static readonly object TypeBody = new { nameEn = "Flat", nameAr = "شقة" };

    public static object UnitBody(Guid type, string number = "101", int? floor = 1, decimal? price = 1_000_000, string? version = null, string status = "available") =>
        new { number, floor, unitTypeId = type, area = 100, bedrooms = 2, bathrooms = 1, price, status, version };

    public async Task<Inventory> CreateInventoryAsync()
    {
        var projectSlug = $"p-{Guid.NewGuid():N}"[..20];
        var project = await CreateAsync("/projects", ProjectBody(projectSlug));
        var building = await CreateAsync($"/projects/{project}/buildings", BuildingBody());
        var type = await CreateAsync($"/projects/{project}/unit-types", TypeBody);
        var unit = await CreateAsync($"/buildings/{building}/units", UnitBody(type));
        (await SendAsync("POST", $"/projects/{project}/payment-plans", new { downPaymentPercent = 10, years = 5 })).EnsureSuccessStatusCode();
        (await SendAsync("POST", $"/projects/{project}/publish")).EnsureSuccessStatusCode();
        var plan = (await GetAsync($"/projects/{project}")).GetProperty("paymentPlans")[0].GetProperty("id").GetGuid();
        (await http.PostAsJsonAsync($"/api/v1/public/projects/{projectSlug}/inquiries",
            new { submissionId = Guid.NewGuid(), type = "callback", fullName = "Private Buyer", phone = "01012345678", language = "ar", buildingCode = "B1", unitNumber = "101" })).EnsureSuccessStatusCode();
        var inquiry = (await GetAsync("/inquiries")).GetProperty("items")[0].GetProperty("id").GetGuid();
        return new(project, projectSlug, building, type, unit, plan, inquiry);
    }

    public async Task<JsonElement> UnitAsync(Inventory x) => (await GetAsync($"/buildings/{x.Building}")).GetProperty("units").EnumerateArray().Single(u => u.GetProperty("id").GetGuid() == x.Unit);
}

public sealed record Inventory(Guid Project, string Slug, Guid Building, Guid Type, Guid Unit, Guid Plan, Guid Inquiry)
{
    /// <summary>Every workspace request that names one of these records, with a body that is otherwise valid.</summary>
    public (string Method, string Path, object? Body)[] Requests(Guid ownType) =>
    [
        ("GET", $"/projects/{Project}", null),
        ("PUT", $"/projects/{Project}", Workspace.ProjectBody("stolen", "AAAAAAAAAAE=")),
        ("POST", $"/projects/{Project}/publish", null),
        ("POST", $"/projects/{Project}/unpublish", null),
        ("POST", $"/projects/{Project}/payment-plans", new { downPaymentPercent = 5, years = 1 }),
        ("DELETE", $"/payment-plans/{Plan}", null),
        ("POST", $"/projects/{Project}/buildings", Workspace.BuildingBody("X9")),
        ("PUT", $"/projects/{Project}/location", new { mapUrl = "https://maps.example/x", nearby = Array.Empty<object>() }),
        ("PUT", $"/projects/{Project}/zones", new { buildingIds = new[] { Building }, zone = "X9" }),
        ("POST", $"/projects/{Project}/zones/rename", new { from = "X9", to = "X8" }),
        ("POST", $"/projects/{Project}/spots", new { nameEn = "X", nameAr = "س" }),
        ("GET", $"/buildings/{Building}", null),
        ("PUT", $"/buildings/{Building}", Workspace.BuildingBody("X9")),
        ("DELETE", $"/buildings/{Building}", null),
        ("GET", $"/projects/{Project}/unit-types", null),
        ("POST", $"/projects/{Project}/unit-types", Workspace.TypeBody),
        ("PUT", $"/unit-types/{Type}", Workspace.TypeBody),
        ("PUT", $"/unit-types/{Type}/rooms", new { rooms = Array.Empty<object>() }),
        ("DELETE", $"/unit-types/{Type}", null),
        ("GET", $"/buildings/{Building}/floor-drawings", null),
        ("PUT", $"/buildings/{Building}/floor-drawings/1/shapes", new { rowVersion = "AAAAAAAAAAE=", shapes = Array.Empty<object>() }),
        ("PUT", $"/buildings/{Building}/floor-drawings/1/visible", new { rowVersion = "AAAAAAAAAAE=", visible = true }),
        ("POST", $"/buildings/{Building}/floor-drawings/1/copy", new { rowVersion = "AAAAAAAAAAE=", visible = true, floors = new[] { new { floor = 2, units = new[] { new { from = Unit, to = Unit } } } } }),
        ("GET", $"/buildings/{Building}/floor-drawings/buildings", null),
        ("POST", $"/buildings/{Building}/floor-drawings/buildings", new { visible = true, buildings = new[] { new { id = Guid.NewGuid(), token = "x" } } }),
        ("GET", $"/projects/{Project}/units-template.xlsx", null),
        ("POST", $"/buildings/{Building}/floor-drawings/1/remove", new { rowVersion = "AAAAAAAAAAE=" }),
        ("POST", $"/buildings/{Building}/units", Workspace.UnitBody(ownType, "999")),
        ("PUT", $"/units/{Unit}", Workspace.UnitBody(ownType, "999", version: "AAAAAAAAAAE=")),
        ("PUT", $"/units/{Unit}/offer", new { price = 1, status = "sold", version = "AAAAAAAAAAE=" }),
        ("PUT", $"/units/{Unit}/reservation", new { holderId = Guid.NewGuid(), endsOn = "2030-01-01", version = "AAAAAAAAAAE=" }),
        ("POST", $"/units/{Unit}/release", new { version = "AAAAAAAAAAE=" }),
        ("GET", $"/projects/{Project}/website", null),
        ("PUT", $"/projects/{Project}/website", new { domain = "stolen.example.com" }),
        ("POST", $"/projects/{Project}/website/check", null),
        ("POST", $"/projects/{Project}/preview-link", null),
        ("DELETE", $"/projects/{Project}/preview-link", null),
        ("GET", $"/projects/{Project}/links", null),
        ("POST", $"/projects/{Project}/links", new { name = "Stolen" }),
        ("PUT", $"/projects/{Project}/import/headings", new { headings = new[] { new { key = "a", field = "building" }, new { key = "b", field = "number" } } }),
        ("POST", $"/projects/{Project}/import/missing", new { types = new[] { new { name = "X" } } }),
        ("GET", $"/projects/{Project}/unit-source", null),
        ("PUT", $"/projects/{Project}/unit-source/sheet", new { url = "https://sheets.example.com/x.xlsx" }),
        ("POST", $"/projects/{Project}/unit-source/sheet/headings", null),
        ("PUT", $"/projects/{Project}/unit-source/system", new { name = "Stolen" }),
        ("PUT", $"/projects/{Project}/unit-source/odoo", new { model = "x", matches = new[] { new { field = "building", source = "a" }, new { field = "number", source = "b" } } }),
        ("DELETE", $"/projects/{Project}/unit-source", null),
        ("PUT", $"/projects/{Project}/unit-source/run", new { inCharge = false }),
        ("POST", $"/projects/{Project}/unit-source/preview", null),
        ("POST", $"/projects/{Project}/unit-source/import", new { token = "x" }),
        ("GET", $"/projects/{Project}/price-changes", null),
        ("POST", $"/projects/{Project}/price-changes/preview", new { mainPrice = true, percent = 5 }),
        ("POST", $"/projects/{Project}/price-changes", new { mainPrice = true, percent = 5, token = "x" }),
        ("DELETE", $"/units/{Unit}", null),
        ("PUT", $"/inquiries/{Inquiry}/status", new { status = "closed" }),
        ("PUT", $"/inquiries/{Inquiry}/follow-up", new { note = "stolen", version = "AAAAAAAAAAE=" }),
    ];
}
