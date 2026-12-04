using System.Text.Json;
using System.Text.RegularExpressions;
using Folio.Domain.Common;
using Folio.Infrastructure.Persistence;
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
///
/// <para>And a second exception, from SPEC 9's degradation matrix: <b>DB down → 503 + retry-after</b>.
/// A database that cannot be reached is not a fault in this process and not the caller's mistake;
/// it is the one failure a client should wait out and try again, and 503 with <c>Retry-After</c>
/// is how HTTP says exactly that. Answering 500 told a client "do not retry" about the one case
/// where retrying is right, and told an operator "the application is broken" about the one case
/// where it is not. The provider-specific knowledge of what "unreachable" looks like lives in
/// <see cref="DatabaseUnavailable"/>, beside the providers.</para>
///
/// <para>Every fault is logged here, once, at the level it deserves - a malformed request as a
/// Warning, an outage and a fault as an Error. The framework's own "An unhandled exception has
/// occurred" line is switched off in appsettings (ExceptionHandlerMiddleware: Fatal), because it
/// logged the same exceptions again at Error, malformed requests included.</para>
/// </summary>
public sealed class GlobalExceptionHandler : IExceptionHandler
{
    /// <summary>How long a client is told to wait. Short: an outage this process can see is
    /// usually a restart, and five seconds is a restart.</summary>
    public const int RetryAfterSeconds = 5;

    public static readonly Error Unavailable = new("db.unavailable",
        "The database could not be reached. Retry in a few seconds.");

    private static readonly TimeSpan Patience = TimeSpan.FromMilliseconds(100);

    private readonly ILogger<GlobalExceptionHandler> _logger;

    public GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger) => _logger = logger;

    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        var traceId = httpContext.TraceIdentifier;

        var problem = exception switch
        {
            BadHttpRequestException malformed => Malformed(httpContext, malformed, traceId),
            // A form route sent no body or no form type: the framework says so with an
            // InvalidOperationException rather than a BadHttpRequestException, and it answered 500.
            InvalidOperationException formless when NotAForm(formless) => Malformed(httpContext,
                new BadHttpRequestException(formless.Message, StatusCodes.Status415UnsupportedMediaType, formless), traceId),
            _ when DatabaseUnavailable.Matches(exception) => DatabaseDown(httpContext, exception, traceId),
            _ => Unexpected(httpContext, exception, traceId),
        };

        httpContext.Response.StatusCode = problem.Status!.Value;

        if (problem.Status == StatusCodes.Status503ServiceUnavailable)
            httpContext.Response.Headers.RetryAfter = RetryAfterSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture);

        await httpContext.Response.WriteAsJsonAsync(problem, cancellationToken);
        return true;
    }

    /// <summary>
    /// Thrown by the framework's own form reader (FormFeature.ReadForm) when a route that takes a
    /// file is called without a form - no body, or a body that is not multipart. Recognised by
    /// where it was thrown, not by its words.
    /// </summary>
    internal static bool NotAForm(InvalidOperationException exception) =>
        exception.TargetSite?.DeclaringType?.FullName == "Microsoft.AspNetCore.Http.Features.FormFeature";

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

        // A body in a format the route does not read is thrown as one of these too, with 415.
        var error = exception.StatusCode == StatusCodes.Status415UnsupportedMediaType
            ? HttpErrors.UnsupportedMediaType
            : HttpErrors.Malformed;

        return new ProblemDetails
        {
            Title = ApiResults.Describe(error.Code).Title,
            Detail = Sentence(exception),
            Status = exception.StatusCode,
            Extensions = { ["code"] = error.Code, ["traceId"] = traceId }
        };
    }

    /// <summary>
    /// What was wrong with the request, as one sentence that names the part and what to send.
    ///
    /// <para>The part is the one thing the caller needs and cannot guess, and the framework knows
    /// it: the member this API does not take (it refuses unknown members, so that is the usual
    /// reason), the member whose value is the wrong type, the parameter that was missing. Its own
    /// message said so in two sentences of .NET - "Failed to read parameter "SignInRequest r"
    /// from the request body as JSON. The JSON property 'title' could not be mapped to any .NET
    /// member contained in type 'Folio.Api.Requests.SignInRequest'." - naming a C# type the
    /// caller never sees. The part is kept and the type is not.</para>
    /// </summary>
    internal static string Sentence(BadHttpRequestException exception)
    {
        if (exception.StatusCode == StatusCodes.Status415UnsupportedMediaType)
            return HttpErrors.UnsupportedMediaType.Message;
        if (exception.StatusCode == StatusCodes.Status413PayloadTooLarge)
            return "The body is larger than this address takes; send a smaller one.";

        if (exception.InnerException is JsonException json)
        {
            var unknown = Regex.Match(json.Message, "The JSON property '(?<name>[^']+)' could not be mapped", RegexOptions.None, Patience);
            if (unknown.Success)
                return $"The body has a member this address does not take, '{unknown.Groups["name"].Value}'; remove it and send it again.";

            var member = json.Path is { Length: > 2 } path && path.StartsWith("$.", StringComparison.Ordinal) ? path[2..] : null;
            if (member is not null && json.Message.Contains("could not be converted", StringComparison.Ordinal))
                return $"The body's '{member}' is not the type this address takes; send it as the OpenAPI document describes.";

            return json.Path is "$" && json.Message.Contains("could not be converted", StringComparison.Ordinal)
                ? "The body is not a JSON object; send one with the members this address takes."
                : "The body is not valid JSON; send a complete JSON object.";
        }

        if (exception.Message.Contains("no body was provided", StringComparison.Ordinal))
            return "This address needs a JSON body; send one with the members it takes.";

        var required = Regex.Match(exception.Message, "Required parameter \"(?:\\S+ )?(?<name>[^\"]+)\" was not provided", RegexOptions.None, Patience);
        if (required.Success)
            return $"'{required.Groups["name"].Value}' is required; add it to the request.";

        var unbound = Regex.Match(exception.Message, "Failed to bind parameter \"(?:\\S+ )?(?<name>[^\"]+)\" from \"(?<value>[^\"]*)\"", RegexOptions.None, Patience);
        if (unbound.Success)
            return $"'{unbound.Groups["value"].Value}' is not a value '{unbound.Groups["name"].Value}' takes; send one of the right type.";

        return HttpErrors.Malformed.Message;
    }

    /// <summary>
    /// The database is not answering. Logged at Error - it is an outage - but with the message
    /// that names it as one, so the log reads "the database is down" rather than a stack trace
    /// per request that somebody has to recognise as the same thing a hundred times.
    /// </summary>
    private ProblemDetails DatabaseDown(HttpContext context, Exception exception, string traceId)
    {
        _logger.LogError(exception,
            "Database unavailable on {Method} {Path}; answered 503 (trace {TraceId}).",
            context.Request.Method, context.Request.Path, traceId);

        return new ProblemDetails
        {
            Title = "The database is unavailable.",
            Detail = Unavailable.Message,
            Status = StatusCodes.Status503ServiceUnavailable,
            Extensions = { ["code"] = Unavailable.Code, ["traceId"] = traceId }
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
