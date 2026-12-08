using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace Bakery.Api.ErrorHandling;

/// <summary>
/// Turns validation errors thrown by the domain (our Guard clauses) into a clean
/// HTTP 400 response instead of a 500 "server error". Anything else falls through
/// to the default handler, which returns a generic 500 without leaking details.
/// </summary>
public class DomainExceptionHandler(IProblemDetailsService problemDetails) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken ct)
    {
        if (exception is not ArgumentException argumentException)
            return false; // not ours: let the next handler deal with it

        context.Response.StatusCode = StatusCodes.Status400BadRequest;
        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = context,
            Exception = exception,
            ProblemDetails = new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Invalid request",
                Detail = argumentException.Message,
            },
        });
    }
}
