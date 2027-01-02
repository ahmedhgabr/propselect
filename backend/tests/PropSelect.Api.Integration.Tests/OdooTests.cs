using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PropSelect.Domain.Crm;

namespace PropSelect.Api.Integration.Tests;

[Collection(nameof(ApiCollection))]
public class OdooTests(ApiFixture api)
{
    private const string Odoo = "/integrations/odoo";

    private async Task<(Workspace W, Inventory X)> NewAsync()
    {
        var w = await Workspace.RegisterAsync(api);
        return (w, await w.CreateInventoryAsync());
    }

    private static async Task ConnectAsync(Workspace w, object form)
    {
        var r = await w.SendAsync("PUT", Odoo, form);
        Assert.True(r.IsSuccessStatusCode, await r.Content.ReadAsStringAsync());
    }

    private async Task AskAsync(Inventory x, string name = "Mona Ali", string? message = null)
    {
        var r = await Workspace.Browser(api).PostAsJsonAsync($"/api/v1/public/projects/{x.Slug}/inquiries",
            new { submissionId = Guid.NewGuid(), type = "siteVisit", fullName = name, phone = "01012345678", language = "ar", buildingCode = "B1", unitNumber = "101", message, units = new[] { new { buildingCode = "B1", number = "101" } } });
        r.EnsureSuccessStatusCode();
    }

    private static async Task<JsonElement> UntilAsync(Workspace w, string path, Func<JsonElement, bool> done)
    {
        JsonElement last = default;
        for (var i = 0; i < 100; i++, await Task.Delay(100))
            if (done(last = await w.GetAsync(path))) return last;
        throw new TimeoutException(last.GetRawText());
    }

    private static Task<JsonElement> UntilCountAsync(Workspace w, string what, int count) => UntilAsync(w, Odoo, o => o.GetProperty(what).GetInt32() == count);
    private static Task<JsonElement> UntilProblemAsync(Workspace w, string? problem) => UntilAsync(w, Odoo, o => o.GetProperty("connection").GetProperty("problem").GetString() == problem);

    /// <summary>Skips the waiting time between attempts.</summary>
    private async Task HurryAsync(Workspace w)
    {
        await using var db = api.CreateDb();
        var tenant = await db.Tenants.Where(t => t.Slug == w.Slug).Select(t => t.Id).SingleAsync();
        await db.CrmDeliveries.IgnoreQueryFilters().Where(d => d.TenantId == tenant).ExecuteUpdateAsync(s => s.SetProperty(d => d.NextAttemptAt, DateTime.UtcNow.AddMinutes(-1)));
        await db.CrmConnections.IgnoreQueryFilters().Where(d => d.TenantId == tenant).ExecuteUpdateAsync(s => s.SetProperty(d => d.NextAttemptAt, (DateTime?)null));
    }

    private static async Task RefusedAsync(Workspace w, object form, string field, string code)
    {
        var r = await w.SendAsync("PUT", Odoo, form);
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.StatusCode == HttpStatusCode.BadRequest, $"{field} {code}: {text}");
        Assert.True(JsonDocument.Parse(text).RootElement.GetProperty("errors").GetProperty(field)[0].GetString() == code, $"Expected {code} for {JsonSerializer.Serialize(form)}: {text}");
    }

    [Theory]
    [InlineData(true, "19.0", false)]
    [InlineData(false, "17.0", true)]
    public async Task Inquiries_become_leads_in_new_and_old_versions(bool json2, string version, bool oldProtocol)
    {
        await using var odoo = FakeOdoo.Start(json2);
        var (w, x) = await NewAsync(); // Its first inquiry came before the connection and is not sent.
        await ConnectAsync(w, odoo.Form(url: odoo.Url + "/web#action=5"));
        (await w.SendAsync("PUT", Odoo + "/settings", new { teamId = 4, language = "en" })).EnsureSuccessStatusCode();
        (await w.SendAsync("PUT", $"/projects/{x.Project}/zones", new { buildingIds = new[] { x.Building }, zone = "91" })).EnsureSuccessStatusCode();
        await using (var changes = api.CreateDb())
            await changes.Database.ExecuteSqlAsync($"UPDATE Projects SET ZoneWordEn = 'Zone', ZoneWordAr = N'منطقة' WHERE Id = {x.Project}");
        await AskAsync(x, "Mona <script>", "First line\n<img src=x onerror=alert(1)>");
        var overview = await UntilCountAsync(w, "sent", 1);

        var row = Assert.Single(odoo.Leads).Value;
        Assert.StartsWith("propselect.inquiry_", row[0]);
        Assert.Equal("Project · B1 · Unit 101 · Site visit requested", row[1]);
        Assert.Equal(("Mona <script>", "+201012345678", "", "4"), (row[2], row[3], row[5], row[6]));
        Assert.Contains("<li>Price when sent: 1,000,000 EGP</li>", row[4]);
        Assert.Contains("<li>Building: B1 (Building) · Zone 91</li>", System.Net.WebUtility.HtmlDecode(row[4]));
        Assert.Contains("<li>Units on the buyer's list: B1 · 101</li>", System.Net.WebUtility.HtmlDecode(row[4]));
        Assert.Contains("First line<br>&lt;img", row[4]);
        Assert.DoesNotContain("<img", row[4]);

        var c = overview.GetProperty("connection");
        Assert.Equal((odoo.Url, oldProtocol, "active", "New projects"), (c.GetProperty("url").GetString(), c.GetProperty("oldProtocol").GetBoolean(), c.GetProperty("state").GetString(), c.GetProperty("teamName").GetString()));
        Assert.StartsWith(version, c.GetProperty("serverVersion").GetString());
        var items = (await w.GetAsync("/inquiries")).GetProperty("items");
        Assert.Equal("sent", items[0].GetProperty("crmStatus").GetString());
        Assert.StartsWith(odoo.Url + "/web#id=", items[0].GetProperty("crmUrl").GetString());
        Assert.Equal(JsonValueKind.Null, items[1].GetProperty("crmStatus").ValueKind);

        // The key can be used but never seen again.
        await using var db = api.CreateDb();
        var saved = await db.CrmConnections.IgnoreQueryFilters().SingleAsync(e => e.Url == odoo.Url);
        Assert.DoesNotContain(odoo.Key, saved.ProtectedKey);
        await ConnectAsync(w, odoo.Form(key: "", language: "ar"));
        foreach (var path in new[] { Odoo, Odoo + "/deliveries", "/activity" })
        {
            var text = (await w.GetAsync(path)).GetRawText();
            Assert.DoesNotContain(odoo.Key, text);
            Assert.DoesNotContain("rotectedKey", text);
            Assert.DoesNotContain(saved.ProtectedKey, text);
        }
    }

    [Fact]
    public async Task An_unreachable_server_loses_nothing()
    {
        await using var odoo = FakeOdoo.Start();
        var (w, x) = await NewAsync();
        await ConnectAsync(w, odoo.Form());
        odoo.Down = true;
        for (var i = 0; i < 3; i++) await AskAsync(x);
        var o = await UntilProblemAsync(w, "unreachable");
        Assert.Equal((3, 0, "active"), (o.GetProperty("waiting").GetInt32(), o.GetProperty("failed").GetInt32(), o.GetProperty("connection").GetProperty("state").GetString()));
        Assert.True(o.GetProperty("connection").GetProperty("nextAttemptAt").GetDateTime() > DateTime.UtcNow);

        // However often it fails, the inquiries keep waiting.
        for (var i = 0; i < 7; i++)
        {
            await HurryAsync(w);
            await UntilAsync(w, Odoo, e => e.GetProperty("connection").GetProperty("nextAttemptAt").ValueKind != JsonValueKind.Null);
        }
        Assert.Equal(3, (await w.GetAsync(Odoo)).GetProperty("waiting").GetInt32());
        odoo.Down = false;
        (await w.SendAsync("POST", Odoo + "/check")).EnsureSuccessStatusCode();
        await HurryAsync(w);
        await UntilCountAsync(w, "sent", 3);
        Assert.Equal(3, odoo.Leads.Count);
    }

    [Fact]
    public async Task A_lost_answer_does_not_create_a_second_lead()
    {
        await using var odoo = FakeOdoo.Start();
        var (w, x) = await NewAsync();
        await ConnectAsync(w, odoo.Form());
        odoo.LoseAnswers = true;
        await AskAsync(x);
        await UntilProblemAsync(w, "unreachable");
        Assert.Single(odoo.Leads);
        odoo.LoseAnswers = false;
        await HurryAsync(w);
        await UntilCountAsync(w, "sent", 1);
        Assert.Single(odoo.Leads);
        Assert.True(odoo.Loads >= 2);
    }

    [Fact]
    public async Task A_dropped_connection_is_tried_again_at_once()
    {
        await using var odoo = FakeOdoo.Start(json2: false);
        var (w, x) = await NewAsync();
        odoo.Drops = 2;
        await ConnectAsync(w, odoo.Form());
        odoo.Drops = 2;
        await AskAsync(x);
        await UntilCountAsync(w, "sent", 1);
        Assert.Equal(1, (await w.GetAsync(Odoo + "/deliveries")).GetProperty("items")[0].GetProperty("attempts").GetInt32());
        Assert.Single(odoo.Leads);
    }

    [Fact]
    public async Task A_refused_lead_is_shown_and_can_be_sent_again()
    {
        await using var odoo = FakeOdoo.Start();
        var (w, x) = await NewAsync();
        await ConnectAsync(w, odoo.Form());
        odoo.Refusal = "Missing required value for the field 'Region' (x_region)";
        await AskAsync(x);
        for (var i = 1; i <= CrmDelivery.MaxRejections; i++)
        {
            await UntilAsync(w, Odoo + "/deliveries", d => d.GetProperty("items")[0].GetProperty("attempts").GetInt32() == i);
            await HurryAsync(w);
        }
        await UntilCountAsync(w, "failed", 1);
        var item = (await w.GetAsync(Odoo + "/deliveries?status=failed")).GetProperty("items")[0];
        Assert.Equal((odoo.Refusal, "rejected"), (item.GetProperty("problemDetail").GetString(), item.GetProperty("problem").GetString()));
        await Task.Delay(500);
        Assert.Equal(CrmDelivery.MaxRejections, odoo.Loads); // It really stopped.
        Assert.Equal("active", (await w.GetAsync(Odoo)).GetProperty("connection").GetProperty("state").GetString());

        odoo.Refusal = null;
        await AskAsync(x); // Others were never held up.
        await UntilCountAsync(w, "sent", 1);
        (await w.SendAsync("POST", $"{Odoo}/deliveries/{item.GetProperty("id").GetGuid()}/retry")).EnsureSuccessStatusCode();
        await UntilCountAsync(w, "sent", 2);
        (await w.SendAsync("POST", $"{Odoo}/deliveries/{item.GetProperty("id").GetGuid()}/retry")).EnsureSuccessStatusCode();
        Assert.Equal(2, (await w.GetAsync(Odoo)).GetProperty("sent").GetInt32()); // Already sent: nothing to do.
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_withdrawn_key_stops_sending_until_a_new_one_is_entered(bool json2)
    {
        await using var odoo = FakeOdoo.Start(json2);
        var (w, x) = await NewAsync();
        await ConnectAsync(w, odoo.Form());
        var old = odoo.Key;
        odoo.Key = "another-key";
        await AskAsync(x);
        var o = await UntilProblemAsync(w, "keyRefused");
        Assert.Equal(("blocked", 1), (o.GetProperty("connection").GetProperty("state").GetString(), o.GetProperty("waiting").GetInt32()));
        await RefusedAsync(w, odoo.Form(key: old), "apiKey", "keyRefused");
        await HurryAsync(w);
        await Task.Delay(600);
        Assert.Equal(1, (await w.GetAsync(Odoo)).GetProperty("waiting").GetInt32());
        await ConnectAsync(w, odoo.Form());
        await HurryAsync(w);
        await UntilCountAsync(w, "sent", 1);
    }

    [Fact]
    public async Task Wrong_details_are_refused_with_a_reason_and_save_nothing()
    {
        await using var odoo = FakeOdoo.Start();
        await using var old = FakeOdoo.Start(json2: false);
        var (w, _) = await NewAsync();
        await RefusedAsync(w, new { language = "en" }, "url", "required");
        await RefusedAsync(w, odoo.Form(url: "ftp://odoo.example"), "url", "invalid");
        await RefusedAsync(w, odoo.Form(url: "https://user:pass@odoo.example"), "url", "invalid");
        await RefusedAsync(w, odoo.Form(url: "http://127.0.0.1:1"), "url", "unreachable");
        await RefusedAsync(w, odoo.Form(key: "bad"), "apiKey", "keyRefused");
        await RefusedAsync(w, odoo.Form(key: ""), "apiKey", "required");
        await RefusedAsync(w, odoo.Form(database: "nope"), "database", "database");
        await RefusedAsync(w, old.Form(database: "nope"), "database", "database");
        await RefusedAsync(w, old.Form(database: null), "database", "required");
        await RefusedAsync(w, old.Form(login: null), "login", "required");
        odoo.MayCreateLeads = false;
        await RefusedAsync(w, odoo.Form(), "apiKey", "noAccess");
        Assert.Equal(JsonValueKind.Null, (await w.GetAsync(Odoo)).GetProperty("connection").ValueKind);
        Assert.Equal(HttpStatusCode.NotFound, await w.StatusAsync("POST", Odoo + "/check"));

        odoo.MayCreateLeads = true;
        await ConnectAsync(w, odoo.Form(login: null, database: null)); // Version 19 needs only the address and key.
        Assert.Equal(HttpStatusCode.BadRequest, await w.StatusAsync("PUT", Odoo + "/settings", new { teamId = 99, language = "en" }));
        // The saved key must not go to another server without being typed again.
        await RefusedAsync(w, old.Form(key: "", database: null, login: null), "apiKey", "required");
        await RefusedAsync(w, odoo.Form(key: "", database: null, login: "someone@else.test"), "apiKey", "required");
    }

    [Fact]
    public async Task Our_own_network_cannot_be_reached_through_the_address()
    {
        await using var odoo = FakeOdoo.Start();
        var (w, _) = await NewAsync();
        await using var strict = api.CreateFactory(1000, allowPrivateCrm: false);
        var http = strict.CreateClient();
        http.DefaultRequestHeaders.Add("X-PropSelect", "1");
        (await http.PostAsJsonAsync("/api/v1/account/register", new { fullName = "Owner", email = Workspace.NewEmail(), password = Workspace.Password, workspaceName = "Strict " + Guid.NewGuid().ToString("N")[..8] })).EnsureSuccessStatusCode();
        var slug = (await http.GetFromJsonAsync<JsonElement>("/api/v1/account")).GetProperty("workspaces")[0].GetProperty("slug").GetString()!;
        w = new Workspace(http, slug);
        await RefusedAsync(w, odoo.Form(), "url", "invalid"); // Plain http.
        foreach (var host in new[] { "127.0.0.1", "localhost", "[::1]", "[::ffff:10.0.0.1]", "10.1.2.3", "172.16.0.1", "192.168.1.1", "169.254.169.254", "100.100.0.1", "0.0.0.0", "2130706433", "[fd00::1]", "[fe80::1]", "[64:ff9b::a00:1]", "[2002:a00:1::]" })
            await RefusedAsync(w, odoo.Form(url: $"https://{host}"), "url", "privateAddress");
        Assert.Empty(odoo.Leads);
    }

    [Fact]
    public async Task Only_administrators_of_the_workspace_manage_the_connection()
    {
        await using var odoo = FakeOdoo.Start();
        var (w, x) = await NewAsync();
        await ConnectAsync(w, odoo.Form());
        await AskAsync(x);
        await UntilCountAsync(w, "sent", 1);
        var id = (await w.GetAsync(Odoo + "/deliveries")).GetProperty("items")[0].GetProperty("id").GetGuid();
        (string, string, object?)[] requests =
        [
            ("GET", "", null), ("PUT", "", odoo.Form()), ("POST", "/check", null), ("GET", "/teams", null), ("PUT", "/settings", new { language = "en" }),
            ("GET", "/deliveries", null), ("POST", "/deliveries/retry", null), ("POST", $"/deliveries/{id}/retry", null), ("DELETE", "", null),
        ];
        foreach (var role in new[] { "projectManager", "salesManager", "viewer" })
        {
            var member = await w.JoinAsync(api, role);
            foreach (var (method, path, body) in requests) Assert.Equal(HttpStatusCode.Forbidden, await member.StatusAsync(method, Odoo + path, body));
        }
        Assert.Equal(HttpStatusCode.OK, await (await w.JoinAsync(api, "administrator")).StatusAsync("GET", Odoo));

        var other = await Workspace.RegisterAsync(api);
        Assert.Equal(JsonValueKind.Null, (await other.GetAsync(Odoo)).GetProperty("connection").ValueKind);
        Assert.Equal(0, (await other.GetAsync(Odoo + "/deliveries")).GetProperty("total").GetInt32());
        Assert.Equal(HttpStatusCode.NotFound, await other.StatusAsync("POST", $"{Odoo}/deliveries/{id}/retry"));
        Assert.Equal(HttpStatusCode.NotFound, await other.StatusAsync("DELETE", Odoo));
    }

    [Fact]
    public async Task Each_workspace_sends_only_to_its_own_server_and_one_does_not_hold_up_another()
    {
        await using var first = FakeOdoo.Start();
        await using var second = FakeOdoo.Start(json2: false);
        var (a, xa) = await NewAsync();
        var (b, xb) = await NewAsync();
        await ConnectAsync(a, first.Form());
        await ConnectAsync(b, second.Form());
        first.Down = true;
        await using var another = api.CreateFactory(1000); // A second copy of the app shares the queue.
        _ = another.Services;
        await Task.WhenAll(Enumerable.Range(0, 12).Select(i => AskAsync(i % 2 == 0 ? xa : xb, i % 2 == 0 ? "Buyer A" : "Buyer B")));
        await UntilCountAsync(b, "sent", 6);
        first.Down = false;
        (await a.SendAsync("POST", Odoo + "/check")).EnsureSuccessStatusCode();
        await HurryAsync(a);
        await UntilCountAsync(a, "sent", 6);
        Assert.Equal((6, 6), (first.Leads.Count, second.Leads.Count));
        Assert.All(first.Leads.Values, l => Assert.Equal("Buyer A", l[2]));
        Assert.All(second.Leads.Values, l => Assert.Equal("Buyer B", l[2]));
    }

    [Fact]
    public async Task Disconnecting_deletes_the_key_and_keeps_waiting_inquiries()
    {
        await using var odoo = FakeOdoo.Start();
        var (w, x) = await NewAsync();
        await ConnectAsync(w, odoo.Form());
        odoo.Down = true;
        await AskAsync(x);
        await UntilProblemAsync(w, "unreachable");
        (await w.SendAsync("DELETE", Odoo)).EnsureSuccessStatusCode();
        await AskAsync(x); // Without a connection nothing is queued.
        await using (var db = api.CreateDb()) Assert.False(await db.CrmConnections.IgnoreQueryFilters().AnyAsync(c => c.Url == odoo.Url));
        Assert.Equal(1, (await w.GetAsync(Odoo)).GetProperty("waiting").GetInt32());
        odoo.Down = false;
        await ConnectAsync(w, odoo.Form(language: "ar"));
        await HurryAsync(w);
        await UntilCountAsync(w, "sent", 1);
        Assert.Contains("طلب زيارة الموقع", Assert.Single(odoo.Leads).Value[1]);
    }
}
