using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Unicode;
using PropSelect.Api.Endpoints;
using PropSelect.Application.Projects;
using PropSelect.Domain.Common;

namespace PropSelect.Api;

/// <summary>
/// Adds a title, a description and a picture to the buyer pages for apps such as WhatsApp and Facebook, which show them
/// when someone shares a link. Those apps don't run the web app, so the text has to be in the page itself.
/// </summary>
internal static class PagePreviews
{
    private const string Title = "<title>UnitScene</title>";
    private const int MaxDescription = 200;
    private static readonly HtmlEncoder Html = HtmlEncoder.Create(UnicodeRanges.All);

    public static void MapPagePreviews(this WebApplication app, string indexFile)
    {
        var page = File.ReadAllText(indexFile);
        // Never taken from the request, whose Host header anyone can forge.
        var site = (app.Configuration["App:PublicUrl"] ?? "http://localhost:5173").TrimEnd('/');
        app.MapMethods("/p/{slug}/{building?}/{unit?}", ["GET", "HEAD"], async (string slug, string? building, string? unit, HttpContext http, IPublicProjectQueries queries, ILogger<Program> log, CancellationToken ct) =>
        {
            http.Response.Headers.CacheControl = "no-cache";
            http.Response.Headers.Vary = "Accept-Language";
            var html = page;
            try
            {
                http.Response.AllowFraming(await queries.GetAllowedSitesAsync(slug, ct));
                if (await queries.GetPreviewAsync(slug, building, unit, ct) is { } preview) html = page.Replace(Title, Tags(preview, http.Request, http.SiteOf(site)));
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                // The page still opens, and tells the visitor itself when something is wrong.
                log.LogError(e, "Could not prepare a link preview.");
            }
            return Results.Content(html, "text/html", Encoding.UTF8);
        }).RequireRateLimiting(PublicProjectEndpoints.ReadRateLimit).ExcludeFromDescription();
    }

    private static string Tags(PagePreview p, HttpRequest request, string site)
    {
        var asked = request.Query["lang"].ToString() is "ar" or "en" ? request.Query["lang"].ToString() : null;
        var arabic = (asked ?? Preferred(request)) == "ar";
        string In(LocalizedText text) => arabic ? text.Ar : text.En;

        // A home without floors is a villa, which buyers know by its building's name.
        var parts = new List<string>();
        if (p.Unit is { Floor: not null } u) parts.Add($"{(arabic ? "وحدة" : "Unit")} {u.Number}");
        if (p.Building is { } b)
        {
            parts.Add(In(b.Name));
            if (b.Zone is { } zone) parts.Add(In(zone));
        }
        parts.Add(In(p.Name));
        var title = string.Join(" · ", parts);

        // Price and availability are left out: apps keep a preview for weeks, and it would go out of date.
        var description = p.Unit is { } unit
            ? string.Join(" · ", In(unit.Type), $"{unit.Area.ToString("0.##", CultureInfo.InvariantCulture)} {(arabic ? "م²" : "m²")}",
                $"{(arabic ? "غرف النوم" : "Bedrooms")}: {unit.Bedrooms}", $"{(arabic ? "الحمامات" : "Bathrooms")}: {unit.Bathrooms}", In(p.Location))
            : p.Description is { } d ? Shorten(arabic ? d.Ar : d.En) : In(p.Location);

        var path = string.Join('/', new[] { p.Slug, p.Building?.Code, p.Unit?.Number }.OfType<string>().Select(Uri.EscapeDataString));
        var tags = new StringBuilder().Append($"<title>{Html.Encode(title)}</title>");
        void Add(string kind, string name, string value) => tags.Append($"\n    <meta {kind}=\"{name}\" content=\"{Html.Encode(value)}\" />");
        Add("name", "description", description);
        Add("property", "og:type", "website");
        Add("property", "og:title", title);
        Add("property", "og:description", description);
        Add("property", "og:site_name", p.Developer);
        Add("property", "og:locale", arabic ? "ar_EG" : "en_GB");
        // Facebook reads this address again, so it has to lead to the same language.
        Add("property", "og:url", $"{site}/p/{path}{(asked is null ? "" : $"?lang={asked}")}");
        if (p.Cover is { } cover)
        {
            Add("property", "og:image", site + cover.SmallUrl);
            Add("property", "og:image:type", "image/jpeg");
            Add("property", "og:image:width", cover.Width.ToString(CultureInfo.InvariantCulture));
            Add("property", "og:image:height", cover.Height.ToString(CultureInfo.InvariantCulture));
            Add("property", "og:image:alt", In(p.Name));
        }
        Add("name", "twitter:card", p.Cover is null ? "summary" : "summary_large_image");
        return tags.ToString();
    }

    /// <summary>Most apps don't say which language they want. Arabic, because Egypt comes first.</summary>
    private static string Preferred(HttpRequest request) => request.GetTypedHeaders().AcceptLanguage
        .OrderByDescending(l => l.Quality ?? 1).Select(l => l.Value.ToString().Split('-')[0].ToLowerInvariant()).FirstOrDefault(l => l is "ar" or "en") ?? "ar";

    private static string Shorten(string text)
    {
        text = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (text.Length <= MaxDescription) return text;
        var end = text.LastIndexOf(' ', MaxDescription - 1);
        if (end <= 0) end = char.IsHighSurrogate(text[MaxDescription - 2]) ? MaxDescription - 2 : MaxDescription - 1;
        return text[..end] + "…";
    }
}
