using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SkiaSharp;

namespace PropSelect.Api.Integration.Tests;

[Collection(nameof(ApiCollection))]
public class MasterplanTests(ApiFixture api)
{
    private const string Head = "<svg xmlns=\"http://www.w3.org/2000/svg\" xmlns:xlink=\"http://www.w3.org/1999/xlink\" viewBox=\"0 0 200 100\">";
    private static byte[] Svg(string body, string head = Head) => Encoding.UTF8.GetBytes(head + body + "</svg>");
    private static readonly byte[] Simple = Svg("<rect id=\"b1\" x=\"20\" y=\"20\" width=\"40\" height=\"30\" fill=\"#ccc\"/>");

    private static byte[] Picture(int width, int height, SKEncodedImageFormat format = SKEncodedImageFormat.Png)
    {
        using var surface = SKSurface.Create(new SKImageInfo(width, height));
        surface.Canvas.Clear(SKColors.Blue);
        surface.Canvas.DrawRect(0, 0, width / 2f, height / 2f, new SKPaint { Color = SKColors.Red }); // Red marks the top left.
        using var image = surface.Snapshot();
        return image.Encode(format, 95).ToArray();
    }

    private static uint Crc32(ReadOnlySpan<byte> data)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var b in data)
        {
            crc ^= b;
            for (var i = 0; i < 8; i++) crc = (crc & 1) == 1 ? crc >> 1 ^ 0xEDB88320 : crc >> 1;
        }
        return ~crc;
    }

    private static object[] Square(double x = 0.1, double size = 0.2) => [new { x, y = 0.1 }, new { x = x + size, y = 0.1 }, new { x = x + size, y = 0.4 }, new { x, y = 0.4 }];

    private static string Url(Inventory x, string rest = "") => $"/projects/{x.Project}/masterplan{rest}";

    private static Task<HttpResponseMessage> UploadAsync(Workspace w, Inventory x, byte[] file, string? rowVersion = null)
    {
        var form = new MultipartFormDataContent { { new ByteArrayContent(file), "file", "plan.png" } }; // The name is always wrong for SVG: it must not matter.
        if (rowVersion is not null) form.Add(new StringContent(rowVersion), "rowVersion");
        return w.Http.PostAsync(w.Root + Url(x, "/upload"), form);
    }

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage r)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.IsSuccessStatusCode, text);
        return JsonDocument.Parse(text).RootElement;
    }

    private static async Task<string?> CodeAsync(HttpResponseMessage r) => (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString();

    private static async Task<JsonElement> DraftAsync(Workspace w, Inventory x) => (await w.GetAsync(Url(x))).GetProperty("draft");
    private static string Version(JsonElement plan) => plan.GetProperty("rowVersion").GetString()!;

    private static Task<HttpResponseMessage> SaveAsync(Workspace w, Inventory x, string rowVersion, params (Guid Building, object[] Points)[] shapes) =>
        w.SendAsync("PUT", Url(x, "/draft"), new { rowVersion, shapes = shapes.Select(s => new { buildingId = s.Building, points = s.Points }) });

    private static async Task PublishAsync(Workspace w, Inventory x) =>
        (await w.SendAsync("POST", Url(x, "/draft/publish"), new { rowVersion = Version(await DraftAsync(w, x)) })).EnsureSuccessStatusCode();

    private async Task<(Workspace W, Inventory X)> NewAsync()
    {
        var w = await Workspace.RegisterAsync(api);
        return (w, await w.CreateInventoryAsync());
    }

    /// <summary>Uploads, then returns the stored drawing and whether anything was left out.</summary>
    private static async Task<(string Text, HttpResponseMessage Response, bool LeftOut)> CleanAsync(Workspace w, Inventory x, byte[] file)
    {
        var draft = await DraftAsync(w, x);
        var uploaded = await JsonAsync(await UploadAsync(w, x, file, draft.ValueKind == JsonValueKind.Null ? null : Version(draft)));
        var response = await w.Http.GetAsync(w.Root + Url(x, $"/files/{(await DraftAsync(w, x)).GetProperty("fileId").GetGuid()}"));
        return (await response.Content.ReadAsStringAsync(), response, uploaded.GetProperty("partsLeftOut").GetBoolean());
    }

    private async Task<JsonElement> PublicPlanAsync(Inventory x) =>
        (await Workspace.Browser(api).GetFromJsonAsync<JsonElement>($"/api/v1/public/projects/{x.Slug}")).GetProperty("masterplan");

    [Fact]
    public async Task Buyers_see_a_plan_only_after_it_is_published()
    {
        var (w, x) = await NewAsync();
        var buyer = Workspace.Browser(api);
        await JsonAsync(await UploadAsync(w, x, Simple));
        var draft = await DraftAsync(w, x);
        Assert.Equal((1600, 800, true), (draft.GetProperty("width").GetInt32(), draft.GetProperty("height").GetInt32(), draft.GetProperty("isSvg").GetBoolean()));
        var fileUrl = $"/api/v1/public/projects/{x.Slug}/masterplan/{draft.GetProperty("fileId").GetGuid()}";
        Assert.Equal(JsonValueKind.Null, (await PublicPlanAsync(x)).ValueKind);
        Assert.Equal(HttpStatusCode.NotFound, (await buyer.GetAsync(fileUrl)).StatusCode);

        var empty = await w.SendAsync("POST", Url(x, "/draft/publish"), new { rowVersion = Version(draft) });
        Assert.Equal((HttpStatusCode.Conflict, "noShapes"), (empty.StatusCode, await CodeAsync(empty)));

        await JsonAsync(await SaveAsync(w, x, Version(draft), (x.Building, Square())));
        Assert.Equal(JsonValueKind.Null, (await PublicPlanAsync(x)).ValueKind);
        // The private preview shows the draft already, and its picture needs the key as well.
        (await w.SendAsync("POST", $"/projects/{x.Project}/preview-link")).EnsureSuccessStatusCode();
        var key = (await w.GetAsync($"/projects/{x.Project}/website")).GetProperty("previewKey").GetString();
        var inPreview = (await buyer.GetFromJsonAsync<JsonElement>($"/api/v1/public/projects/{x.Slug}?preview={key}")).GetProperty("masterplan");
        Assert.Equal($"{fileUrl}?preview={key}", inPreview.GetProperty("imageUrl").GetString());
        Assert.Equal(HttpStatusCode.OK, (await buyer.GetAsync($"{fileUrl}?preview={key}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await buyer.GetAsync(fileUrl)).StatusCode);
        await PublishAsync(w, x);
        var plan = await PublicPlanAsync(x);
        Assert.Equal(fileUrl, plan.GetProperty("imageUrl").GetString());
        Assert.Equal("B1", Assert.Single(plan.GetProperty("shapes").EnumerateArray()).GetProperty("buildingCode").GetString());
        var file = await buyer.GetAsync(fileUrl);
        Assert.Equal("image/svg+xml", file.Content.Headers.ContentType!.MediaType);
        Assert.EndsWith("; sandbox", file.Headers.GetValues("Content-Security-Policy").Single());
        Assert.Equal("nosniff", file.Headers.GetValues("X-Content-Type-Options").Single());

        (await w.SendAsync("POST", $"/projects/{x.Project}/unpublish")).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.NotFound, (await buyer.GetAsync(fileUrl)).StatusCode);
        var entry = (await w.GetAsync("/activity")).GetProperty("items").EnumerateArray().First(e => e.GetProperty("entityType").GetString() == "Masterplan");
        Assert.Contains("PublishedAt", entry.GetProperty("changes").GetString());
    }

    [Fact]
    public async Task Editing_a_published_plan_leaves_it_alone_and_an_earlier_version_can_return()
    {
        var (w, x) = await NewAsync();
        await JsonAsync(await UploadAsync(w, x, Simple));
        await JsonAsync(await SaveAsync(w, x, Version(await DraftAsync(w, x)), (x.Building, Square())));
        await PublishAsync(w, x);
        var first = await PublicPlanAsync(x);

        (await w.SendAsync("POST", Url(x, "/draft"), new { version = 1 })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, await w.StatusAsync("POST", Url(x, "/draft"), new { version = 1 }));
        await JsonAsync(await SaveAsync(w, x, Version(await DraftAsync(w, x)), (x.Building, Square(0.5))));
        Assert.Equal(first.GetRawText(), (await PublicPlanAsync(x)).GetRawText());
        await PublishAsync(w, x);
        Assert.Equal(0.5, (await PublicPlanAsync(x)).GetProperty("shapes")[0].GetProperty("points")[0].GetProperty("x").GetDouble());

        var view = await w.GetAsync(Url(x));
        Assert.Equal((2, 1), (view.GetProperty("published").GetProperty("version").GetInt32(), view.GetProperty("earlier")[0].GetProperty("version").GetInt32()));
        (await w.SendAsync("POST", Url(x, "/draft"), new { version = 1 })).EnsureSuccessStatusCode();
        await PublishAsync(w, x);
        Assert.Equal(first.GetRawText(), (await PublicPlanAsync(x)).GetRawText()); // Same drawing, same shapes.
    }

    [Fact]
    public async Task A_new_drawing_keeps_the_shapes_only_when_the_proportions_match()
    {
        var (w, x) = await NewAsync();
        await JsonAsync(await UploadAsync(w, x, Simple));
        await JsonAsync(await SaveAsync(w, x, Version(await DraftAsync(w, x)), (x.Building, Square())));
        var oldFile = (await DraftAsync(w, x)).GetProperty("fileId").GetGuid();
        var same = await JsonAsync(await UploadAsync(w, x, Picture(600, 300), Version(await DraftAsync(w, x))));
        Assert.False(same.GetProperty("shapesRemoved").GetBoolean());
        Assert.Equal(1, (await DraftAsync(w, x)).GetProperty("shapes").GetArrayLength());
        Assert.Equal(HttpStatusCode.NotFound, await w.StatusAsync("GET", Url(x, $"/files/{oldFile}")));

        var other = await JsonAsync(await UploadAsync(w, x, Picture(300, 300), Version(await DraftAsync(w, x))));
        Assert.True(other.GetProperty("shapesRemoved").GetBoolean());
        Assert.Equal(0, (await DraftAsync(w, x)).GetProperty("shapes").GetArrayLength());

        (await w.SendAsync("POST", Url(x, "/draft/discard"), new { rowVersion = Version(await DraftAsync(w, x)) })).EnsureSuccessStatusCode();
        Assert.Equal(JsonValueKind.Null, (await DraftAsync(w, x)).ValueKind);
        await using var db = api.CreateDb();
        var tenant = await db.Tenants.Where(t => t.Slug == w.Slug).Select(t => t.Id).SingleAsync();
        Assert.False(await db.PlanFiles.IgnoreQueryFilters().AnyAsync(f => f.TenantId == tenant));
    }

    [Fact]
    public async Task Two_editors_cannot_overwrite_each_other()
    {
        var (w, x) = await NewAsync();
        await JsonAsync(await UploadAsync(w, x, Simple));
        var stale = Version(await DraftAsync(w, x));
        var saved = await JsonAsync(await SaveAsync(w, x, stale, (x.Building, Square())));
        var second = await SaveAsync(w, x, stale, (x.Building, Square(0.3)));
        Assert.Equal((HttpStatusCode.Conflict, "changed"), (second.StatusCode, await CodeAsync(second)));
        Assert.Equal(HttpStatusCode.Conflict, await w.StatusAsync("POST", Url(x, "/draft/publish"), new { rowVersion = stale }));
        Assert.Equal(HttpStatusCode.Conflict, await w.StatusAsync("POST", Url(x, "/draft/discard"), new { rowVersion = stale }));
        Assert.Equal(HttpStatusCode.Conflict, (await UploadAsync(w, x, Simple, stale)).StatusCode);
        // The version returned by a save is the one to use next, so saves can follow each other.
        await JsonAsync(await SaveAsync(w, x, Version(saved), (x.Building, Square(0.3))));
    }

    [Fact]
    public async Task Shapes_must_be_valid_and_belong_to_this_project()
    {
        var (w, x) = await NewAsync();
        await JsonAsync(await UploadAsync(w, x, Simple));
        var version = Version(await DraftAsync(w, x));
        var otherProject = await w.CreateAsync("/projects", new { code = "P2", slug = $"p-{Guid.NewGuid():N}"[..20], nameEn = "P", nameAr = "م", locationEn = "C", locationAr = "ق", currency = "EGP", showPrices = true });
        var elsewhere = await w.CreateAsync($"/projects/{otherProject}/buildings", Workspace.BuildingBody());
        async Task Refused(params (Guid, object[])[] shapes) => Assert.Equal(HttpStatusCode.BadRequest, (await SaveAsync(w, x, version, shapes)).StatusCode);
        await Refused((elsewhere, Square()));
        await Refused((x.Building, Square()), (x.Building, Square(0.5)));
        await Refused((x.Building, Square(0.9)));
        await Refused((x.Building, Square()[..2]));
        await Refused((x.Building, null!));
        Assert.Equal(HttpStatusCode.BadRequest, await w.StatusAsync("PUT", Url(x, "/draft"), new { rowVersion = version }));
        await JsonAsync(await SaveAsync(w, x, version));
    }

    [Fact]
    public async Task Roles_and_other_workspaces_are_kept_out()
    {
        var (w, x) = await NewAsync();
        await JsonAsync(await UploadAsync(w, x, Simple));
        var draft = await DraftAsync(w, x);
        var file = Url(x, $"/files/{draft.GetProperty("fileId").GetGuid()}");
        var sales = await w.JoinAsync(api, "salesManager");
        Assert.Equal(HttpStatusCode.OK, await sales.StatusAsync("GET", file));
        var (other, own) = await NewAsync();
        foreach (var (who, expected) in new[] { (sales, HttpStatusCode.Forbidden), (other, HttpStatusCode.NotFound) })
        {
            Assert.Equal(expected, (await UploadAsync(who, x, Simple, Version(draft))).StatusCode);
            Assert.Equal(expected, (await SaveAsync(who, x, Version(draft), (x.Building, Square()))).StatusCode);
            Assert.Equal(expected, await who.StatusAsync("POST", Url(x, "/draft"), new { version = 1 }));
            foreach (var action in new[] { "publish", "discard" })
                Assert.Equal(expected, await who.StatusAsync("POST", Url(x, $"/draft/{action}"), new { rowVersion = Version(draft) }));
        }
        Assert.Equal(HttpStatusCode.NotFound, await other.StatusAsync("GET", Url(x)));
        Assert.Equal(HttpStatusCode.NotFound, await other.StatusAsync("GET", file));
        Assert.Equal(HttpStatusCode.NotFound, await other.StatusAsync("GET", Url(own, $"/files/{draft.GetProperty("fileId").GetGuid()}")));
    }

    [Fact]
    public async Task A_building_without_units_can_be_deleted_from_a_plan()
    {
        var (w, x) = await NewAsync();
        var empty = await w.CreateAsync($"/projects/{x.Project}/buildings", Workspace.BuildingBody("B2"));
        await JsonAsync(await UploadAsync(w, x, Simple));
        await JsonAsync(await SaveAsync(w, x, Version(await DraftAsync(w, x)), (x.Building, Square()), (empty, Square(0.5))));
        await PublishAsync(w, x);
        Assert.Equal(HttpStatusCode.OK, await w.StatusAsync("DELETE", $"/buildings/{empty}"));
        Assert.Single((await PublicPlanAsync(x)).GetProperty("shapes").EnumerateArray());
    }

    [Fact]
    public async Task Dangerous_parts_of_an_svg_are_removed()
    {
        var (w, x) = await NewAsync();
        var (text, response, leftOut) = await CleanAsync(w, x, Svg("""
            <script>alert(1)</script><script xlink:href="https://evil.test/a.js"/>
            <rect onclick="alert(2)" onload="x()" width="5" height="5" fill="red" STYLE="fill:url(https://evil.test/b)"/>
            <rect class="keep" style="fill:url('https://evil.test/c');stroke:blue;background:url(//evil.test/d);stroke-width:2" width="5" height="5"/>
            <rect fill="url(https://evil.test/e)" width="5" height="5"/>
            <rect style="fill:u\72l(https://evil.test/f)" width="5" height="5"/>
            <rect style="fill:image-set('https://evil.test/g' 1x)" width="5" height="5"/>
            <style>@import url(https://evil.test/h); @font-face{font-family:x;src:url(https://evil.test/i)} .ok{fill:#123456} .bad{fill:url(https://evil.test/j)}</style>
            <image href="https://evil.test/k.png" width="5" height="5"/><image href="data:image/svg+xml;base64,AAAA" width="5" height="5"/>
            <use xlink:href="https://evil.test/l.svg#a"/><a xlink:href="javascript:alert(3)"><circle r="1"/></a>
            <foreignObject><body xmlns="http://www.w3.org/1999/xhtml"><iframe src="https://evil.test/m"></iframe></body></foreignObject>
            <animate attributeName="href" values="javascript:alert(4)"/><set attributeName="onclick" to="alert(5)"/>
            <h:script xmlns:h="http://www.w3.org/1999/xhtml">alert(6)</h:script>
            """));
        Assert.True(leftOut);
        foreach (var banned in new[] { "evil", "script", "alert", "onclick", "onload", "import", "iframe", "animate", "image-set", "data:", "\\", "<a" })
            Assert.DoesNotContain(banned, text, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("stroke:blue;stroke-width:2", text);
        Assert.Contains(".ok{fill:#123456}", text);
        Assert.Equal("image/svg+xml", response.Content.Headers.ContentType!.MediaType);
        Assert.StartsWith("default-src 'none'", response.Headers.GetValues("Content-Security-Policy").Single());
    }

    [Fact]
    public async Task A_typical_exported_svg_keeps_its_look()
    {
        var (w, x) = await NewAsync();
        var pixel = Convert.ToBase64String(Picture(2, 2));
        var (text, _, leftOut) = await CleanAsync(w, x, Encoding.UTF8.GetBytes($$"""
            <?xml version="1.0" encoding="utf-8"?>
            <!-- Generator: Adobe Illustrator -->
            <!DOCTYPE svg PUBLIC "-//W3C//DTD SVG 1.1//EN" "http://www.w3.org/Graphics/SVG/1.1/DTD/svg11.dtd">
            <svg version="1.1" id="Layer_1" xmlns="http://www.w3.org/2000/svg" xmlns:xlink="http://www.w3.org/1999/xlink" x="0px" y="0px" width="842pt" height="595pt" xml:space="preserve">
            <title>Plan</title><style type="text/css">.st0{fill:#FFFFFF;stroke:#000;enable-background:new;} .st0, #b2 > path{clip-path:url(#clip);}</style>
            <defs><clipPath id="clip"><rect width="842" height="595"/></clipPath><linearGradient id="g"><stop offset="0" stop-color="#fff"/></linearGradient><g id="tree"><circle r="4"/></g></defs>
            <image width="842" height="595" xlink:href="data:image/png;base64,{{pixel}}"/>
            <g id="b2" transform="translate(10 20)"><path class="st0" d="M0 0H50V40Z" fill="url(#g)"/></g><use xlink:href="#tree" x="5" y="5"/><text x="1" y="2">مبنى A1</text>
            </svg>
            """));
        Assert.False(leftOut);
        foreach (var kept in new[] { ".st0{fill:#FFFFFF;stroke:#000}", ".st0, #b2 > path{clip-path:url(#clip)}", "transform=\"translate(10 20)\"", "href=\"#tree\"", "fill=\"url(#g)\"", "مبنى A1", $"href=\"data:image/png;base64,{pixel}\"", "viewBox=\"0 0 1122" })
            Assert.Contains(kept, text.Replace("&gt;", ">"));
        Assert.Equal((1600, 1131), ((await DraftAsync(w, x)).GetProperty("width").GetInt32(), (await DraftAsync(w, x)).GetProperty("height").GetInt32()));
    }

    [Fact]
    public async Task Unusable_files_are_refused_with_a_reason()
    {
        var (w, x) = await NewAsync();
        async Task Refused(string code, byte[] file)
        {
            var r = await UploadAsync(w, x, file);
            Assert.True(r.StatusCode == HttpStatusCode.BadRequest, $"{code}: {r.StatusCode}");
            Assert.Equal(code, (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors").GetProperty("file")[0].GetString());
        }
        await Refused("pdf", "%PDF-1.7 ..."u8.ToArray());
        await Refused("notImage", "hello"u8.ToArray());
        await Refused("notImage", []);
        await Refused("notImage", "<html><body/></html>"u8.ToArray());
        await Refused("notImage", "GIF89a\u0001\0\u0001\0\0\0\0;"u8.ToArray());
        var png = Picture(400, 300);
        await Refused("notImage", png[..(png.Length / 2)]);
        await Refused("tooNarrow", Picture(1000, 100));
        await Refused("svgNoSize", Svg("<rect/>", "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"100%\" height=\"100%\">"));
        await Refused("svgUnreadable", Svg("<g><rect></g>"));
        await Refused("svgUnreadable", Simple[..^8]);
        // The entity is never expanded and the local file is never read.
        await Refused("svgUnreadable", Encoding.UTF8.GetBytes("<!DOCTYPE svg [<!ENTITY a SYSTEM \"file:///etc/passwd\">]>" + Head + "<text>&a;</text></svg>"));
        await Refused("svgTooComplex", Svg(string.Concat(Enumerable.Repeat("<g>", 200)) + string.Concat(Enumerable.Repeat("</g>", 200))));
        await Refused("svgTooComplex", Svg(string.Concat(Enumerable.Repeat("<g/>", 60_001))));
        // Ten copies of ten copies, eight levels deep: a few lines that would draw 100 million shapes.
        var copies = string.Concat(Enumerable.Range(1, 8).Select(i => $"<g id=\"l{i}\">" + string.Concat(Enumerable.Repeat($"<use href=\"#l{i - 1}\"/>", 10)) + "</g>"));
        await Refused("svgTooComplex", Svg($"<defs><rect id=\"l0\"/>{copies}</defs><use href=\"#l8\"/>"));

        // A picture that claims to be 40,000 pixels wide is refused before it is decoded.
        var huge = Picture(10, 10);
        BitConverter.GetBytes(IPAddress.HostToNetworkOrder(40_000)).CopyTo(huge, 16);
        BitConverter.GetBytes(IPAddress.HostToNetworkOrder(40_000)).CopyTo(huge, 20);
        BitConverter.GetBytes(IPAddress.HostToNetworkOrder((int)Crc32(huge.AsSpan(12, 17)))).CopyTo(huge, 29);
        await Refused("tooManyPixels", huge);
        Assert.Contains((await UploadAsync(w, x, new byte[20_050_000])).StatusCode, new[] { HttpStatusCode.BadRequest, HttpStatusCode.RequestEntityTooLarge });
        Assert.Equal(JsonValueKind.Null, (await DraftAsync(w, x)).ValueKind);
    }

    [Fact]
    public async Task Pictures_are_reduced_turned_upright_and_stripped_of_hidden_data()
    {
        var (w, x) = await NewAsync();
        // A JPEG stored sideways, with a camera note to turn it a quarter to the right, and a comment and trailing data.
        var jpeg = Picture(5000, 2500, SKEncodedImageFormat.Jpeg);
        byte[] exif = [0xFF, 0xE1, 0, 34, .. "Exif\0\0"u8, .. "MM\0*"u8, 0, 0, 0, 8, 0, 1, 0x01, 0x12, 0, 3, 0, 0, 0, 1, 0, 6, 0, 0, 0, 0, 0, 0];
        byte[] note = [0xFF, 0xFE, 0, 12, .. "SECRETNOTE"u8];
        byte[] file = [.. jpeg[..2], .. exif, .. note, .. jpeg[2..], .. "<script>TRAILER</script>"u8];
        await JsonAsync(await UploadAsync(w, x, file));
        var draft = await DraftAsync(w, x);
        Assert.Equal((800, 1600, false), (draft.GetProperty("width").GetInt32(), draft.GetProperty("height").GetInt32(), draft.GetProperty("isSvg").GetBoolean()));
        var stored = await w.Http.GetByteArrayAsync(w.Root + Url(x, $"/files/{draft.GetProperty("fileId").GetGuid()}"));
        var raw = Encoding.Latin1.GetString(stored);
        Assert.DoesNotContain("SECRETNOTE", raw);
        Assert.DoesNotContain("TRAILER", raw);
        Assert.DoesNotContain("Exif", raw);
        using var bitmap = SKBitmap.Decode(stored);
        Assert.Equal((2000, 4000), (bitmap.Width, bitmap.Height));
        var (corner, left) = (bitmap.GetPixel(1900, 100), bitmap.GetPixel(100, 100)); // The red corner has moved to the top right.
        Assert.True(corner.Red > 200 && corner.Blue < 60, corner.ToString());
        Assert.True(left.Blue > 200 && left.Red < 60, left.ToString());
    }

    [Fact]
    public async Task Projects_show_a_small_picture_of_the_published_plan_to_their_own_team()
    {
        var (w, x) = await NewAsync();
        async Task<JsonElement[]> PlansAsync() => [(await w.GetAsync("/projects"))[0].GetProperty("plan"), (await w.GetAsync($"/projects/{x.Project}")).GetProperty("plan")];
        Assert.All(await PlansAsync(), p => Assert.Equal(JsonValueKind.Null, p.ValueKind));

        await JsonAsync(await UploadAsync(w, x, Picture(2000, 1000)));
        var first = (await DraftAsync(w, x)).GetProperty("fileId").GetGuid();
        Assert.All(await PlansAsync(), p => Assert.Equal(first, p.GetProperty("fileId").GetGuid()));
        using var small = SKBitmap.Decode(await w.Http.GetByteArrayAsync(w.Root + Url(x, $"/files/{first}/small")));
        Assert.Equal((900, 450), (small.Width, small.Height));

        // A draft doesn't replace the plan that buyers see.
        var building = x.Building;
        await JsonAsync(await SaveAsync(w, x, Version(await DraftAsync(w, x)), (building, Square())));
        await PublishAsync(w, x);
        await JsonAsync(await UploadAsync(w, x, Simple));
        Assert.All(await PlansAsync(), p => Assert.Equal(first, p.GetProperty("fileId").GetGuid()));
        var drawing = (await DraftAsync(w, x)).GetProperty("fileId").GetGuid();
        Assert.Equal("image/svg+xml", (await w.Http.GetAsync(w.Root + Url(x, $"/files/{drawing}/small"))).Content.Headers.ContentType!.MediaType);

        var (other, y) = await NewAsync();
        Assert.Equal(HttpStatusCode.NotFound, await other.StatusAsync("GET", Url(x, $"/files/{first}/small")));
        Assert.Equal(HttpStatusCode.NotFound, await other.StatusAsync("GET", Url(y, $"/files/{first}/small")));
        Assert.Equal(HttpStatusCode.Unauthorized, (await Workspace.Browser(api).GetAsync(w.Root + Url(x, $"/files/{first}/small"))).StatusCode);
    }
}
