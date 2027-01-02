using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PropSelect.Domain.Crm;
using PropSelect.Infrastructure.Mail;
using PropSelect.Infrastructure.Operations;

namespace PropSelect.Api.Integration.Tests;

/// <summary>Email links, privacy and running on the public internet.</summary>
[Collection(nameof(ApiCollection))]
public class PilotTests(ApiFixture api)
{
    private const string Account = "/api/v1/account";

    internal sealed class Outbox : IMailer
    {
        public ConcurrentQueue<Message> Sent { get; } = [];
        public bool Enabled => true;
        public void Queue(Message message) => Sent.Enqueue(message);
        public Message To(string email, string kind) => Sent.Last(m => m.To == email && m.Kind == kind);
        public static string Token(Message m) => Regex.Match(m.Text, @"https://site\.test/\w+#(\S+)").Groups[1].Value;
    }

    private (WebApplicationFactory<Program> App, Outbox Mail) WithMail(Action<IWebHostBuilder>? more = null)
    {
        var mail = new Outbox();
        return (api.CreateFactory(1000, change: b =>
        {
            b.UseSetting("App:PublicUrl", "https://site.test");
            b.ConfigureTestServices(s => s.AddSingleton<IMailer>(mail));
            more?.Invoke(b);
        }), mail);
    }

    private static HttpClient Browser(WebApplicationFactory<Program> app)
    {
        var http = app.CreateClient();
        http.DefaultRequestHeaders.Add("X-PropSelect", "1");
        return http;
    }

    private static object Registration(string email, string name = "New Homes", string? code = null) =>
        new { fullName = "Nour", email, password = Workspace.Password, workspaceName = name, code, language = "en" };

    private static async Task<string?> ErrorAsync(HttpResponseMessage r, string field)
    {
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        return (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors").GetProperty(field)[0].GetString();
    }

    private static async Task<HttpStatusCode> PostAsync(HttpClient http, string path, object body) => (await http.PostAsJsonAsync(Account + path, body)).StatusCode;
    private static async Task<HttpStatusCode> WhoAsync(HttpClient http) => (await http.GetAsync(Account)).StatusCode;

    [Fact]
    public async Task An_email_address_must_be_confirmed_with_link_and_password()
    {
        var (app, mail) = WithMail();
        await using var _ = app;
        var (http, email) = (Browser(app), Workspace.NewEmail());
        var r = await http.PostAsJsonAsync(Account + "/register", Registration(email));
        Assert.True((await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("confirmEmail").GetBoolean());
        Assert.Equal(HttpStatusCode.Unauthorized, await WhoAsync(http));
        Assert.Equal("unconfirmed", await ErrorAsync(await http.PostAsJsonAsync(Account + "/login", new { email, password = Workspace.Password }), "email"));
        Assert.Equal("wrong", await ErrorAsync(await http.PostAsJsonAsync(Account + "/login", new { email, password = "something else" }), "password"));
        Assert.Single(mail.Sent); // Not more than one a minute.

        var token = Outbox.Token(mail.To(email, "confirmation"));
        // The owner of an address that a stranger registered does not know the password, so opening the link changes nothing.
        Assert.Equal("wrong", await ErrorAsync(await http.PostAsJsonAsync(Account + "/confirm", new { token, password = "not my password" }), "password"));
        foreach (var bad in new[] { "", "x", token + "x", $"{Guid.NewGuid():N}.{token.Split('.')[1]}", "a.b.c" })
            Assert.Equal(HttpStatusCode.NotFound, await PostAsync(http, "/confirm", new { token = bad, password = Workspace.Password }));
        Assert.Equal(HttpStatusCode.OK, await PostAsync(http, "/confirm", new { token, password = Workspace.Password }));
        Assert.Equal(HttpStatusCode.OK, await WhoAsync(http));
    }

    [Fact]
    public async Task A_forgotten_password_is_replaced_once_and_ends_other_sessions()
    {
        var (app, mail) = WithMail(b => b.ConfigureTestServices(s => s.Configure<Microsoft.AspNetCore.Identity.SecurityStampValidatorOptions>(o => o.ValidationInterval = TimeSpan.Zero)));
        await using var _ = app;
        var (thief, owner, email) = (Browser(app), Browser(app), Workspace.NewEmail());
        await thief.PostAsJsonAsync(Account + "/register", Registration(email));
        await PostAsync(thief, "/confirm", new { token = Outbox.Token(mail.To(email, "confirmation")), password = Workspace.Password });
        Assert.Equal(HttpStatusCode.OK, await WhoAsync(thief));
        for (var i = 0; i < 5; i++) await PostAsync(owner, "/login", new { email, password = "wrong guess" });
        Assert.Equal("locked", await ErrorAsync(await owner.PostAsJsonAsync(Account + "/login", new { email, password = Workspace.Password }), "password"));

        var known = await owner.PostAsJsonAsync(Account + "/password/forgot", new { email = email.ToUpperInvariant(), language = "ar" });
        var unknown = await owner.PostAsJsonAsync(Account + "/password/forgot", new { email = Workspace.NewEmail() });
        Assert.Equal((known.StatusCode, await known.Content.ReadAsStringAsync()), (unknown.StatusCode, await unknown.Content.ReadAsStringAsync()));
        await PostAsync(owner, "/password/forgot", new { email });
        var message = Assert.Single(mail.Sent, m => m.Kind == "password");
        Assert.Contains("dir=\"rtl\"", message.Html);

        var token = Outbox.Token(message);
        Assert.NotEqual(HttpStatusCode.OK, await PostAsync(owner, "/confirm", new { token, password = Workspace.Password })); // Each link does one thing.
        Assert.Equal("short", await ErrorAsync(await owner.PostAsJsonAsync(Account + "/password/reset", new { token, password = "short" }), "password"));
        Assert.Equal(HttpStatusCode.OK, await PostAsync(owner, "/password/reset", new { token, password = "a brand new password" }));
        Assert.Equal(HttpStatusCode.OK, await WhoAsync(owner));
        Assert.Equal(HttpStatusCode.Unauthorized, await WhoAsync(thief));
        Assert.Equal(HttpStatusCode.NotFound, await PostAsync(thief, "/password/reset", new { token, password = "used a second time" }));
        Assert.Equal("wrong", await ErrorAsync(await thief.PostAsJsonAsync(Account + "/login", new { email, password = Workspace.Password }), "password"));
    }

    [Fact]
    public async Task Invitations_are_emailed_and_the_inviter_never_sees_the_link()
    {
        var (app, mail) = WithMail();
        await using var _ = app;
        var (http, email, guest) = (Browser(app), Workspace.NewEmail(), Workspace.NewEmail());
        await http.PostAsJsonAsync(Account + "/register", Registration(email, "Win big: https://evil.test/<b>now</b>"));
        await PostAsync(http, "/confirm", new { token = Outbox.Token(mail.To(email, "confirmation")), password = Workspace.Password });
        var slug = (await http.GetFromJsonAsync<JsonElement>(Account)).GetProperty("workspaces")[0].GetProperty("slug").GetString()!;
        var answer = await new Workspace(http, slug).SendAsync("POST", "/team/invitations", new { email = guest, role = "viewer", language = "en" });
        var token = Outbox.Token(mail.To(guest, "invitation"));
        var text = await answer.Content.ReadAsStringAsync();
        Assert.True(answer.IsSuccessStatusCode);
        Assert.DoesNotContain(token, text);
        Assert.DoesNotContain("evil.test", mail.To(guest, "invitation").Text);
        Assert.DoesNotContain("<b>", mail.To(guest, "invitation").Html);

        var joined = Browser(app);
        Assert.Equal(HttpStatusCode.OK, await PostAsync(joined, "/invitation/accept", new { token, fullName = "Guest", password = Workspace.Password }));
        Assert.Equal(HttpStatusCode.OK, await PostAsync(Browser(app), "/login", new { email = guest, password = Workspace.Password })); // Confirmed by the link.
    }

    [Fact]
    public async Task Chosen_members_are_told_about_a_request_without_the_buyers_details()
    {
        var owner = await Workspace.RegisterAsync(api);
        await owner.JoinAsync(api, "salesManager");
        await owner.JoinAsync(api, "viewer");
        var x = await owner.CreateInventoryAsync();
        async Task<JsonElement[]> Members() => [.. (await owner.GetAsync("/team")).GetProperty("members").EnumerateArray()];
        JsonElement Of(JsonElement[] all, string role) => all.Single(m => m.GetProperty("role").GetString() == role);
        async Task Choose(string role, bool alerts) => (await owner.SendAsync("PUT", $"/team/members/{Of(await Members(), role).GetProperty("id").GetGuid()}/access",
            new { role, importAccess = "none", inquiryAlerts = alerts })).EnsureSuccessStatusCode();

        // Owners start with alerts, and the others only when chosen. A viewer can't open inquiries, so never gets them.
        Assert.True(Of(await Members(), "owner").GetProperty("inquiryAlerts").GetBoolean());
        Assert.False(Of(await Members(), "salesManager").GetProperty("inquiryAlerts").GetBoolean());
        await Choose("owner", false);
        await Choose("salesManager", true);
        await Choose("viewer", true);
        var members = await Members();
        Assert.False(Of(members, "viewer").GetProperty("inquiryAlerts").GetBoolean());

        var (app, mail) = WithMail();
        await using var _ = app;
        var request = new { submissionId = Guid.NewGuid(), type = "callback", fullName = "Secret Buyer", phone = "01099988877", message = "Private words", language = "ar", buildingCode = "B1", unitNumber = "101" };
        for (var i = 0; i < 2; i++) // A repeated submission is the same request.
            Assert.Equal(HttpStatusCode.Accepted, (await app.CreateClient().PostAsJsonAsync($"/api/v1/public/projects/{x.Slug}/inquiries", request)).StatusCode);

        var sent = Assert.Single(mail.Sent);
        Assert.Equal(Of(members, "salesManager").GetProperty("email").GetString(), sent.To);
        Assert.Contains($"https://site.test/w/{owner.Slug}/inquiries", sent.Text);
        Assert.Contains("B1 · 101", sent.Text);
        foreach (var secret in new[] { "Secret", "99988877", "Private words" })
        {
            Assert.DoesNotContain(secret, sent.Text + sent.Html + sent.Subject);
        }

        // Anyone can send requests, so the emails have a limit, while every request is still saved.
        for (var i = 0; i < 35; i++)
            await app.CreateClient().PostAsJsonAsync($"/api/v1/public/projects/{x.Slug}/inquiries", request with { submissionId = Guid.NewGuid() });
        Assert.Equal(30, mail.Sent.Count);
        Assert.Equal(37, (await owner.GetAsync("/inquiries")).GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task Whoever_holds_a_unit_is_reminded_once_before_each_end_date()
    {
        var owner = await Workspace.RegisterAsync(api);
        var x = await owner.CreateInventoryAsync();
        var seller = await owner.JoinAsync(api, "salesManager");
        var email = (await seller.Http.GetFromJsonAsync<JsonElement>(Account)).GetProperty("email").GetString()!;
        var me = (await seller.GetAsync("/reservations/people"))[0].GetProperty("id").GetGuid();
        async Task HoldAsync(int days) => (await seller.SendAsync("PUT", $"/units/{x.Unit}/reservation",
            new { holderId = me, endsOn = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(days), note = "Deposit of Mona", version = (await seller.UnitAsync(x)).GetProperty("version").GetString() })).EnsureSuccessStatusCode();
        var (app, mail) = WithMail();
        await using var _ = app;
        async Task<int> SendAsync()
        {
            await app.Services.GetRequiredService<Reminders>().SendAsync(default);
            return mail.Sent.Count(m => m.To == email);
        }

        await HoldAsync(5);
        Assert.Equal(0, await SendAsync());
        await HoldAsync(1);
        Assert.Equal((1, 1), (await SendAsync(), await SendAsync()));
        var sent = mail.To(email, "reservation reminder");
        Assert.Contains("B1 · 101", sent.Text);
        Assert.Contains($"https://site.test/w/{owner.Slug}/reservations", sent.Text);
        Assert.DoesNotContain("Mona", sent.Text + sent.Html);
        await HoldAsync(5);
        await HoldAsync(1); // Back to a day it was reminded of already.
        Assert.Equal(1, await SendAsync());
        await HoldAsync(0);
        Assert.Equal(2, await SendAsync());
        Assert.Equal("reserved", (await seller.UnitAsync(x)).GetProperty("status").GetString());
    }

    [Fact]
    public async Task Registration_can_need_a_code()
    {
        await using var app = api.CreateFactory(1000, change: b => b.UseSetting("Accounts:RegistrationCode", "pilot-code-123"));
        var http = Browser(app);
        Assert.True((await http.GetFromJsonAsync<JsonElement>(Account + "/options")).GetProperty("codeNeeded").GetBoolean());
        foreach (var code in new[] { null, "", "pilot-code-124" })
            Assert.Equal("registrationClosed", await ErrorAsync(await http.PostAsJsonAsync(Account + "/register", Registration(Workspace.NewEmail(), code: code)), "code"));
        Assert.Equal(HttpStatusCode.OK, await PostAsync(http, "/register", Registration(Workspace.NewEmail(), code: "pilot-code-123")));
    }

    [Fact]
    public async Task Workspaces_with_the_same_name_can_be_created_at_the_same_instant()
    {
        var name = $"Twin {Guid.NewGuid():N}"[..20];
        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => PostAsync(Workspace.Browser(api), "/register", Registration(Workspace.NewEmail(), name))));
        Assert.All(results, r => Assert.Equal(HttpStatusCode.OK, r));
        var email = Workspace.NewEmail();
        results = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => PostAsync(Workspace.Browser(api), "/register", Registration(email))));
        Assert.Single(results, HttpStatusCode.OK);
        Assert.Equal(3, results.Count(r => r == HttpStatusCode.BadRequest));
    }

    [Fact]
    public async Task Buyers_see_who_gets_their_details_and_can_be_forgotten()
    {
        await using var odoo = FakeOdoo.Start();
        var w = await Workspace.RegisterAsync(api);
        var x = await w.CreateInventoryAsync();
        Assert.Equal("httpsNeeded", await ErrorAsync(await w.SendAsync("PUT", "/privacy", new { policyUrl = "javascript:alert(1)" }), "policyUrl"));
        Assert.Equal("invalid", await ErrorAsync(await w.SendAsync("PUT", "/privacy", new { keepInquiriesMonths = 5 }), "keepInquiriesMonths"));
        (await w.SendAsync("PUT", "/privacy", new { policyUrl = "https://homes.test/privacy" })).EnsureSuccessStatusCode();
        foreach (var path in new[] { "", "/buildings/B1/units/101" })
        {
            var d = (await w.Http.GetFromJsonAsync<JsonElement>($"/api/v1/public/projects/{x.Slug}{path}")).GetProperty("developer");
            Assert.Equal(("Test Homes", "https://homes.test/privacy"), (d.GetProperty("name").GetString(), d.GetProperty("policyUrl").GetString()));
        }

        (await w.SendAsync("PUT", "/integrations/odoo", odoo.Form())).EnsureSuccessStatusCode();
        odoo.Down = true; // Still waiting to be sent, and it must not go out after it was deleted.
        (await w.Http.PostAsJsonAsync($"/api/v1/public/projects/{x.Slug}/inquiries", new { submissionId = Guid.NewGuid(), type = "callback", fullName = "Forget Me", phone = "01012345678", language = "en" })).EnsureSuccessStatusCode();
        var id = (await w.GetAsync("/inquiries")).GetProperty("items")[0].GetProperty("id").GetGuid();
        Assert.Equal(1, (await w.GetAsync("/integrations/odoo")).GetProperty("waiting").GetInt32());
        foreach (var role in new[] { "salesManager", "projectManager", "viewer" })
        {
            var member = await w.JoinAsync(api, role);
            Assert.Equal(HttpStatusCode.Forbidden, await member.StatusAsync("DELETE", $"/inquiries/{id}"));
            Assert.Equal(HttpStatusCode.Forbidden, await member.StatusAsync("GET", "/privacy"));
            Assert.Equal(HttpStatusCode.Forbidden, await member.StatusAsync("PUT", "/privacy", new { }));
        }
        var other = await Workspace.RegisterAsync(api);
        Assert.Equal(HttpStatusCode.NotFound, await other.StatusAsync("DELETE", $"/inquiries/{id}"));
        Assert.Equal(HttpStatusCode.OK, await w.StatusAsync("DELETE", $"/inquiries/{id}"));
        Assert.Equal(1, (await w.GetAsync("/inquiries")).GetProperty("total").GetInt32());
        Assert.Equal(0, (await w.GetAsync("/integrations/odoo")).GetProperty("waiting").GetInt32());
        Assert.DoesNotContain("Forget Me", (await w.GetAsync("/activity")).GetRawText());
    }

    [Fact]
    public async Task Old_inquiries_are_deleted_only_where_asked_and_only_when_old()
    {
        var (strict, keeps) = (await Workspace.RegisterAsync(api), await Workspace.RegisterAsync(api));
        var (a, b) = (await strict.CreateInventoryAsync(), await keeps.CreateInventoryAsync());
        (await strict.Http.PostAsJsonAsync($"/api/v1/public/projects/{a.Slug}/inquiries", new { submissionId = Guid.NewGuid(), type = "callback", fullName = "Recent", phone = "01012345678", language = "en" })).EnsureSuccessStatusCode();
        (await strict.SendAsync("PUT", "/privacy", new { keepInquiriesMonths = 6 })).EnsureSuccessStatusCode();
        await using var db = api.CreateDb();
        var old = await db.Inquiries.IgnoreQueryFilters().Where(i => i.Id == a.Inquiry || i.Id == b.Inquiry).ToListAsync();
        await db.Inquiries.IgnoreQueryFilters().Where(i => i.Id == a.Inquiry || i.Id == b.Inquiry).ExecuteUpdateAsync(s => s.SetProperty(i => i.CreatedAt, DateTime.UtcNow.AddMonths(-7)));
        db.CrmDeliveries.Add(new CrmDelivery(old.Single(i => i.Id == a.Inquiry).TenantId, a.Inquiry, DateTime.UtcNow));
        await db.SaveChangesAsync();

        await api.Factory.Services.GetRequiredService<Cleaner>().CleanAsync(default);
        var left = (await strict.GetAsync("/inquiries")).GetProperty("items");
        Assert.Equal("Recent", Assert.Single(left.EnumerateArray()).GetProperty("fullName").GetString());
        Assert.Equal(1, (await keeps.GetAsync("/inquiries")).GetProperty("total").GetInt32());
    }

    private static readonly Dictionary<string, string?> Safe = new()
    {
        ["ConnectionStrings:PropSelect"] = "Server=sql;User Id=propselect_app;Password=x", ["App:PublicUrl"] = "https://site.test", ["DataProtection:Path"] = "/keys",
        ["Email:Host"] = "smtp.test", ["Email:From"] = "hello@site.test", ["Accounts:RegistrationCode"] = "pilot-code-123",
    };

    [Theory]
    [InlineData("App:PublicUrl", "http://site.test")]
    [InlineData("App:PublicUrl", null)]
    [InlineData("DataProtection:Path", "")]
    [InlineData("Email:Host", null)]
    [InlineData("Email:Security", "None")]
    [InlineData("Crm:AllowPrivateAddresses", "true")]
    [InlineData("Accounts:RegistrationCode", "short")]
    [InlineData("ConnectionStrings:PropSelect", "Server=sql;User Id=SA;Password=x")]
    public void Unsafe_production_settings_stop_the_app(string name, string? value)
    {
        static IConfiguration Build(Dictionary<string, string?> values) => new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        Production.Demand(Build(Safe));
        var problem = Assert.Throws<InvalidOperationException>(() => Production.Demand(Build(new(Safe) { [name] = value })));
        Assert.Single(problem.Message.Split('\n').Skip(1));
    }

    [Fact]
    public async Task The_app_login_can_read_and_write_but_not_change_the_database()
    {
        var admin = new SqlConnectionStringBuilder(api.ConnectionString);
        var login = $"app]'{Guid.NewGuid():N}"[..20];
        var app = new SqlConnectionStringBuilder(api.ConnectionString) { UserID = login, Password = "Strong'Pass]word1", Pooling = false };
        var settings = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:Admin"] = admin.ConnectionString, ["ConnectionStrings:PropSelect"] = app.ConnectionString }).Build();
        await using var root = new SqlConnection(admin.ConnectionString);
        await root.OpenAsync();
        try
        {
            await Production.MigrateAsync(settings);
            await Production.MigrateAsync(settings); // Every deployment runs it again.
            await using var db = new SqlConnection(app.ConnectionString);
            await db.OpenAsync();
            await new SqlCommand("UPDATE Tenants SET Name = Name", db).ExecuteNonQueryAsync();
            foreach (var forbidden in new[] { "DROP TABLE AuditEntries", "CREATE TABLE X (Id int)", "ALTER ROLE db_owner ADD MEMBER public", $"BACKUP DATABASE [{admin.InitialCatalog}] TO DISK = 'x'" })
                await Assert.ThrowsAsync<SqlException>(() => new SqlCommand(forbidden, db).ExecuteNonQueryAsync());
        }
        finally
        {
            await new SqlCommand($"IF SUSER_ID(N'{login.Replace("'", "''")}') IS NOT NULL BEGIN DROP USER [{login.Replace("]", "]]")}]; DROP LOGIN [{login.Replace("]", "]]")}]; END", root).ExecuteNonQueryAsync();
        }
    }

    [Fact]
    public async Task Visitors_behind_the_proxy_are_counted_separately_and_cannot_invent_addresses()
    {
        async Task<HttpStatusCode> ReadAsync(HttpClient http, string from)
        {
            var request = new HttpRequestMessage(HttpMethod.Post, Account + "/login") { Content = JsonContent.Create(new { email = "a@b.test", password = "x" }) };
            request.Headers.Add("X-PropSelect", "1");
            request.Headers.Add("X-Forwarded-For", from);
            return (await http.SendAsync(request)).StatusCode;
        }
        WebApplicationFactory<Program> App(string peer) => api.CreateFactory(1000, 2, change: b =>
        {
            b.UseSetting("Proxy:Network", "172.31.0.0/24");
            b.ConfigureTestServices(s => s.AddSingleton<IStartupFilter>(new Peer(IPAddress.Parse(peer))));
        });
        await using (var app = App("172.31.0.5"))
        {
            var http = app.CreateClient();
            for (var i = 0; i < 2; i++) Assert.Equal(HttpStatusCode.BadRequest, await ReadAsync(http, "41.33.1.1"));
            Assert.Equal(HttpStatusCode.TooManyRequests, await ReadAsync(http, "41.33.1.1"));
            Assert.Equal(HttpStatusCode.TooManyRequests, await ReadAsync(http, "9.9.9.9, 41.33.1.1")); // Only the proxy's own entry counts.
            Assert.Equal(HttpStatusCode.BadRequest, await ReadAsync(http, "41.33.1.2"));
            for (var i = 0; i < 2; i++) Assert.Equal(HttpStatusCode.BadRequest, await ReadAsync(http, $"2a01:1:2:3::{i + 1}"));
            Assert.Equal(HttpStatusCode.TooManyRequests, await ReadAsync(http, "2a01:1:2:3:ffff::9"));
        }
        await using (var app = App("41.33.7.7")) // Reaches the app without the proxy.
        {
            var http = app.CreateClient();
            for (var i = 0; i < 2; i++) await ReadAsync(http, $"5.5.5.{i}");
            Assert.Equal(HttpStatusCode.TooManyRequests, await ReadAsync(http, "5.5.5.9"));
        }
    }

    private sealed class Peer(IPAddress address) : IStartupFilter
    {
        public Action<Microsoft.AspNetCore.Builder.IApplicationBuilder> Configure(Action<Microsoft.AspNetCore.Builder.IApplicationBuilder> next) => app =>
        {
            Microsoft.AspNetCore.Builder.UseExtensions.Use(app, (context, rest) => { context.Connection.RemoteIpAddress = address; return rest(context); });
            next(app);
        };
    }

    [Fact]
    public async Task Pages_carry_protective_headers_and_health_reveals_no_details()
    {
        var file = Path.GetTempFileName();
        await using var app = api.CreateFactory(1000, change: b => b.UseSetting("Backups:SuccessFile", file));
        var http = app.CreateClient();
        var r = await http.GetAsync("/health");
        Assert.Equal((HttpStatusCode.OK, "nosniff"), (r.StatusCode, r.Headers.GetValues("X-Content-Type-Options").Single()));
        Assert.Contains("frame-ancestors 'none'", r.Headers.GetValues("Content-Security-Policy").Single());
        Assert.Contains("no-store", (await http.GetAsync(Account)).Headers.CacheControl!.ToString());
        File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddHours(-27));
        r = await http.GetAsync("/health");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, r.StatusCode);
        Assert.Equal("""{"status":"Unhealthy","checks":{"database":"Healthy","odooSender":"Healthy","backup":"Unhealthy"}}""", await r.Content.ReadAsStringAsync());
        File.Delete(file);
    }
}
