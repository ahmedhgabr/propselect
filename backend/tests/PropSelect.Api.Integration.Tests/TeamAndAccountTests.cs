using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace PropSelect.Api.Integration.Tests;

[Collection(nameof(ApiCollection))]
public class TeamAndAccountTests(ApiFixture api)
{
    private const string Account = "/api/v1/account";

    private static async Task<string> ErrorAsync(HttpResponseMessage r, string field)
    {
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        return JsonDocument.Parse(await r.Content.ReadAsStringAsync()).RootElement.GetProperty("errors").GetProperty(field)[0].GetString()!;
    }

    private static async Task<Guid> MemberId(Workspace owner, string role) =>
        (await owner.GetAsync("/team")).GetProperty("members").EnumerateArray().First(m => m.GetProperty("role").GetString() == role).GetProperty("id").GetGuid();

    [Theory]
    //                          projects offers inquiries team
    [InlineData("administrator", true, true, true, true)]
    [InlineData("projectManager", true, true, false, false)]
    [InlineData("salesManager", false, true, true, false)]
    [InlineData("viewer", false, false, false, false)]
    public async Task Each_role_can_do_only_its_job(string role, bool projects, bool offers, bool inquiries, bool team)
    {
        var owner = await Workspace.RegisterAsync(api);
        var x = await owner.CreateInventoryAsync();
        var member = await owner.JoinAsync(api, role);
        var version = (await member.UnitAsync(x)).GetProperty("version").GetString();

        static HttpStatusCode Expect(bool allowed) => allowed ? HttpStatusCode.OK : HttpStatusCode.Forbidden;
        Assert.Equal(HttpStatusCode.OK, await member.StatusAsync("GET", "/projects"));
        Assert.Equal(Expect(projects), await member.StatusAsync("POST", $"/projects/{x.Project}/unit-types", Workspace.TypeBody));
        Assert.Equal(Expect(projects), await member.StatusAsync("POST", $"/projects/{x.Project}/unpublish"));
        Assert.Equal(Expect(offers), await member.StatusAsync("PUT", $"/units/{x.Unit}/offer", new { price = 5, status = "reserved", version }));
        Assert.Equal(Expect(inquiries), await member.StatusAsync("GET", "/inquiries"));
        Assert.Equal(Expect(inquiries), await member.StatusAsync("PUT", $"/inquiries/{x.Inquiry}/status", new { status = "contacted" }));
        Assert.Equal(Expect(team), await member.StatusAsync("GET", "/team"));
        Assert.Equal(Expect(team), await member.StatusAsync("GET", "/activity"));
        Assert.Equal(Expect(team), await member.StatusAsync("POST", "/team/invitations", new { email = Workspace.NewEmail(), role = "viewer" }));
    }

    [Fact]
    public async Task Administrators_have_no_power_over_owners()
    {
        var owner = await Workspace.RegisterAsync(api);
        var admin = await owner.JoinAsync(api, "administrator");
        var (ownerId, adminId) = (await MemberId(owner, "owner"), await MemberId(owner, "administrator"));
        Assert.Equal(HttpStatusCode.Forbidden, await admin.StatusAsync("PUT", $"/team/members/{adminId}/access", new { role = "owner" }));
        Assert.Equal(HttpStatusCode.Forbidden, await admin.StatusAsync("PUT", $"/team/members/{ownerId}/access", new { role = "viewer" }));
        Assert.Equal(HttpStatusCode.BadRequest, await admin.StatusAsync("PUT", $"/team/members/{adminId}/access", new { role = 0 })); // 0 is Owner's number
        Assert.Equal(HttpStatusCode.Forbidden, await admin.StatusAsync("DELETE", $"/team/members/{ownerId}"));
        Assert.Equal(HttpStatusCode.Forbidden, await admin.StatusAsync("POST", "/team/invitations", new { email = Workspace.NewEmail(), role = "owner" }));
    }

    [Fact]
    public async Task The_last_owner_cannot_leave_or_step_down()
    {
        var owner = await Workspace.RegisterAsync(api);
        var id = await MemberId(owner, "owner");
        Assert.Equal(HttpStatusCode.Conflict, await owner.StatusAsync("DELETE", $"/team/members/{id}"));
        Assert.Equal(HttpStatusCode.Conflict, await owner.StatusAsync("PUT", $"/team/members/{id}/access", new { role = "viewer" }));
    }

    [Fact]
    public async Task Removing_a_member_or_changing_a_role_takes_effect_at_once()
    {
        var owner = await Workspace.RegisterAsync(api);
        var member = await owner.JoinAsync(api, "salesManager");
        var id = await MemberId(owner, "salesManager");
        Assert.Equal(HttpStatusCode.OK, await member.StatusAsync("GET", "/inquiries"));
        Assert.Equal(HttpStatusCode.OK, await owner.StatusAsync("PUT", $"/team/members/{id}/access", new { role = "viewer" }));
        Assert.Equal(HttpStatusCode.Forbidden, await member.StatusAsync("GET", "/inquiries"));
        Assert.Equal(HttpStatusCode.OK, await owner.StatusAsync("DELETE", $"/team/members/{id}"));
        Assert.Equal(HttpStatusCode.NotFound, await member.StatusAsync("GET", "/projects"));
    }

    [Fact]
    public async Task An_invitation_works_once_and_its_secret_is_not_stored()
    {
        var owner = await Workspace.RegisterAsync(api);
        var token = await owner.InviteAsync(Workspace.NewEmail(), "viewer");
        await using var db = api.CreateDb();
        Assert.False(await db.Invitations.IgnoreQueryFilters().AnyAsync(i => i.TokenHash == token));

        var body = new { token, fullName = "New Person", password = Workspace.Password };
        var accepted = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Workspace.Browser(api).PostAsJsonAsync($"{Account}/invitation/accept", body)));
        Assert.Single(accepted, r => r.IsSuccessStatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Workspace.Browser(api).PostAsJsonAsync($"{Account}/invitation", new { token })).StatusCode);
        Assert.Equal(2, (await owner.GetAsync("/team")).GetProperty("members").GetArrayLength());
    }

    [Fact]
    public async Task Expired_revoked_and_replaced_invitations_do_not_work()
    {
        var owner = await Workspace.RegisterAsync(api);
        var http = Workspace.Browser(api);
        async Task<HttpStatusCode> Preview(string token) => (await http.PostAsJsonAsync($"{Account}/invitation", new { token })).StatusCode;

        var email = Workspace.NewEmail();
        var replaced = await owner.InviteAsync(email, "viewer");
        var current = await owner.InviteAsync(email, "viewer");
        Assert.Equal(HttpStatusCode.NotFound, await Preview(replaced));
        Assert.Equal(HttpStatusCode.OK, await Preview(current));

        await using var db = api.CreateDb();
        await db.Invitations.IgnoreQueryFilters().Where(i => i.Email == email).ExecuteUpdateAsync(s => s.SetProperty(i => i.ExpiresAt, DateTime.UtcNow.AddMinutes(-1)));
        Assert.Equal(HttpStatusCode.NotFound, await Preview(current));

        var revoked = await owner.InviteAsync(Workspace.NewEmail(), "viewer");
        var id = (await owner.GetAsync("/team")).GetProperty("invitations")[0].GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.OK, await owner.StatusAsync("DELETE", $"/team/invitations/{id}"));
        Assert.Equal(HttpStatusCode.NotFound, await Preview(revoked));
    }

    [Fact]
    public async Task An_existing_account_joins_only_with_its_own_password()
    {
        var a = await Workspace.RegisterAsync(api);
        var b = await Workspace.RegisterAsync(api);
        var email = (await b.Http.GetFromJsonAsync<JsonElement>(Account)).GetProperty("email").GetString()!;
        var token = await a.InviteAsync(email, "viewer");
        var http = Workspace.Browser(api);
        Assert.Equal("wrong", await ErrorAsync(await http.PostAsJsonAsync($"{Account}/invitation/accept", new { token, password = "not the password" }), "password"));
        (await http.PostAsJsonAsync($"{Account}/invitation/accept", new { token, password = Workspace.Password })).EnsureSuccessStatusCode();
        Assert.Equal(2, (await http.GetFromJsonAsync<JsonElement>(Account)).GetProperty("workspaces").GetArrayLength());
    }

    [Fact]
    public async Task Sign_in_hides_which_part_was_wrong_and_locks_after_five_failures()
    {
        var a = await Workspace.RegisterAsync(api);
        var email = (await a.Http.GetFromJsonAsync<JsonElement>(Account)).GetProperty("email").GetString()!;
        var http = Workspace.Browser(api);
        Task<HttpResponseMessage> Login(string who, string password) => http.PostAsJsonAsync($"{Account}/login", new { email = who, password });

        Assert.Equal("wrong", await ErrorAsync(await Login("nobody@example.test", "whatever 123"), "password"));
        for (var i = 0; i < 4; i++) Assert.Equal("wrong", await ErrorAsync(await Login(email, "whatever 123"), "password"));
        Assert.Equal("locked", await ErrorAsync(await Login(email, "whatever 123"), "password"));
        Assert.Equal("locked", await ErrorAsync(await Login(email, Workspace.Password), "password"));
    }

    [Fact]
    public async Task Sign_out_ends_access_and_sign_in_restores_it()
    {
        var a = await Workspace.RegisterAsync(api);
        var email = (await a.Http.GetFromJsonAsync<JsonElement>(Account)).GetProperty("email").GetString()!;
        (await a.Http.PostAsync($"{Account}/logout", null)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Unauthorized, await a.StatusAsync("GET", "/projects"));
        (await a.Http.PostAsJsonAsync($"{Account}/login", new { email = email.ToUpperInvariant(), password = Workspace.Password })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.OK, await a.StatusAsync("GET", "/projects"));
    }

    [Fact]
    public async Task Registration_reports_every_problem_and_leaves_nothing_behind()
    {
        var http = Workspace.Browser(api);
        await using var db = api.CreateDb();
        var tenants = await db.Tenants.CountAsync();
        var r = await http.PostAsJsonAsync($"{Account}/register", new { fullName = "", email = "nope", password = "short", workspaceName = "" });
        foreach (var (field, code) in new[] { ("fullName", "required"), ("email", "invalid"), ("password", "short"), ("workspaceName", "required") })
            Assert.Equal(code, await ErrorAsync(r, field));

        var a = await Workspace.RegisterAsync(api);
        var email = (await a.Http.GetFromJsonAsync<JsonElement>(Account)).GetProperty("email").GetString()!;
        Assert.Equal("taken", await ErrorAsync(await http.PostAsJsonAsync($"{Account}/register", new { fullName = "X", email, password = Workspace.Password, workspaceName = "شركة" }), "email"));
        Assert.Equal(tenants + 1, await db.Tenants.CountAsync());
    }

    [Fact]
    public async Task Account_requests_are_rate_limited()
    {
        await using var factory = api.CreateFactory(1000, accountRequestsPerMinute: 2);
        var http = factory.CreateClient();
        http.DefaultRequestHeaders.Add("X-PropSelect", "1");
        for (var i = 0; i < 2; i++) Assert.Equal(HttpStatusCode.BadRequest, (await http.PostAsJsonAsync($"{Account}/login", new { email = "a@b.c", password = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await http.PostAsJsonAsync($"{Account}/login", new { email = "a@b.c", password = "x" })).StatusCode);
    }
}
