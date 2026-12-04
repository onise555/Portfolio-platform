using Folio.Domain.Common;

namespace Folio.Api.Common;

/// <summary>
/// Translates domain/application <see cref="Result"/> values into HTTP responses.
/// Status codes are derived from the error-code convention (module.reason), so a new
/// use case gets correct status codes without touching this file.
/// </summary>
public static class ApiResults
{
    public static IResult Ok<T>(Result<T> result) =>
        result.IsSuccess ? Results.Ok(result.Value) : Problem(result.Error);

    public static IResult Created<T>(Result<T> result, Func<T, string> location) =>
        result.IsSuccess ? Results.Created(location(result.Value), result.Value) : Problem(result.Error);

    public static IResult NoContent(Result result) =>
        result.IsSuccess ? Results.NoContent() : Problem(result.Error);

    /// <summary>The catalogue's own auth.required, so the refusal reads the same from every route.</summary>
    public static IResult Unauthorized() => Problem(Application.Common.ApplicationErrors.AuthRequired);

    public static IResult Problem(Error error) =>
        Results.Problem(
            title: TitleFor(error.Code),
            detail: error.Message,
            statusCode: StatusFor(error.Code),
            extensions: Extensions(error.Code));

    /// <summary>
    /// The error code, and the trace it happened on.
    ///
    /// <para>A trace id was already being emitted, and it was the wrong one. The framework's
    /// default fills the field from <c>HttpContext.TraceIdentifier</c> - a thirteen-character
    /// connection-scoped string that appears in the console log and nowhere else. The exporter
    /// files traces under the W3C trace id, so the value a caller could quote was not the value
    /// anybody could look up, which is worse than an absent field: it looks like the answer.</para>
    ///
    /// <para>Taken from <see cref="System.Diagnostics.Activity.Current"/> instead, which is the
    /// same id OpenTelemetry sends. Absent rather than empty when there is no activity, because a
    /// key that is always present and sometimes meaningless is the problem being fixed.</para>
    /// </summary>
    private static Dictionary<string, object?> Extensions(string code)
    {
        var extensions = new Dictionary<string, object?> { ["code"] = code };

        if (System.Diagnostics.Activity.Current is { } activity
            && activity.TraceId != default)
            extensions["traceId"] = activity.TraceId.ToString();

        return extensions;
    }

    private static int StatusFor(string code) => code switch
    {
        // Two codes need the whole string, because their reason alone is ambiguous.
        "auth.required" or "auth.account_gone" => StatusCodes.Status401Unauthorized,
        "user.suspended" => StatusCodes.Status403Forbidden,

        // A webhook whose shared secret was missing or wrong. 401 because the caller failed to
        // say who they are, which is what the status means; the suffix convention has no word
        // for it because every other refusal here is about a session.
        "telegram.webhook_refused" or "ops.webhook_refused" => StatusCodes.Status401Unauthorized,

        // The refusals the HTTP layer makes before a use case runs (HttpErrors), each with the
        // status HTTP has for it: a token the double-submit check turned back is a refusal of who
        // is asking, an edit without If-Match is missing its precondition, a reused idempotency
        // key names a request the server cannot process as asked, and an address or a format the
        // route does not take is said with the status that names exactly that.
        "auth.csrf" => StatusCodes.Status403Forbidden,
        "concurrency.if_match_required" => StatusCodes.Status428PreconditionRequired,
        "idempotency.key_reused" => StatusCodes.Status422UnprocessableEntity,
        "http.method_not_allowed" => StatusCodes.Status405MethodNotAllowed,
        "request.unsupported_media_type" => StatusCodes.Status415UnsupportedMediaType,

        // Matched on the end of the reason rather than the whole of it, so a compound reason
        // lands where its suffix says. `work.block_not_found` answered 400 while the convention
        // promised 404; anything ending in a known suffix now keeps that promise.
        _ => Reason(code) switch
        {
            var r when r.EndsWith("not_found", StringComparison.Ordinal) => StatusCodes.Status404NotFound,
            var r when r.EndsWith("forbidden", StringComparison.Ordinal) => StatusCodes.Status403Forbidden,
            var r when r.EndsWith("inactive", StringComparison.Ordinal) => StatusCodes.Status410Gone,
            var r when r.EndsWith("gone", StringComparison.Ordinal) => StatusCodes.Status410Gone,

            // SPEC 9: the one failure a client should wait out. Only the exception handler sends
            // it today, but the catalogue has to describe it with the status it really carries.
            var r when r.EndsWith("unavailable", StringComparison.Ordinal) => StatusCodes.Status503ServiceUnavailable,

            // The limiter's refusal, sent by RateLimitPolicies.OnRejected; listed so the catalogue
            // publishes the status it really carries.
            var r when r == "rate_limited" => StatusCodes.Status429TooManyRequests,

            // A conditional write whose version had moved. 412 rather than the 409 the conflicts
            // below get, because the client sent a precondition and it failed - which is what 412
            // is for, and what IfMatchFilter answers for the routes that check this at the edge.
            // Two paths to the same refusal must not answer with two different codes.
            var r when r == "version_mismatch" => StatusCodes.Status412PreconditionFailed,

            // State-transition conflicts: the request is well formed, the resource simply is
            // not in a state that allows it. 409 tells a client to re-read, not to re-edit.
            var r when r.EndsWith("_taken", StringComparison.Ordinal)
                       || r.EndsWith("in_use", StringComparison.Ordinal)
                       || r is "already_published" or "not_published" or "not_pending"
                           or "not_active" or "not_suspended" or "revoked"
                           // A delivered or cleared outbox message, and an account that still
                           // owns a portfolio: each is fine as a request and refused for the
                           // state the thing is in, which a re-read shows and a re-edit cannot fix.
                           or "already_processed" or "redacted" or "owns_portfolio"
                           or "last_administrator"
                => StatusCodes.Status409Conflict,

            _ => StatusCodes.Status400BadRequest
        }
    };

    /// <summary>
    /// One catalogue row: the code, the status it answers with, and the title that goes beside it.
    ///
    /// <para>Public because ARCHITECTURE 11 publishes the catalogue, and the catalogue has to be
    /// computed by the same function that answers a real request. A second table listing the
    /// statuses would be a table that disagrees with the code the first time a suffix is added.</para>
    /// </summary>
    public static (int Status, string Title) Describe(string code) => (StatusFor(code), TitleFor(code));

    private static string TitleFor(string code) => StatusFor(code) switch
    {
        StatusCodes.Status404NotFound => "Not found.",
        StatusCodes.Status403Forbidden => "Forbidden.",
        StatusCodes.Status410Gone => "No longer available.",
        StatusCodes.Status409Conflict => "Conflict.",
        StatusCodes.Status503ServiceUnavailable => "Temporarily unavailable.",
        StatusCodes.Status429TooManyRequests => "Too many requests.",
        StatusCodes.Status401Unauthorized => "Authentication required.",
        StatusCodes.Status405MethodNotAllowed => "Method not allowed.",
        StatusCodes.Status412PreconditionFailed => "Changed since it was read.",
        StatusCodes.Status415UnsupportedMediaType => "Unsupported format.",
        StatusCodes.Status422UnprocessableEntity => "Cannot be processed.",
        StatusCodes.Status428PreconditionRequired => "Precondition required.",
        _ => "Invalid request."
    };

    private static string Reason(string code)
    {
        var dot = code.IndexOf('.');
        return dot >= 0 && dot < code.Length - 1 ? code[(dot + 1)..] : code;
    }
}
