using PropSelect.Application.Inquiries;
using PropSelect.Application.Projects;

namespace PropSelect.Api.Endpoints;

public static class PublicProjectEndpoints
{
    public const string InquiryRateLimit = "inquiries";
    public const string ReadRateLimit = "publicReads";

    /// <summary>A type of its own, so that this long public list is compressed and JSON with private data is not.</summary>
    public const string UnitList = "application/vnd.propselect.units+json";

    public static void MapPublicProjects(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/public/projects/{slug}").WithTags("Public projects").RequireRateLimiting(ReadRateLimit);
        group.AddEndpointFilter((c, next) =>
        {
            c.HttpContext.RequestServices.GetRequiredService<PreviewPass>().Key = c.HttpContext.Request.Query["preview"];
            return next(c);
        });

        group.MapGet("/", async (string slug, string? via, IPublicProjectQueries queries, CancellationToken ct) =>
            OkOrNotFound(await queries.GetProjectAsync(slug, via, ct))).Produces<ProjectView>();

        group.MapGet("/masterplan/{fileId:guid}", async (string slug, Guid fileId, IPublicProjectQueries queries, CancellationToken ct) =>
            await queries.GetMasterplanFileAsync(slug, fileId, ct) is { } file ? new DrawingResult(file, isPublic: true) : Results.Problem(statusCode: StatusCodes.Status404NotFound));

        group.MapGet("/floor-plans/{fileId:guid}", async (string slug, Guid fileId, IPublicProjectQueries queries, CancellationToken ct) =>
            await queries.GetFloorPlanFileAsync(slug, fileId, ct) is { } file ? new DrawingResult(file, isPublic: true) : Results.Problem(statusCode: StatusCodes.Status404NotFound));

        group.MapGet("/photos/{fileId:guid}", async (string slug, Guid fileId, IPublicProjectQueries queries, CancellationToken ct) =>
            await queries.GetPhotoFileAsync(slug, fileId, ct) is { } file ? new DrawingResult(file, isPublic: true) : Results.Problem(statusCode: StatusCodes.Status404NotFound));

        group.MapGet("/progress", async (string slug, IPublicProjectQueries queries, CancellationToken ct) =>
            OkOrNotFound(await queries.GetProgressAsync(slug, ct))).Produces<ProgressView>();

        group.MapGet("/logo/{fileId:guid}", async (string slug, Guid fileId, IPublicProjectQueries queries, CancellationToken ct) =>
            await queries.GetLogoFileAsync(slug, fileId, ct) is { } file ? new DrawingResult(file, isPublic: true) : Results.Problem(statusCode: StatusCodes.Status404NotFound));

        group.MapGet("/buildings/{code}", async (string slug, string code, IPublicProjectQueries queries, CancellationToken ct) =>
            OkOrNotFound(await queries.GetBuildingAsync(slug, code, ct))).Produces<BuildingView>();

        group.MapGet("/units", async (string slug, IPublicProjectQueries queries, CancellationToken ct) =>
            await queries.GetUnitsAsync(slug, ct) is { } units ? Results.Json(units, contentType: UnitList) : Results.Problem(statusCode: StatusCodes.Status404NotFound)).Produces<UnitListView>(contentType: UnitList);

        group.MapGet("/buildings/{code}/units/{number}", async (string slug, string code, string number, IPublicProjectQueries queries, CancellationToken ct) =>
            OkOrNotFound(await queries.GetUnitAsync(slug, code, number, ct))).Produces<UnitView>();

        // Pressing WhatsApp on a page that was opened through a named link. Answers the same whether or not the link exists.
        group.MapPost("/links/{code}/whatsapp", async (string slug, string code, IPublicProjectQueries queries, CancellationToken ct) =>
        {
            await queries.CountPressAsync(slug, code, ct);
            return Results.NoContent();
        }).RequireRateLimiting(InquiryRateLimit);

        group.MapPost("/inquiries", async (string slug, SubmitInquiryRequest request, SubmitInquiry submit, CancellationToken ct) =>
        {
            var result = await submit.ExecuteAsync(slug, request, ct);
            return result.Outcome switch
            {
                SubmitInquiryOutcome.Accepted => Results.Accepted(),
                SubmitInquiryOutcome.Invalid => Results.ValidationProblem(result.Errors!),
                _ => Results.Problem(statusCode: StatusCodes.Status404NotFound),
            };
        }).RequireRateLimiting(InquiryRateLimit);
    }

    private static IResult OkOrNotFound<T>(T? value) where T : class =>
        value is null ? Results.Problem(statusCode: StatusCodes.Status404NotFound) : Results.Ok(value);
}
