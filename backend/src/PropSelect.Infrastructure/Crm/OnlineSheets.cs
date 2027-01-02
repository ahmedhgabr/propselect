using System.Net;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Configuration;
using PropSelect.Application.Crm;
using PropSelect.Domain.Crm;

namespace PropSelect.Infrastructure.Crm;

/// <summary>
/// Downloads a sheet by its link, without an account. The link comes from a customer, so the same rules apply as for Odoo,
/// except that redirects are followed, because Google sends every download to another server. Each of them is checked when connecting.
/// </summary>
internal sealed partial class OnlineSheets : IOnlineSheets, IDisposable
{
    private const int MaxBytes = 5_000_000;

    private readonly HttpClient _http;
    private readonly bool _allowPrivate;

    public OnlineSheets(IConfiguration configuration)
    {
        _allowPrivate = configuration.GetValue("Crm:AllowPrivateAddresses", false);
        var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = true, // Never from https to http.
            MaxAutomaticRedirections = 5,
            UseProxy = false, // A proxy would do the connecting, and the address check below would not see it.
            ConnectTimeout = TimeSpan.FromSeconds(10),
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        };
        if (!_allowPrivate) handler.ConnectCallback = PublicNetworkOnly.ConnectAsync;
        _http = new(handler) { Timeout = TimeSpan.FromSeconds(30), MaxResponseContentBufferSize = MaxBytes };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("PropSelect");
    }

    public void Dispose() => _http.Dispose();

    public (string Url, string Name)? ReadAddress(string? input)
    {
        if (!Uri.TryCreate(input?.Trim(), UriKind.Absolute, out var uri) || uri.UserInfo.Length > 0 || uri.Host.Length is 0 or > UnitFeed.MaxName || uri.AbsoluteUri.Length > UnitFeed.MaxUrl) return null;
        if (uri.Scheme != "https" && !(_allowPrivate && uri.Scheme == "http")) return null;
        return (uri.AbsoluteUri, uri.Host switch { "docs.google.com" => "Google Sheets", var h when h.EndsWith(".sharepoint.com") => "Excel Online", "www.dropbox.com" => "Dropbox", var h => h });
    }

    /// <summary>People copy the address of the page that shows the sheet. This is the address of the file behind it.</summary>
    internal static string FileOf(string url)
    {
        var uri = new Uri(url);
        if (uri.Host == "docs.google.com" && GoogleSheet().Match(uri.AbsolutePath) is { Success: true } m)
            return m.Groups["published"].Success
                ? $"https://docs.google.com/spreadsheets/d/e/{m.Groups["id"].Value}/pub?output=xlsx"
                : $"https://docs.google.com/spreadsheets/d/{m.Groups["id"].Value}/export?format=xlsx";
        var (name, value) = uri.Host == "www.dropbox.com" ? ("dl", "1") : uri.Host.EndsWith(".sharepoint.com") ? ("download", "1") : (null, null);
        if (name is null) return url;
        var rest = uri.Query.TrimStart('?').Split('&').Where(p => p.Length > 0 && !p.StartsWith(name + "=", StringComparison.OrdinalIgnoreCase));
        return $"{uri.GetLeftPart(UriPartial.Path)}?{string.Join('&', [.. rest, $"{name}={value}"])}";
    }

    public async Task<Stream> DownloadAsync(string url, CancellationToken ct)
    {
        try
        {
            using var response = await _http.GetAsync(FileOf(url), ct);
            if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone) throw new CrmException(CrmFailure.Access, "sheetGone");
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden) throw new CrmException(CrmFailure.Access, "sheetPrivate");
            if (!response.IsSuccessStatusCode) throw new CrmException(CrmFailure.Unavailable, "sheetSilent");
            var content = await response.Content.ReadAsByteArrayAsync(ct);
            // A private sheet answers with a page to sign in, and says that all is well.
            if (response.Content.Headers.ContentType?.MediaType == "text/html") throw new CrmException(CrmFailure.Access, "sheetPrivate");
            return content.AsSpan().StartsWith("PK"u8) ? new MemoryStream(content) : throw new CrmException(CrmFailure.Access, "sheetFormat");
        }
        catch (HttpRequestException e)
        {
            throw new CrmException(CrmFailure.Unavailable, e.InnerException is PrivateAddressException ? "privateAddress" : e.HttpRequestError switch
            {
                HttpRequestError.NameResolutionError => "addressNotFound",
                HttpRequestError.SecureConnectionError => "certificate",
                HttpRequestError.ConfigurationLimitExceeded => "sheetTooLarge",
                _ => "sheetSilent",
            });
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new CrmException(CrmFailure.Unavailable, "sheetSilent");
        }
    }

    [GeneratedRegex(@"^/spreadsheets/(u/\d+/)?d/(?<published>e/)?(?<id>[A-Za-z0-9_-]+)")]
    private static partial Regex GoogleSheet();
}
