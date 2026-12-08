using Bakery.Core.Orders;
using Bakery.Core.Payments;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace Bakery.Api.ErrorHandling;

/// <summary>
/// Maps known exceptions to the right HTTP status, with a ProblemDetails body:
///   ArgumentException          -> 400 (bad input, e.g. from our Guard clauses)
///   OrderAlreadyPaidException  -> 409 (conflicts with the order's current state)
///   ExternalServiceException   -> 503 (a downstream service such as Coin is down)
/// Anything else falls through to the default handler: a generic 500 that leaks no details.
/// </summary>
public class DomainExceptionHandler(IProblemDetailsService problemDetails, ILogger<DomainExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken ct)
    {
        (int status, string title)? mapped = exception switch
        {
            ArgumentException => (StatusCodes.Status400BadRequest, "Invalid request"),
            OrderAlreadyPaidException => (StatusCodes.Status409Conflict, "Order already paid"),
            ExternalServiceException => (StatusCodes.Status503ServiceUnavailable, "Dependency unavailable"),
            _ => null,
        };

        if (mapped is null)
            return false; // not ours: let the next handler deal with it

        if (mapped.Value.status >= 500)
            logger.LogWarning(exception, "Returning {Status} because a dependency failed", mapped.Value.status);

        context.Response.StatusCode = mapped.Value.status;
        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = context,
            Exception = exception,
            ProblemDetails = new ProblemDetails
            {
                Status = mapped.Value.status,
                Title = mapped.Value.title,
                Detail = exception.Message,
            },
        });
    }
}
