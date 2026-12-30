using Microsoft.AspNetCore.Diagnostics;
using PropSelect.Application.Common;
using PropSelect.Domain.Common;

namespace PropSelect.Api;

/// <summary>Turns expected failures into ProblemDetails. Anything else stays a logged 500.</summary>
internal sealed class ErrorHandler : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext http, Exception exception, CancellationToken ct)
    {
        IResult? result = exception switch
        {
            NotFoundException => Results.Problem(statusCode: 404),
            ForbiddenException => Results.Problem(statusCode: 403),
            ConflictException e => Results.Problem(statusCode: 409, extensions: new Dictionary<string, object?> { ["code"] = e.Code }),
            InvalidInputException e => Results.ValidationProblem(e.Errors),
            DomainException e => Results.Problem(statusCode: 400, detail: e.Message),
            _ => null,
        };
        if (result is null) return false;
        await result.ExecuteAsync(http);
        return true;
    }
}
