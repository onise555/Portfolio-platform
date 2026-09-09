using System.Text.Json;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace Folio.Api.Common;

/// <summary>
/// Last line of defence. Expected failures never reach here — they travel as
/// <see cref="Folio.Domain.Common.Result"/> and are mapped by <see cref="ApiResults"/>.
/// Anything that lands here is a genuine fault, so the client gets an opaque 500 with a
/// trace id while the details go to the log.
///
/// <para>With one exception, and it is why this class was revisited. A request the framework
/// itself cannot read — a missing required query parameter, an unparseable route value, a body
/// that is not JSON, a malformed form, a payload over the size limit — throws
/// <see cref="BadHttpRequestException"/> before any handler runs. That is the caller's mistake,
/// not a fault here, and every one of them was being answered with a 500.</para>
///
/// <para>Three things were wrong with that. A 500 invites a retry, and retrying a malformed
/// request produces the same malformed request. It contradicts the contract the rest of the API
/// keeps, where everything the caller got wrong is a 4xx carrying a stable code. And it fills the
/// error log with entries that are not errors, which is how a real one goes unnoticed.</para>
/// </summary>
public sealed class GlobalExceptionHandler : IExceptionHandler
{
    private readonly ILogger<GlobalExceptionHandler> _logger;

    public GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger) => _logger = logger;

    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        var traceId = httpContext.TraceIdentifier;

        var problem = exception is BadHttpRequestException malformed
            ? Malformed(httpContext, malformed, traceId)
            : Unexpected(httpContext, exception, traceId);

        httpContext.Response.StatusCode = problem.Status!.Value;
        await httpContext.Response.WriteAsJsonAsync(problem, cancellationToken);
        return true;
    }

    /// <summary>
    /// The caller sent something the framework could not read. Logged at Warning, because a
    /// refused malformed request is the system working rather than failing.
    ///
    /// <para>The status is taken from the exception rather than fixed at 400, so a body over the
    /// size limit still answers 413 and says which limit it was.</para>
    /// </summary>
    private ProblemDetails Malformed(HttpContext context, BadHttpRequestException exception, string traceId)
    {
        _logger.LogWarning(
            "Malformed request on {Method} {Path}: {Reason} (trace {TraceId}).",
            context.Request.Method, context.Request.Path, exception.Message, traceId);

        return new ProblemDetails
        {
            Title = "The request could not be read.",
            // The framework's own message names the parameter it wanted, which is the one thing
            // the caller needs and cannot guess. It describes the request, never the system.
            //
            // The inner one is added when there is one, because the framework's stops at "could
            // not be read as JSON" and the reason sits underneath it. Since this API refuses a
            // member it does not know, that reason is usually the name of the member - and
            // without it the caller is told their body is wrong and not which part. That is the
            // difference between a fixable error and a puzzle.
            Detail = exception.InnerException is JsonException inner
                ? $"{exception.Message} {inner.Message}"
                : exception.Message,
            Status = exception.StatusCode,
            Extensions = { ["code"] = "request.malformed", ["traceId"] = traceId }
        };
    }

    private ProblemDetails Unexpected(HttpContext context, Exception exception, string traceId)
    {
        _logger.LogError(exception,
            "Unhandled exception on {Method} {Path} (trace {TraceId}).",
            context.Request.Method, context.Request.Path, traceId);

        return new ProblemDetails
        {
            Title = "Unexpected error.",
            Detail = "The request could not be completed. Quote the trace id when reporting this.",
            Status = StatusCodes.Status500InternalServerError,
            Extensions = { ["code"] = "server.unexpected", ["traceId"] = traceId }
        };
    }
}
