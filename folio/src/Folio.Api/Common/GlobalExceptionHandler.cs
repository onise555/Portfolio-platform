using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace Folio.Api.Common;

/// <summary>
/// Last line of defence. Expected failures never reach here — they travel as
/// <see cref="Folio.Domain.Common.Result"/> and are mapped by <see cref="ApiResults"/>.
/// Anything that lands here is a genuine fault, so the client gets an opaque 500 with a
/// trace id while the details go to the log.
/// </summary>
public sealed class GlobalExceptionHandler : IExceptionHandler
{
    private readonly ILogger<GlobalExceptionHandler> _logger;

    public GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger) => _logger = logger;

    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        var traceId = httpContext.TraceIdentifier;

        _logger.LogError(exception,
            "Unhandled exception on {Method} {Path} (trace {TraceId}).",
            httpContext.Request.Method, httpContext.Request.Path, traceId);

        var problem = new ProblemDetails
        {
            Title = "Unexpected error.",
            Detail = "The request could not be completed. Quote the trace id when reporting this.",
            Status = StatusCodes.Status500InternalServerError,
            Extensions = { ["code"] = "server.unexpected", ["traceId"] = traceId }
        };

        httpContext.Response.StatusCode = problem.Status.Value;
        await httpContext.Response.WriteAsJsonAsync(problem, cancellationToken);
        return true;
    }
}
