using Folio.Application.Common;
using Folio.Domain.Common;

namespace Folio.Api.Common;

/// <summary>
/// The refusals the HTTP layer makes before a use case runs: an address nothing answers, a method
/// the address does not take, a body it cannot read, a token or a key the middleware turns back.
///
/// <para>Declared as errors like every other, so the published catalogue carries them and a client
/// can branch on them. Until they were, the framework's own refusals went out as a bare problem -
/// "Not Found", "Unauthorized" - with no code at all: an anonymous call to any of the 250 owner
/// routes, an id that is not a GUID, a PUT where only GET is mapped. The front end, which branches
/// on the code and never the status, had nothing to branch on.</para>
/// </summary>
public static class HttpErrors
{
    public static readonly Error RouteNotFound = new("http.not_found",
        "Nothing answers at this address; check the path, and that any id in it is a GUID.");

    public static readonly Error MethodNotAllowed = new("http.method_not_allowed",
        "This address does not take that method; the API's OpenAPI document lists the ones it does.");

    public static readonly Error UnsupportedMediaType = new("request.unsupported_media_type",
        "The body is in a format this address does not read; send JSON, or a file as multipart/form-data.");

    /// <summary>
    /// What the framework could not read. The detail a caller gets is the framework's own, naming
    /// the parameter or member; this is the sentence the catalogue publishes for the code.
    /// </summary>
    public static readonly Error Malformed = new("request.malformed",
        "The request could not be read; fix the part this answer names and send it again.");

    public static readonly Error Csrf = new("auth.csrf",
        "This change needs the X-XSRF-TOKEN header that matches the XSRF-TOKEN cookie; reload the page and try again.");

    public static readonly Error IfMatchRequired = new("concurrency.if_match_required",
        "This edit needs an If-Match header with the ETag the resource was read with; read it and send that ETag.");

    public static readonly Error IdempotencyKeyInvalid = new("idempotency.key_invalid",
        $"An Idempotency-Key is 1 to {Infrastructure.IdempotencyMiddleware.MaxKeyLength} characters; send one that long.");

    public static readonly Error IdempotencyKeyReused = new("idempotency.key_reused",
        "This Idempotency-Key was already used for a different request; send a new key with this one.");

    /// <summary>
    /// The code a problem the framework wrote by itself goes out with, by its status. Only a
    /// problem that has no code is given one, so nothing a handler said is overwritten.
    /// </summary>
    public static Error? ForStatus(int? status) => status switch
    {
        StatusCodes.Status400BadRequest => Malformed,
        StatusCodes.Status401Unauthorized => ApplicationErrors.AuthRequired,
        StatusCodes.Status403Forbidden => ApplicationErrors.UserForbidden,
        StatusCodes.Status404NotFound => RouteNotFound,
        StatusCodes.Status405MethodNotAllowed => MethodNotAllowed,
        StatusCodes.Status415UnsupportedMediaType => UnsupportedMediaType,
        _ => null
    };
}
