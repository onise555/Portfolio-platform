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

    public static IResult Unauthorized() =>
        Results.Problem(
            title: "Authentication required.",
            detail: "This endpoint requires an authenticated owner.",
            statusCode: StatusCodes.Status401Unauthorized,
            extensions: new Dictionary<string, object?> { ["code"] = "auth.required" });

    public static IResult Problem(Error error) =>
        Results.Problem(
            title: TitleFor(error.Code),
            detail: error.Message,
            statusCode: StatusFor(error.Code),
            extensions: new Dictionary<string, object?> { ["code"] = error.Code });

    private static int StatusFor(string code) => code switch
    {
        // Two codes need the whole string, because their reason alone is ambiguous.
        "auth.required" => StatusCodes.Status401Unauthorized,
        "user.suspended" => StatusCodes.Status403Forbidden,

        // Matched on the end of the reason rather than the whole of it, so a compound reason
        // lands where its suffix says. `work.block_not_found` answered 400 while the convention
        // promised 404; anything ending in a known suffix now keeps that promise.
        _ => Reason(code) switch
        {
            var r when r.EndsWith("not_found", StringComparison.Ordinal) => StatusCodes.Status404NotFound,
            var r when r.EndsWith("forbidden", StringComparison.Ordinal) => StatusCodes.Status403Forbidden,
            var r when r.EndsWith("inactive", StringComparison.Ordinal) => StatusCodes.Status410Gone,

            // State-transition conflicts: the request is well formed, the resource simply is
            // not in a state that allows it. 409 tells a client to re-read, not to re-edit.
            var r when r.EndsWith("_taken", StringComparison.Ordinal)
                       || r.EndsWith("in_use", StringComparison.Ordinal)
                       || r is "already_published" or "not_published" or "not_pending"
                           or "not_active" or "not_suspended" or "revoked"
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
        _ => "Invalid request."
    };

    private static string Reason(string code)
    {
        var dot = code.IndexOf('.');
        return dot >= 0 && dot < code.Length - 1 ? code[(dot + 1)..] : code;
    }
}
