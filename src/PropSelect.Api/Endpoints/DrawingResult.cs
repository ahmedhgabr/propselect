using PropSelect.Application.Masterplans;

namespace PropSelect.Api.Endpoints;

/// <summary>
/// Sends an uploaded drawing. It is cleaned before it is stored; these headers are the second barrier.
/// Opened directly, it cannot run scripts, load anything, or act as part of our site.
/// </summary>
internal sealed class DrawingResult(DrawingFile file, bool isPublic) : IResult
{
    public Task ExecuteAsync(HttpContext http)
    {
        var headers = http.Response.Headers;
        // The editor reads outlines from the drawing in a frame, which needs the same origin. Scripts stay off.
        headers.ContentSecurityPolicy = "default-src 'none'; style-src 'unsafe-inline'; img-src data:; frame-ancestors 'self'; sandbox" + (isPublic ? "" : " allow-same-origin");
        headers.XContentTypeOptions = "nosniff";
        // A file never changes; a new drawing gets a new address.
        headers.CacheControl = isPublic ? "public, max-age=86400, immutable" : "private, max-age=3600";
        return Results.Bytes(file.Content, file.ContentType).ExecuteAsync(http);
    }
}
