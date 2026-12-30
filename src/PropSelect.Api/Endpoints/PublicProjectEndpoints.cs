using PropSelect.Application.Inquiries;
using PropSelect.Application.Projects;

namespace PropSelect.Api.Endpoints;

public static class PublicProjectEndpoints
{
    public const string InquiryRateLimit = "inquiries";

    public static void MapPublicProjects(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/public/projects/{slug}").WithTags("Public projects");

        group.MapGet("/", async (string slug, IPublicProjectQueries queries, CancellationToken ct) =>
            OkOrNotFound(await queries.GetProjectAsync(slug, ct))).Produces<ProjectView>();

        group.MapGet("/buildings/{code}", async (string slug, string code, IPublicProjectQueries queries, CancellationToken ct) =>
            OkOrNotFound(await queries.GetBuildingAsync(slug, code, ct))).Produces<BuildingView>();

        group.MapGet("/buildings/{code}/units/{number}", async (string slug, string code, string number, IPublicProjectQueries queries, CancellationToken ct) =>
            OkOrNotFound(await queries.GetUnitAsync(slug, code, number, ct))).Produces<UnitView>();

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
