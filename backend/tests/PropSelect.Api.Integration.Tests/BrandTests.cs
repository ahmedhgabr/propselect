using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using SkiaSharp;

namespace PropSelect.Api.Integration.Tests;

[Collection(nameof(ApiCollection))]
public class BrandTests(ApiFixture api)
{
    private static Task<HttpResponseMessage> UploadAsync(Workspace w, byte[] file) =>
        w.Http.PostAsync($"{w.Root}/brand/logo", new MultipartFormDataContent { { new ByteArrayContent(file), "file", "logo.png" } });

    private async Task<(string? Logo, string? Color)> SeenAsync(string slug)
    {
        var d = (await Workspace.Browser(api).GetFromJsonAsync<JsonElement>($"/api/v1/public/projects/{slug}")).GetProperty("developer");
        return (d.GetProperty("logoUrl").GetString(), d.GetProperty("color").GetString());
    }

    [Fact]
    public async Task Buyers_see_the_current_logo_and_colour()
    {
        var w = await Workspace.RegisterAsync(api);
        var x = await w.CreateInventoryAsync();
        Assert.Equal((null, null), await SeenAsync(x.Slug));

        (await w.SendAsync("PUT", "/brand", new { color = "#0B5FA5" })).EnsureSuccessStatusCode();
        (await UploadAsync(w, PhotoTests.Picture(1600, 200, format: SKEncodedImageFormat.Png, color: SKColors.Transparent))).EnsureSuccessStatusCode();
        var (first, color) = await SeenAsync(x.Slug);
        Assert.Equal("#0b5fa5", color);
        var buyer = Workspace.Browser(api);
        using (var logo = SKBitmap.Decode(await buyer.GetByteArrayAsync(first)))
        {
            Assert.Equal((800, 100), (logo.Width, logo.Height));
            Assert.Equal(0, logo.GetPixel(5, 5).Alpha); // Still transparent.
        }

        (await UploadAsync(w, "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 80 20\"><script>1</script><rect width=\"9\" height=\"9\"/></svg>"u8.ToArray())).EnsureSuccessStatusCode();
        var second = (await SeenAsync(x.Slug)).Logo!;
        Assert.DoesNotContain("script", await buyer.GetStringAsync(second));
        Assert.Equal(HttpStatusCode.NotFound, (await buyer.GetAsync(first)).StatusCode);

        (await w.SendAsync("DELETE", "/brand/logo")).EnsureSuccessStatusCode();
        (await w.SendAsync("PUT", "/brand", new { color = (string?)null })).EnsureSuccessStatusCode();
        Assert.Equal((null, null), await SeenAsync(x.Slug));
        Assert.Equal(HttpStatusCode.NotFound, (await buyer.GetAsync(second)).StatusCode);
    }

    [Fact]
    public async Task Only_plain_colours_are_accepted_because_they_become_styles()
    {
        var w = await Workspace.RegisterAsync(api);
        foreach (var color in new[] { "", "red", "#fff", "#12345g", "#123456;x", "#123456\n", "url(x)" })
            Assert.Equal(HttpStatusCode.BadRequest, await w.StatusAsync("PUT", "/brand", new { color }));
    }

    [Fact]
    public async Task Branding_belongs_to_owners_and_administrators_of_one_workspace()
    {
        var w = await Workspace.RegisterAsync(api);
        var x = await w.CreateInventoryAsync();
        var admin = await w.JoinAsync(api, "administrator");
        var logo = PhotoTests.Picture(80, 40);
        (await UploadAsync(admin, logo)).EnsureSuccessStatusCode();
        var file = (await w.GetAsync("/brand")).GetProperty("logoFileId").GetGuid();

        var manager = await w.JoinAsync(api, "projectManager");
        Assert.Equal(HttpStatusCode.Forbidden, await manager.StatusAsync("PUT", "/brand", new { color = "#123456" }));
        Assert.Equal(HttpStatusCode.Forbidden, (await UploadAsync(manager, logo)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, await manager.StatusAsync("DELETE", "/brand/logo"));

        var other = await Workspace.RegisterAsync(api);
        var own = await other.CreateInventoryAsync();
        Assert.Equal(HttpStatusCode.NotFound, await other.StatusAsync("GET", $"/brand/logo/{file}"));
        Assert.Equal(HttpStatusCode.NotFound, (await Workspace.Browser(api).GetAsync($"/api/v1/public/projects/{own.Slug}/logo/{file}")).StatusCode);
        Assert.Null((await SeenAsync(own.Slug)).Logo);
        Assert.NotNull((await SeenAsync(x.Slug)).Logo);
    }
}
