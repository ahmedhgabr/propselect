using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Hosting;

namespace PropSelect.Api.Integration.Tests;

[Collection(nameof(ApiCollection))]
public sealed class PreviewTests : IDisposable
{
    private readonly ApiFixture _api;
    private readonly string _folder = Directory.CreateTempSubdirectory("propselect-web").FullName;
    private readonly WebApplicationFactory<Program> _site;

    /// <summary>Like production, where the API also serves the built web app.</summary>
    public PreviewTests(ApiFixture api)
    {
        _api = api;
        File.WriteAllText(Path.Combine(_folder, "index.html"), "<html><head><title>UnitScene</title></head><body>app</body></html>");
        _site = api.CreateFactory(1000, change: b => b.UseWebRoot(_folder).UseSetting("App:PublicUrl", "https://homes.example"));
    }

    public void Dispose()
    {
        _site.Dispose();
        Directory.Delete(_folder, true);
    }

    private async Task<string> OpenAsync(string path, string? language = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, path);
        if (language is not null) request.Headers.Add("Accept-Language", language);
        var response = await _site.CreateClient().SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType!.MediaType);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("app</body>", html);
        return html;
    }

    private static string? Tag(string html, string name)
    {
        var start = $"=\"{name}\" content=\"";
        var i = html.IndexOf(start, StringComparison.Ordinal);
        return i < 0 ? null : WebUtility.HtmlDecode(html[(i + start.Length)..html.IndexOf('"', i + start.Length)]);
    }

    private static async Task DescribeAsync(Workspace w, Inventory x, string nameEn, string en, string ar) =>
        (await w.SendAsync("PUT", $"/projects/{x.Project}", new
        {
            code = "P1", slug = x.Slug, nameEn, nameAr = "مشروع", locationEn = "Cairo", locationAr = "القاهرة", currency = "EGP", showPrices = true,
            descriptionEn = en, descriptionAr = ar, version = (await w.GetAsync($"/projects/{x.Project}")).GetProperty("version").GetString(),
        })).EnsureSuccessStatusCode();

    [Fact]
    public async Task Shared_links_describe_the_project_building_and_unit()
    {
        var w = await Workspace.RegisterAsync(_api);
        var x = await w.CreateInventoryAsync();
        var plain = await OpenAsync($"/p/{x.Slug}?lang=en");
        Assert.Equal("Cairo", Tag(plain, "og:description"));
        Assert.Null(Tag(plain, "og:image"));
        Assert.Equal("summary", Tag(plain, "twitter:card"));

        await DescribeAsync(w, x, "Project", "Homes by\nthe park. " + new string('a', 150) + " " + new string('b', 150), "بيوت بجوار الحديقة.");
        (await w.Http.PostAsync($"{w.Root}/projects/{x.Project}/photos", new MultipartFormDataContent { { new ByteArrayContent(PhotoTests.Picture(1500, 1000)), "file", "a.jpg" }, { new StringContent("{\"kind\":\"render\"}"), "details" } })).EnsureSuccessStatusCode();

        var english = await OpenAsync($"/p/{x.Slug}?lang=en");
        Assert.Contains("<title>Project</title>", english);
        Assert.Equal("Homes by the park. " + new string('a', 150) + "…", Tag(english, "og:description"));
        Assert.Equal("Test Homes", Tag(english, "og:site_name"));
        Assert.Equal($"https://homes.example/p/{x.Slug}?lang=en", Tag(english, "og:url"));
        Assert.Equal("1200", Tag(english, "og:image:width"));
        var image = new Uri(Tag(english, "og:image")!);
        Assert.Equal("homes.example", image.Host);
        var picture = await _site.CreateClient().GetAsync(image.PathAndQuery);
        Assert.Equal("image/jpeg", picture.Content.Headers.ContentType!.MediaType);

        // Without a wish it is Arabic; a browser's language counts.
        var arabic = await OpenAsync($"/p/{x.Slug}");
        Assert.Equal("مشروع", Tag(arabic, "og:title"));
        Assert.Equal($"https://homes.example/p/{x.Slug}", Tag(arabic, "og:url"));
        Assert.Equal("Project", Tag(await OpenAsync($"/p/{x.Slug}", "fr, ar;q=0.5, en-US;q=0.8"), "og:title"));

        Assert.Equal("Building · Project", Tag(await OpenAsync($"/p/{x.Slug}/B1?lang=en"), "og:title"));
        var unit = await OpenAsync($"/p/{x.Slug}/B1/101?lang=en");
        Assert.Equal("Unit 101 · Building · Project", Tag(unit, "og:title"));
        Assert.Equal("Flat · 100 m² · Bedrooms: 2 · Bathrooms: 1 · Cairo", Tag(unit, "og:description"));
        Assert.DoesNotContain("1000000", unit);
    }

    [Fact]
    public async Task Text_cannot_break_out_of_the_page()
    {
        var w = await Workspace.RegisterAsync(_api);
        var x = await w.CreateInventoryAsync();
        const string attack = "\"><script>alert(1)</script>";
        await DescribeAsync(w, x, "</title>" + attack, attack, "'" + attack);
        var html = await OpenAsync($"/p/{x.Slug}?lang=en");
        Assert.DoesNotContain("<script", html);
        Assert.Equal(attack, Tag(html, "og:description"));
        Assert.DoesNotContain("evil", await OpenAsync($"/p/{x.Slug}?lang=evil"));
    }

    [Fact]
    public async Task Pages_that_are_not_public_say_nothing()
    {
        var w = await Workspace.RegisterAsync(_api);
        var x = await w.CreateInventoryAsync();
        await w.CreateAsync($"/buildings/{x.Building}/units", Workspace.UnitBody(x.Type, "102", status: "notForSale"));
        foreach (var path in new[] { "/p/nothing-here", $"/p/{x.Slug}/X9", $"/p/{x.Slug}/B1/999", $"/p/{x.Slug}/B1/102", "/login" })
            Assert.Null(Tag(await OpenAsync(path), "og:title"));
        (await w.SendAsync("POST", $"/projects/{x.Project}/unpublish")).EnsureSuccessStatusCode();
        Assert.Null(Tag(await OpenAsync($"/p/{x.Slug}"), "og:title"));

        var head = await _site.CreateClient().SendAsync(new(HttpMethod.Head, $"/p/{x.Slug}"));
        Assert.Equal(HttpStatusCode.OK, head.StatusCode);
    }
}
