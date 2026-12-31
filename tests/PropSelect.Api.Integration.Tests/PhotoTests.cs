using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SkiaSharp;

namespace PropSelect.Api.Integration.Tests;

[Collection(nameof(ApiCollection))]
public class PhotoTests(ApiFixture api)
{
    /// <summary>Random noise is the hardest picture to make small.</summary>
    internal static byte[] Picture(int width, int height, bool noise = false, SKEncodedImageFormat format = SKEncodedImageFormat.Jpeg, SKColor? color = null)
    {
        using var bitmap = new SKBitmap(width, height, SKColorType.Rgba8888, SKAlphaType.Premul);
        bitmap.Erase(color ?? SKColors.SteelBlue);
        if (noise)
        {
            var bytes = new byte[bitmap.ByteCount];
            new Random(1).NextBytes(bytes);
            for (var i = 3; i < bytes.Length; i += 4) bytes[i] = 255;
            System.Runtime.InteropServices.Marshal.Copy(bytes, 0, bitmap.GetPixels(), bytes.Length);
        }
        using var data = bitmap.Encode(format, 95);
        return data.ToArray();
    }

    /// <summary>Puts a camera's hidden data into a JPEG.</summary>
    private static byte[] WithHiddenData(byte[] jpeg, string text)
    {
        var data = Encoding.ASCII.GetBytes("Exif\0\0" + text);
        return [.. jpeg[..2], 0xFF, 0xE1, (byte)((data.Length + 2) >> 8), (byte)(data.Length + 2), .. data, .. jpeg[2..]];
    }

    private static Task<HttpResponseMessage> AddAsync(Workspace w, Guid project, byte[] file) =>
        w.Http.PostAsync($"{w.Root}/projects/{project}/photos", new MultipartFormDataContent { { new ByteArrayContent(file), "file", "photo.jpg" } });

    private static async Task<List<JsonElement>> PhotosAsync(Workspace w, Guid project) =>
        [.. (await w.GetAsync($"/projects/{project}")).GetProperty("photos").EnumerateArray()];

    private async Task<JsonElement> PublicAsync(string slug) => await Workspace.Browser(api).GetFromJsonAsync<JsonElement>($"/api/v1/public/projects/{slug}");

    private async Task<(Workspace W, Inventory X)> NewAsync()
    {
        var w = await Workspace.RegisterAsync(api);
        return (w, await w.CreateInventoryAsync());
    }

    [Fact]
    public async Task Buyers_get_small_and_large_photos_without_hidden_data()
    {
        var (w, x) = await NewAsync();
        (await AddAsync(w, x.Project, WithHiddenData(Picture(3000, 2000, noise: true), "SECRET-LOCATION"))).EnsureSuccessStatusCode();
        var photo = (await PublicAsync(x.Slug)).GetProperty("photos")[0];
        Assert.Equal(1200, photo.GetProperty("width").GetInt32());
        Assert.Equal(800, photo.GetProperty("height").GetInt32());

        var buyer = Workspace.Browser(api);
        string smallUrl = photo.GetProperty("smallUrl").GetString()!, largeUrl = photo.GetProperty("largeUrl").GetString()!;
        var small = await buyer.GetAsync(smallUrl);
        Assert.Equal("image/jpeg", small.Content.Headers.ContentType!.MediaType);
        var bytes = await small.Content.ReadAsByteArrayAsync();
        Assert.DoesNotContain("SECRET", Encoding.Latin1.GetString(bytes));
        var large = await buyer.GetAsync(largeUrl);
        Assert.Equal("image/webp", large.Content.Headers.ContentType!.MediaType);
        using var decoded = SKBitmap.Decode(await large.Content.ReadAsByteArrayAsync());
        Assert.Equal((2400, 1600), (decoded.Width, decoded.Height));

        (await w.SendAsync("POST", $"/projects/{x.Project}/unpublish")).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.NotFound, (await buyer.GetAsync(smallUrl)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await buyer.GetAsync(largeUrl)).StatusCode);
    }

    [Fact]
    public async Task Photos_can_be_reordered_and_deleted_and_leave_no_files_behind()
    {
        var (w, x) = await NewAsync();
        foreach (var width in new[] { 300, 400, 500 }) (await AddAsync(w, x.Project, Picture(width, 300))).EnsureSuccessStatusCode();
        var ids = (await PhotosAsync(w, x.Project)).ConvertAll(p => p.GetProperty("id").GetGuid());
        var order = $"/projects/{x.Project}/photos/order";

        (await w.SendAsync("PUT", order, new { ids = new[] { ids[2], ids[0], ids[1] } })).EnsureSuccessStatusCode();
        Assert.Equal([500, 300, 400], (await PublicAsync(x.Slug)).GetProperty("photos").EnumerateArray().Select(p => p.GetProperty("width").GetInt32()));
        foreach (var wrong in new object?[] { null, new[] { ids[0] }, new[] { ids[0], ids[0], ids[1] }, new[] { ids[0], ids[1], Guid.NewGuid() } })
            Assert.Equal(HttpStatusCode.Conflict, await w.StatusAsync("PUT", order, new { ids = wrong }));

        foreach (var id in ids.Take(2)) (await w.SendAsync("DELETE", $"/projects/{x.Project}/photos/{id}")).EnsureSuccessStatusCode();
        Assert.Equal(ids[2], Assert.Single(await PhotosAsync(w, x.Project)).GetProperty("id").GetGuid());
        await using var db = api.CreateDb();
        var tenant = (await db.Tenants.SingleAsync(t => t.Slug == w.Slug)).Id;
        Assert.Equal(2, await db.PlanFiles.IgnoreQueryFilters().CountAsync(f => f.TenantId == tenant));
    }

    [Fact]
    public async Task A_project_holds_twelve_photos_and_other_files_are_refused()
    {
        var (w, x) = await NewAsync();
        foreach (var (file, code) in new[] { ("<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 9 9\"/>"u8.ToArray(), "notImage"), ("%PDF-1.7"u8.ToArray(), "notImage"), (Picture(1200, 100), "tooNarrow") })
        {
            var r = await AddAsync(w, x.Project, file);
            Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
            Assert.Equal(code, (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors").GetProperty("file")[0].GetString());
        }
        for (var i = 0; i < 12; i++) (await AddAsync(w, x.Project, Picture(60, 40))).EnsureSuccessStatusCode();
        var refused = await AddAsync(w, x.Project, Picture(60, 40));
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Contains("tooManyPhotos", await refused.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Other_roles_and_workspaces_cannot_change_photos()
    {
        var (w, x) = await NewAsync();
        (await AddAsync(w, x.Project, Picture(300, 200))).EnsureSuccessStatusCode();
        var photo = Assert.Single(await PhotosAsync(w, x.Project));
        Guid id = photo.GetProperty("id").GetGuid(), file = photo.GetProperty("smallFileId").GetGuid();
        var sales = await w.JoinAsync(api, "salesManager");
        var (other, own) = await NewAsync();
        Assert.Equal(HttpStatusCode.OK, await sales.StatusAsync("GET", $"/projects/{x.Project}/photos/{file}"));
        Assert.Equal(HttpStatusCode.NotFound, await other.StatusAsync("GET", $"/projects/{x.Project}/photos/{file}"));
        Assert.Equal(HttpStatusCode.NotFound, await other.StatusAsync("GET", $"/projects/{own.Project}/photos/{file}"));
        Assert.Equal(HttpStatusCode.NotFound, (await Workspace.Browser(api).GetAsync($"/api/v1/public/projects/{own.Slug}/photos/{file}")).StatusCode);
        foreach (var (who, expected) in new[] { (sales, HttpStatusCode.Forbidden), (other, HttpStatusCode.NotFound) })
        {
            Assert.Equal(expected, (await AddAsync(who, x.Project, Picture(300, 200))).StatusCode);
            Assert.Equal(expected, await who.StatusAsync("DELETE", $"/projects/{x.Project}/photos/{id}"));
            Assert.Equal(expected, await who.StatusAsync("PUT", $"/projects/{x.Project}/photos/order", new { ids = new[] { id } }));
        }
    }

    [Fact]
    public async Task A_description_is_shown_in_both_languages_or_not_at_all()
    {
        var (w, x) = await NewAsync();
        async Task<HttpResponseMessage> SetAsync(string? en, string? ar) => await w.SendAsync("PUT", $"/projects/{x.Project}", new
        {
            code = "P1", slug = x.Slug, nameEn = "Project", nameAr = "مشروع", locationEn = "Cairo", locationAr = "القاهرة", currency = "EGP", showPrices = true,
            descriptionEn = en, descriptionAr = ar, version = (await w.GetAsync($"/projects/{x.Project}")).GetProperty("version").GetString(),
        });
        Assert.Equal(JsonValueKind.Null, (await PublicAsync(x.Slug)).GetProperty("description").ValueKind);
        (await SetAsync(" Homes by the park.\nTwo schools nearby. ", "بيوت بجوار الحديقة.")).EnsureSuccessStatusCode();
        Assert.Equal("Homes by the park.\nTwo schools nearby.", (await PublicAsync(x.Slug)).GetProperty("description").GetProperty("en").GetString());

        foreach (var (en, ar, field, code) in new[] { ("Only English", " ", "descriptionAr", "required"), (null, "عربي", "descriptionEn", "required"), (new string('x', 1001), "عربي", "descriptionEn", "tooLong") })
        {
            var r = await SetAsync(en, ar);
            Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
            Assert.Equal(code, (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors").GetProperty(field)[0].GetString());
        }
        (await SetAsync("", null)).EnsureSuccessStatusCode();
        Assert.Equal(JsonValueKind.Null, (await PublicAsync(x.Slug)).GetProperty("description").ValueKind);
    }
}
