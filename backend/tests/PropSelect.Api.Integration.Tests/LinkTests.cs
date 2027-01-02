using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace PropSelect.Api.Integration.Tests;

[Collection(nameof(ApiCollection))]
public sealed class LinkTests(ApiFixture api)
{
    private static async Task<JsonElement> LinkAsync(Workspace w, Inventory x) => (await w.GetAsync($"/projects/{x.Project}/links")).EnumerateArray().Single();
    private static async Task<string?> WhatsAppAsync(Workspace w, Inventory x, string via) => (await w.Http.GetFromJsonAsync<JsonElement>($"/api/v1/public/projects/{x.Slug}?via={via}")).GetProperty("whatsApp").GetString();
    private static async Task AskAsync(Workspace w, Inventory x, string? via) => Assert.Equal(HttpStatusCode.Accepted,
        (await w.Http.PostAsJsonAsync($"/api/v1/public/projects/{x.Slug}/inquiries", new { submissionId = Guid.NewGuid(), type = "callback", fullName = "Mona", phone = "01012345678", language = "ar", via })).StatusCode);
    private static async Task<string?> SourceAsync(Workspace w) => (await w.GetAsync("/inquiries")).GetProperty("items")[0].GetProperty("source").GetString();

    [Fact]
    public async Task A_link_names_its_requests_and_can_have_its_own_number()
    {
        var w = await Workspace.RegisterAsync(api);
        var x = await w.CreateInventoryAsync();
        var version = (await w.GetAsync($"/projects/{x.Project}")).GetProperty("version").GetString();
        (await w.SendAsync("PUT", $"/projects/{x.Project}", Workspace.ProjectBody(x.Slug, version, whatsApp: "01000000001"))).EnsureSuccessStatusCode();
        var id = await w.CreateAsync($"/projects/{x.Project}/links", new { name = "Secret campaign", whatsApp = "01000000002" });
        var code = (await LinkAsync(w, x)).GetProperty("code").GetString()!;

        Assert.Equal(("+201000000002", "+201000000001"), (await WhatsAppAsync(w, x, code), await WhatsAppAsync(w, x, "nobody")));
        Assert.DoesNotContain("Secret", await w.Http.GetStringAsync($"/api/v1/public/projects/{x.Slug}?via={code}"));
        await AskAsync(w, x, code);
        Assert.Equal("Secret campaign", await SourceAsync(w));
        await AskAsync(w, x, "nobody");
        Assert.Null(await SourceAsync(w));
        foreach (var pressed in new[] { code, "nobody" })
            Assert.Equal(HttpStatusCode.NoContent, (await w.Http.PostAsync($"/api/v1/public/projects/{x.Slug}/links/{pressed}/whatsapp", null)).StatusCode);
        var link = await LinkAsync(w, x);
        Assert.Equal((1, 1), (link.GetProperty("requests").GetInt32(), link.GetProperty("presses").GetInt32()));

        // Its requests keep their source, so it can only be switched off. The address still works, as the developer's own.
        Assert.Equal(HttpStatusCode.Conflict, await w.StatusAsync("DELETE", $"/links/{id}"));
        Assert.Equal(HttpStatusCode.OK, await w.StatusAsync("PUT", $"/links/{id}", new { name = "Secret campaign", whatsApp = "01000000002", isActive = false }));
        Assert.Equal("+201000000001", await WhatsAppAsync(w, x, code));
        await AskAsync(w, x, code);
        Assert.Null(await SourceAsync(w));
    }

    [Fact]
    public async Task Links_belong_to_one_project_of_one_workspace()
    {
        var w = await Workspace.RegisterAsync(api);
        var (x, other) = (await w.CreateInventoryAsync(), await (await Workspace.RegisterAsync(api)).CreateInventoryAsync());
        var id = await w.CreateAsync($"/projects/{x.Project}/links", new { name = "Ad", whatsApp = "01000000002" });
        var code = (await LinkAsync(w, x)).GetProperty("code").GetString()!;
        Assert.Null(await WhatsAppAsync(w, other, code));

        var stranger = await Workspace.RegisterAsync(api);
        Assert.Equal(HttpStatusCode.NotFound, await stranger.StatusAsync("PUT", $"/links/{id}", new { name = "Mine" }));
        Assert.Equal(HttpStatusCode.NotFound, await stranger.StatusAsync("DELETE", $"/links/{id}"));
        Assert.Equal(HttpStatusCode.Forbidden, await (await w.JoinAsync(api, "viewer")).StatusAsync("GET", $"/projects/{x.Project}/links"));
        Assert.Equal(HttpStatusCode.BadRequest, await w.StatusAsync("POST", $"/projects/{x.Project}/links", new { name = "", whatsApp = "12" }));
        Assert.Equal(HttpStatusCode.OK, await w.StatusAsync("DELETE", $"/links/{id}"));
    }
}
