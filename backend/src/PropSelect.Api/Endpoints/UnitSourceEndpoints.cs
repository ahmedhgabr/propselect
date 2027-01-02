using Microsoft.AspNetCore.Mvc;
using PropSelect.Application.Common;
using PropSelect.Application.Crm;
using PropSelect.Infrastructure.Operations;

namespace PropSelect.Api.Endpoints;

/// <summary>For a developer's own systems. The key they send says which project it is, and opens nothing else.</summary>
public static class UnitSourceEndpoints
{
    public static void MapUnitSource(this IEndpointRouteBuilder app) => app.MapPut("/api/v1/units", async (
        HttpContext http, SentUnits input, SourceKeys keys, IServiceScopeFactory scopes, CancellationToken ct) =>
    {
        var words = http.Request.Headers.Authorization.ToString().Split(' ', 2);
        if (words is not ["Bearer" or "bearer", { Length: > 20 and < 100 } key]) return Results.Unauthorized();
        if (await keys.FindAsync(key.Trim(), ct) is not { } owner) return Results.Unauthorized();

        await using var scope = scopes.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().EnterInBackground(owner.TenantId, null);
        var result = await scope.ServiceProvider.GetRequiredService<UnitFeedService>().ReceiveAsync(owner.ProjectId, input, ct);
        return result.State == SentState.Waiting ? Results.Json(result, statusCode: StatusCodes.Status202Accepted) : Results.Ok(result);
    })
        .WithTags("Units").Produces<SentResult>().Produces<SentResult>(StatusCodes.Status202Accepted).ProducesProblem(401)
        .WithMetadata(new RequestSizeLimitAttribute(5_000_000)).RequireRateLimiting(AccountEndpoints.AccountRateLimit);
}
