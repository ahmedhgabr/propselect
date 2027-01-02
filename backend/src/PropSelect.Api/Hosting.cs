using System.Net;
using System.Net.Sockets;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using PropSelect.Application.Projects;

namespace PropSelect.Api;

/// <summary>Everything about running behind a proxy on the public internet.</summary>
internal static class Hosting
{
    /// <summary>
    /// Behind a proxy every request seems to come from the proxy. Its word about the real address is believed
    /// only when it comes from the configured network. Anyone else could otherwise invent addresses and avoid the limits.
    /// </summary>
    public static void AddTrustedProxy(this IServiceCollection services, IConfiguration configuration)
    {
        if (configuration["Proxy:Network"] is not { Length: > 0 } network) return;
        services.Configure<ForwardedHeadersOptions>(o =>
        {
            o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            o.ForwardLimit = 1;
            o.KnownProxies.Clear();
            o.KnownIPNetworks.Clear();
            o.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(network));
        });
    }

    /// <summary>One home or phone line gets a whole /64 of IPv6 addresses, so all of them count as one visitor.</summary>
    public static string Visitor(this HttpContext context)
    {
        var address = context.Connection.RemoteIpAddress;
        if (address is null) return "unknown";
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        if (address.AddressFamily != AddressFamily.InterNetworkV6) return address.ToString();
        var bytes = address.GetAddressBytes();
        Array.Clear(bytes, 8, 8);
        return new IPAddress(bytes).ToString();
    }

    private const string Policy = "default-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data: blob:; object-src 'none'; base-uri 'none'; form-action 'self'; frame-ancestors ";

    /// <summary>Lets only these websites show the page inside their own.</summary>
    public static void AllowFraming(this HttpResponse response, IReadOnlyList<string> sites)
    {
        if (sites.Count > 0) response.Headers.ContentSecurityPolicy = Policy + string.Join(' ', sites);
    }

    private const string OwnAddress = "own address";

    /// <summary>The address to put in shared links: the developer's own one if the visitor came through it. It was looked up, so a forged host never gets here.</summary>
    public static string SiteOf(this HttpContext context, string usual) => context.Items[OwnAddress] is string host ? "https://" + host : usual;

    /// <summary>A developer's own address shows their project and nothing else, above all no page that asks for a password.</summary>
    public static void UseOwnAddresses(this IApplicationBuilder app) => app.Use(async (context, next) =>
    {
        var host = context.Request.Host.Host;
        if (await context.RequestServices.GetRequiredService<IWebAddresses>().ProjectAtAsync(host, context.RequestAborted) is not { } slug)
        {
            await next(context);
            return;
        }
        context.Items[OwnAddress] = host;
        var path = context.Request.Path;
        var file = Path.HasExtension(path.Value) && !path.StartsWithSegments("/api") && !path.StartsWithSegments("/p");
        if (file || path.StartsWithSegments("/p/" + slug) || path.StartsWithSegments("/api/v1/public/projects/" + slug)) await next(context);
        else if (path.StartsWithSegments("/api") || !HttpMethods.IsGet(context.Request.Method)) context.Response.StatusCode = StatusCodes.Status404NotFound;
        else context.Response.Redirect($"/p/{slug}{(path == "/" ? context.Request.QueryString : "")}");
    });

    /// <summary>The proxy asks before it gets a certificate for a name. Without this anyone could make it collect certificates for any name they point at us.</summary>
    public static void MapAddressCheck(this WebApplication app) => app.MapGet("/own-address", async (string domain, IWebAddresses addresses, CancellationToken ct) =>
        await addresses.ProjectAtAsync(domain, ct) is null ? Results.NotFound() : Results.Ok()).ExcludeFromDescription();

    public static void UseSecurityHeaders(this IApplicationBuilder app) => app.Use((context, next) =>
    {
        context.Response.OnStarting(() =>
        {
            var h = context.Response.Headers;
            h.XContentTypeOptions = "nosniff";
            h["Referrer-Policy"] = "strict-origin-when-cross-origin";
            h["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
            // Uploaded drawings bring a stricter policy of their own.
            if (h.ContentSecurityPolicy.Count == 0)
                h.ContentSecurityPolicy = Policy + "'none'";
            if (context.Request.Path.StartsWithSegments("/api") && h.CacheControl.Count == 0) h.CacheControl = "no-store";
            return Task.CompletedTask;
        });
        return next(context);
    });

    /// <summary>Serves the built web app, when it is there. In development Vite does this.</summary>
    public static void MapWebApp(this WebApplication app)
    {
        var index = Path.Combine(app.Environment.WebRootPath ?? "", "index.html");
        if (!File.Exists(index)) return;
        app.MapPagePreviews(index);
        app.MapFallbackToFile("index.html", new StaticFileOptions { OnPrepareResponse = c => c.Context.Response.Headers.CacheControl = "no-cache" });
        // An unknown API address must answer as an API, not with a page.
        app.Map("/api/{**rest}", () => Results.Problem(statusCode: 404));
    }

    public static void MapHealth(this WebApplication app) => app.MapHealthChecks("/health", new HealthCheckOptions
    {
        // Names and states only. Reasons go to the log, because anyone can open this address.
        ResponseWriter = (context, report) => context.Response.WriteAsJsonAsync(new
        {
            status = report.Status.ToString(),
            checks = report.Entries.ToDictionary(e => e.Key, e => e.Value.Status.ToString()),
        }),
    }).RequireRateLimiting(Endpoints.PublicProjectEndpoints.ReadRateLimit);
}
