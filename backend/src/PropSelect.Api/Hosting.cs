using System.Net;
using System.Net.Sockets;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;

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
                h.ContentSecurityPolicy = "default-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data: blob:; object-src 'none'; base-uri 'none'; form-action 'self'; frame-ancestors 'none'";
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
