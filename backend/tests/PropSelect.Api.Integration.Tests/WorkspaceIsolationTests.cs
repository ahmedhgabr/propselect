using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PropSelect.Application.Common;
using PropSelect.Domain.Identity;
using PropSelect.Domain.Inventory;

namespace PropSelect.Api.Integration.Tests;

[Collection(nameof(ApiCollection))]
public class WorkspaceIsolationTests(ApiFixture api)
{
    /// <summary>Read from the running app, so a new endpoint is covered without editing this test.</summary>
    private IEnumerable<(string Method, string Path)> AllWorkspaceRoutes(string slug) =>
        from e in api.Factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
        where e.RoutePattern.RawText!.StartsWith("/api/v1/workspaces/")
        from m in e.Metadata.GetRequiredMetadata<HttpMethodMetadata>().HttpMethods
        select (m, e.RoutePattern.RawText!.Replace("{workspace}", slug).Replace("{id:guid}", Guid.NewGuid().ToString()).Replace("{fileId:guid}", Guid.NewGuid().ToString()).Replace("{photoId:guid}", Guid.NewGuid().ToString()).Replace("{projectId:guid}", Guid.NewGuid().ToString()).Replace("{floor:int}", "1").Replace("{model}", "x").Replace("{field}", "x"));

    private static Task<HttpResponseMessage> Send(HttpClient http, string method, string path) =>
        http.SendAsync(new(new(method), path) { Content = path.EndsWith("/import/") || path.EndsWith("/import/preview") || path.EndsWith("/import/headings") && method == "POST" || path.EndsWith("/upload") || (path.EndsWith("/floor-plan") || path.EndsWith("/photos") || path.EndsWith("/photos/") || path.EndsWith("/logo")) && method == "POST" ? new MultipartFormDataContent { { new ByteArrayContent([1]), "file", "units.xlsx" } }
            : method is "POST" or "PUT" ? JsonContent.Create(new { }) : null });

    [Fact]
    public async Task Every_route_refuses_anonymous_visitors_and_outsiders()
    {
        var a = await Workspace.RegisterAsync(api);
        var outsider = await Workspace.RegisterAsync(api);
        var anonymous = Workspace.Browser(api);
        var routes = AllWorkspaceRoutes(a.Slug).ToList();
        Assert.True(routes.Count >= 25);
        Assert.DoesNotContain(routes, r => r.Path.Contains('{'));
        foreach (var (method, path) in routes)
        {
            Assert.True((await Send(anonymous, method, path)).StatusCode == HttpStatusCode.Unauthorized, $"anonymous {method} {path}");
            var status = (await Send(outsider.Http, method, path)).StatusCode;
            Assert.True(status == HttpStatusCode.NotFound, $"outsider {method} {path}: {status}");
        }
    }

    [Fact]
    public async Task Records_of_another_workspace_cannot_be_read_changed_or_deleted_by_id()
    {
        var a = await Workspace.RegisterAsync(api);
        var target = await a.CreateInventoryAsync();
        var b = await Workspace.RegisterAsync(api);
        var own = await b.CreateInventoryAsync();
        var before = (await a.GetAsync($"/buildings/{target.Building}")).GetRawText() + (await a.GetAsync($"/projects/{target.Project}")).GetRawText();

        foreach (var (method, path, body) in target.Requests(own.Type))
        {
            var status = await b.StatusAsync(method, path, body);
            Assert.True(status == HttpStatusCode.NotFound, $"{method} {path}: {status}");
        }

        Assert.Equal(before, (await a.GetAsync($"/buildings/{target.Building}")).GetRawText() + (await a.GetAsync($"/projects/{target.Project}")).GetRawText());
        Assert.Single((await b.GetAsync("/projects")).EnumerateArray());
        Assert.Equal(1, (await b.GetAsync("/inquiries")).GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task Another_workspaces_unit_type_cannot_be_used()
    {
        var a = await (await Workspace.RegisterAsync(api)).CreateInventoryAsync();
        var b = await Workspace.RegisterAsync(api);
        var own = await b.CreateInventoryAsync();
        Assert.Equal(HttpStatusCode.BadRequest, await b.StatusAsync("POST", $"/buildings/{own.Building}/units", Workspace.UnitBody(a.Type, "202")));
    }

    [Fact]
    public async Task Team_records_of_another_workspace_are_not_found()
    {
        var a = await Workspace.RegisterAsync(api);
        var b = await Workspace.RegisterAsync(api);
        await a.InviteAsync(Workspace.NewEmail(), "viewer");
        var team = await a.GetAsync("/team");
        var member = team.GetProperty("members")[0].GetProperty("id").GetGuid();
        var invitation = team.GetProperty("invitations")[0].GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.NotFound, await b.StatusAsync("PUT", $"/team/members/{member}/access", new { role = "viewer" }));
        Assert.Equal(HttpStatusCode.NotFound, await b.StatusAsync("DELETE", $"/team/members/{member}"));
        Assert.Equal(HttpStatusCode.NotFound, await b.StatusAsync("DELETE", $"/team/invitations/{invitation}"));
    }

    [Fact]
    public async Task A_tenant_id_in_the_body_is_ignored()
    {
        var a = await Workspace.RegisterAsync(api);
        var b = await Workspace.RegisterAsync(api);
        await using var db = api.CreateDb();
        var tenantA = await db.Tenants.Where(t => t.Slug == a.Slug).Select(t => t.Id).SingleAsync();
        await b.CreateAsync("/projects", new { code = "X", slug = $"x-{Guid.NewGuid():N}"[..20], nameEn = "X", nameAr = "س", locationEn = "X", locationAr = "س", currency = "EGP", showPrices = true, tenantId = tenantA });
        Assert.Empty((await a.GetAsync("/projects")).EnumerateArray());
        Assert.Single((await b.GetAsync("/projects")).EnumerateArray());
    }

    [Fact]
    public async Task Without_a_workspace_the_database_context_returns_nothing()
    {
        await (await Workspace.RegisterAsync(api)).CreateInventoryAsync();
        await using var db = api.CreateDb();
        Assert.False(await db.Units.AnyAsync());
        Assert.False(await db.Inquiries.AnyAsync());
        Assert.False(await db.Memberships.AnyAsync());
        Assert.False(await db.MasterplanShapes.AnyAsync());
    }

    [Fact]
    public async Task Saving_a_record_of_another_workspace_is_refused()
    {
        TestData other;
        await using (var setup = api.CreateDb()) other = await TestData.CreateAsync(setup);
        var tenant = new TenantContext();
        tenant.Enter(new Membership(Guid.NewGuid(), Guid.NewGuid(), MemberRole.Owner, DateTime.UtcNow));
        await using var db = api.CreateDb(tenant);
        db.Add(new UnitType(other.Tenant.Id, other.Project.Id, TestData.Text, null));
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task Changes_need_the_header_that_other_sites_cannot_send()
    {
        var a = await Workspace.RegisterAsync(api);
        a.Http.DefaultRequestHeaders.Remove("X-PropSelect");
        Assert.Equal(HttpStatusCode.BadRequest, await a.StatusAsync("POST", "/projects", Workspace.ProjectBody("x")));
        Assert.Equal(HttpStatusCode.OK, await a.StatusAsync("GET", "/projects"));
    }

    [Fact]
    public async Task A_suspended_workspace_is_closed_to_its_own_members()
    {
        var a = await Workspace.RegisterAsync(api);
        await using var db = api.CreateDb();
        await db.Tenants.Where(t => t.Slug == a.Slug).ExecuteUpdateAsync(s => s.SetProperty(t => t.IsActive, false));
        Assert.Equal(HttpStatusCode.NotFound, await a.StatusAsync("GET", "/projects"));
        Assert.Empty((await a.Http.GetFromJsonAsync<JsonElement>("/api/v1/account")).GetProperty("workspaces").EnumerateArray());
    }
}
