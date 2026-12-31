using System.Security.Claims;
using PropSelect.Infrastructure.Identity;

namespace PropSelect.Api.Endpoints;

public static class AccountEndpoints
{
    public const string AccountRateLimit = "accounts";

    public static void MapAccounts(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/account").WithTags("Account").AddEndpointFilter<BrowserRequestFilter>();

        group.MapGet("/", async (ClaimsPrincipal user, AccountService accounts, CancellationToken ct) =>
            await accounts.GetAsync(user.Id(), ct) is { } account ? Results.Ok(account) : Results.Unauthorized()).RequireAuthorization();
        group.MapPost("/logout", (AccountService accounts) => accounts.LogoutAsync()).RequireAuthorization();

        var open = group.MapGroup("").RequireRateLimiting(AccountRateLimit);
        open.MapPost("/register", (RegisterInput input, AccountService accounts, CancellationToken ct) => accounts.RegisterAsync(input, ct));
        open.MapGet("/options", (AccountService accounts) => accounts.Options);
        open.MapPost("/password/forgot", (ForgotInput input, AccountService accounts) => accounts.ForgotPasswordAsync(input));
        open.MapPost("/password/reset", (EmailLinkInput input, AccountService accounts) => accounts.ResetPasswordAsync(input));
        open.MapPost("/confirm", (EmailLinkInput input, AccountService accounts) => accounts.ConfirmEmailAsync(input));
        open.MapPost("/login", (LoginInput input, AccountService accounts) => accounts.LoginAsync(input));
        // The secret travels in the body, never in the address, so it stays out of server logs.
        open.MapPost("/invitation", (AcceptInvitationInput input, AccountService accounts, CancellationToken ct) => accounts.PreviewInvitationAsync(input.Token, ct));
        open.MapPost("/invitation/accept", (AcceptInvitationInput input, AccountService accounts, CancellationToken ct) => accounts.AcceptInvitationAsync(input, ct));
    }

    public static Guid Id(this ClaimsPrincipal user) => Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
}

/// <summary>
/// Requires a custom header on changes. Another site cannot send it without a CORS
/// permission we never give, which stops forged requests that carry the user's cookie.
/// </summary>
internal sealed class BrowserRequestFilter : IEndpointFilter
{
    public const string Header = "X-PropSelect";

    public ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var request = context.HttpContext.Request;
        return HttpMethods.IsGet(request.Method) || request.Headers.ContainsKey(Header)
            ? next(context)
            : ValueTask.FromResult<object?>(Results.Problem(statusCode: 400, detail: $"The {Header} header is required."));
    }
}
