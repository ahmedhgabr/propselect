using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using PropSelect.Application.Projects;
using PropSelect.Infrastructure.Operations;

namespace PropSelect.Api.Integration.Tests;

[Collection(nameof(ApiCollection))]
public sealed class WebsiteTests : IDisposable
{
    private readonly ApiFixture _api;
    private readonly string _folder = Directory.CreateTempSubdirectory("propselect-web").FullName;
    private readonly WebApplicationFactory<Program> _site;
    private static readonly HashSet<string> LeadsHere = [];

    /// <summary>The real lookups, with answers from here in place of the internet's.</summary>
    private sealed class Addresses(IConfiguration c, IMemoryCache m, IServiceScopeFactory s) : IWebAddresses
    {
        private readonly WebAddresses _real = new(c, m, s);
        public string SiteHost => _real.SiteHost;
        public Task<bool> LeadsHereAsync(string host, CancellationToken ct) => Task.FromResult(LeadsHere.Contains(host));
        public Task<string?> ProjectAtAsync(string host, CancellationToken ct) => _real.ProjectAtAsync(host, ct);
        public void Forget(string host) => _real.Forget(host);
    }

    public WebsiteTests(ApiFixture api)
    {
        _api = api;
        File.WriteAllText(Path.Combine(_folder, "index.html"), "<html><head><title>UnitScene</title></head><body>app</body></html>");
        _site = api.CreateFactory(1000, change: b => b.UseWebRoot(_folder).UseSetting("App:PublicUrl", "https://homes.example")
            .ConfigureTestServices(s => s.AddSingleton<IWebAddresses, Addresses>()));
    }

    public void Dispose()
    {
        _site.Dispose();
        Directory.Delete(_folder, true);
    }

    private HttpClient At(string host) => _site.CreateClient(new() { AllowAutoRedirect = false, BaseAddress = new($"https://{host}") });
    private static async Task<string> FramesAsync(HttpClient http, string path) => (await http.GetAsync(path)).Headers.GetValues("Content-Security-Policy").Single().Split("frame-ancestors ")[1];
    private static async Task<HttpStatusCode> SaveAsync(Workspace w, Inventory x, string[] sites, string? domain) =>
        await w.StatusAsync("PUT", $"/projects/{x.Project}/website", new { allowedSites = sites, domain, version = (await w.GetAsync($"/projects/{x.Project}/website")).GetProperty("version").GetString() });

    [Fact]
    public async Task Only_the_chosen_websites_can_show_the_project_inside_their_pages()
    {
        var w = await Workspace.RegisterAsync(_api);
        var x = await w.CreateInventoryAsync();
        var http = At("homes.example");
        Assert.Equal("'none'", await FramesAsync(http, $"/p/{x.Slug}"));

        foreach (var wrong in new[] { "http://company.example", "https://company.example; script-src *", "company", "https://user@company.example", "*.example.com", "https://1.2.3.4" })
            Assert.Equal(HttpStatusCode.BadRequest, await SaveAsync(w, x, [wrong], null));
        Assert.Equal(HttpStatusCode.OK, await SaveAsync(w, x, ["Company.example/homes", "https://www.company.example", "company.example"], null));
        Assert.Equal("https://company.example https://www.company.example", await FramesAsync(http, $"/p/{x.Slug}"));
        Assert.Equal("https://company.example https://www.company.example", await FramesAsync(http, $"/p/{x.Slug}/B1/101"));

        // Nothing else can be framed: not the team's pages, and not another project.
        Assert.Equal("'none'", await FramesAsync(http, "/login"));
        Assert.Equal("'none'", await FramesAsync(http, $"/p/{(await (await Workspace.RegisterAsync(_api)).CreateInventoryAsync()).Slug}"));
        Assert.Equal(HttpStatusCode.Forbidden, await (await w.JoinAsync(_api, "salesManager")).StatusAsync("GET", $"/projects/{x.Project}/website"));
    }

    [Fact]
    public async Task An_own_address_works_once_it_leads_here_and_shows_only_that_project()
    {
        var w = await Workspace.RegisterAsync(_api, _site);
        var x = await w.CreateInventoryAsync();
        var other = await Workspace.RegisterAsync(_api, _site);
        var y = await other.CreateInventoryAsync();
        var domain = $"homes-{Guid.NewGuid():N}.example.com";
        Assert.Equal(HttpStatusCode.BadRequest, await SaveAsync(w, x, [], "homes.example"));
        Assert.Equal(HttpStatusCode.BadRequest, await SaveAsync(w, x, [], "a.homes.example"));
        Assert.Equal(HttpStatusCode.OK, await SaveAsync(w, x, [], domain));
        Assert.Equal(HttpStatusCode.OK, await SaveAsync(other, y, [], domain)); // Naming an address proves nothing.

        var own = At(domain);
        Assert.Equal(HttpStatusCode.Conflict, await w.StatusAsync("POST", $"/projects/{x.Project}/website/check"));
        Assert.Equal(HttpStatusCode.NotFound, (await At("homes.example").GetAsync($"/own-address?domain={domain}")).StatusCode);
        LeadsHere.Add(domain);
        Assert.Equal(HttpStatusCode.OK, await w.StatusAsync("POST", $"/projects/{x.Project}/website/check"));
        Assert.Equal(HttpStatusCode.BadRequest, await other.StatusAsync("POST", $"/projects/{y.Project}/website/check")); // Taken.
        Assert.Equal(HttpStatusCode.OK, (await At("homes.example").GetAsync($"/own-address?domain={domain}")).StatusCode);

        Assert.Equal($"/p/{x.Slug}?via=abc", (await own.GetAsync("/?via=abc")).Headers.Location!.OriginalString);
        Assert.Contains($"content=\"https://{domain}/p/{x.Slug}\"", await own.GetStringAsync($"/p/{x.Slug}"));
        Assert.Equal(HttpStatusCode.OK, (await own.GetAsync($"/api/v1/public/projects/{x.Slug}")).StatusCode);
        // No sign-in there, no workspace, and no other developer's project.
        Assert.Equal($"/p/{x.Slug}", (await own.GetAsync("/login")).Headers.Location!.OriginalString);
        Assert.Equal($"/p/{x.Slug}", (await own.GetAsync($"/p/{y.Slug}")).Headers.Location!.OriginalString);
        Assert.Equal(HttpStatusCode.NotFound, (await own.GetAsync($"/api/v1/public/projects/{y.Slug}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await own.PostAsJsonAsync("/api/v1/account/login", new { email = "a@b.c", password = "x" })).StatusCode);
        Assert.Equal(domain, (await w.GetAsync($"/projects/{x.Project}")).GetProperty("domain").GetString());

        Assert.Equal(HttpStatusCode.OK, await SaveAsync(w, x, [], null));
        Assert.Equal(HttpStatusCode.NotFound, (await At("homes.example").GetAsync($"/own-address?domain={domain}")).StatusCode);
    }

    [Fact]
    public async Task A_private_link_shows_an_unpublished_project_until_it_is_replaced_or_closed()
    {
        var w = await Workspace.RegisterAsync(_api);
        var x = await w.CreateInventoryAsync();
        var neighbour = await Workspace.RegisterAsync(_api);
        var y = await neighbour.CreateInventoryAsync();
        (await w.SendAsync("POST", $"/projects/{x.Project}/unpublish")).EnsureSuccessStatusCode();
        (await neighbour.SendAsync("POST", $"/projects/{y.Project}/unpublish")).EnsureSuccessStatusCode();
        async Task<string> KeyAsync() => (await w.GetAsync($"/projects/{x.Project}/website")).GetProperty("previewKey").GetString()!;
        var http = Workspace.Browser(_api);
        async Task<HttpStatusCode> SeeAsync(string path) => (await http.GetAsync($"/api/v1/public/projects/{path}")).StatusCode;

        (await w.SendAsync("POST", $"/projects/{x.Project}/preview-link")).EnsureSuccessStatusCode();
        var key = await KeyAsync();
        foreach (var path in new[] { "", "/units", "/buildings/B1", "/buildings/B1/units/101", "/progress" })
        {
            Assert.Equal(HttpStatusCode.OK, await SeeAsync($"{x.Slug}{path}?preview={key}"));
            foreach (var wrong in new[] { "", "?preview=", "?preview=no" }) Assert.Equal(HttpStatusCode.NotFound, await SeeAsync(x.Slug + path + wrong));
            Assert.Equal(HttpStatusCode.NotFound, await SeeAsync($"{y.Slug}{path}?preview={key}"));
        }
        // A preview takes no requests.
        Assert.Equal(HttpStatusCode.NotFound, (await http.PostAsJsonAsync($"/api/v1/public/projects/{x.Slug}/inquiries?preview={key}", new { submissionId = Guid.NewGuid(), type = "callback", fullName = "A", phone = "01012345678", language = "en" })).StatusCode);

        (await w.SendAsync("POST", $"/projects/{x.Project}/preview-link")).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.NotFound, await SeeAsync($"{x.Slug}?preview={key}"));
        Assert.Equal(HttpStatusCode.OK, await SeeAsync($"{x.Slug}?preview={await KeyAsync()}"));
        Assert.DoesNotContain(await KeyAsync(), (await w.GetAsync("/activity")).GetRawText());
        (await w.SendAsync("DELETE", $"/projects/{x.Project}/preview-link")).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.NotFound, await SeeAsync($"{x.Slug}?preview={key}"));
    }
}
