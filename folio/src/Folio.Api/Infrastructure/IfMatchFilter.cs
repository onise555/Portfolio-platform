using Folio.Application.Abstractions;

namespace Folio.Api.Infrastructure;

/// <summary>
/// Conditional writes: a mutation must say which version of the resource it was written against.
///
/// <para>Optimistic concurrency already worked inside the system - EF checks the shadow
/// concurrency stamp on every save. What was missing was the outside half. Two admin tabs open on
/// the same case study would both save happily, the second silently overwriting the first, and
/// the person who lost their edit would never be told.</para>
///
/// <para>Two status codes, and the difference matters. <b>428 Precondition Required</b> means the
/// client did not say what it was editing - a bug in the client, and the response tells it what
/// to send. <b>412 Precondition Failed</b> means it did say, and the resource has moved since -
/// not a bug, but a person needs to re-read before saving. Collapsing them into one code would
/// leave the client unable to tell "I forgot the header" from "somebody else got there first".</para>
/// </summary>
public sealed class IfMatchFilter : IEndpointFilter
{
    private readonly EntityKind _kind;
    private readonly string _routeParameter;

    public IfMatchFilter(EntityKind kind, string routeParameter)
    {
        _kind = kind;
        _routeParameter = routeParameter;
    }

    public async ValueTask<object?> InvokeAsync(
        EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;

        if (http.Request.RouteValues[_routeParameter]?.ToString() is not { } raw
            || !Guid.TryParse(raw, out var id))
            return await next(context);

        var versions = http.RequestServices.GetRequiredService<IEntityVersions>();
        var current = await versions.Current(_kind, id, http.RequestAborted);

        // No such resource. Left to the handler, which already answers not-found with the right
        // code and message - and which knows whether the caller was even allowed to ask.
        if (current is null) return await next(context);

        var provided = http.Request.Headers.IfMatch.ToString();

        if (string.IsNullOrWhiteSpace(provided))
            return Problem(http, StatusCodes.Status428PreconditionRequired, "concurrency.if_match_required",
                "This request must carry an If-Match header naming the version it was written "
                + "against. Read the resource first and echo its ETag.");

        // A list is legal, and so is the wildcard, which means "any version" - a deliberate
        // opt-out for a caller that genuinely means to overwrite whatever is there.
        var matches = provided
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Any(tag => tag == "*" || string.Equals(tag, current, StringComparison.Ordinal));

        if (!matches)
            return Problem(http, StatusCodes.Status412PreconditionFailed, "concurrency.version_mismatch",
                "This resource has changed since it was read. Read it again and re-apply the edit.");

        // Echoed back so a client that chains writes does not have to re-read between them.
        http.Response.Headers.ETag = current;
        return await next(context);
    }

    private static IResult Problem(HttpContext http, int status, string code, string detail) =>
        Results.Problem(
            detail: detail,
            statusCode: status,
            title: code,
            extensions: new Dictionary<string, object?> { ["code"] = code });
}

public static class IfMatchExtensions
{
    /// <summary>
    /// Requires a conditional write on this route.
    ///
    /// <para>Opt-in per endpoint rather than applied to everything: a route that creates has no
    /// version to match, and a route whose contention is not real would only be made harder to
    /// call. Applied where two people editing at once is a thing that actually happens.</para>
    /// </summary>
    public static RouteHandlerBuilder RequiresIfMatch(
        this RouteHandlerBuilder builder, EntityKind kind, string routeParameter) =>
        builder
            .AddEndpointFilter(new IfMatchFilter(kind, routeParameter))
            .Produces(StatusCodes.Status412PreconditionFailed)
            .Produces(StatusCodes.Status428PreconditionRequired);

    /// <summary>
    /// Puts the resource's current version on the read, so a client has something to echo.
    ///
    /// <para>Without this the conditional write is impossible to satisfy honestly. The 428 says
    /// "read the resource first and echo its ETag", and no owner-facing read has ever sent one:
    /// <c>CachedResults</c> sets an ETag on the public pages and it is a hash of the payload
    /// rather than the concurrency stamp, and the only other place is <c>IfMatchFilter</c> itself,
    /// echoing the version back <em>after</em> a write that already had to name it. A caller could
    /// obtain a version only by first making the write that requires one.</para>
    ///
    /// <para>So the two routes that required a conditional write could not be called correctly by
    /// anybody, and the suite passed because it sent <c>If-Match: *</c> - the wildcard opt-out,
    /// which is the one value that skips the check the test exists to prove. The mechanism was
    /// written, wired, tested, and unusable.</para>
    /// </summary>
    public static RouteHandlerBuilder EmitsVersion(
        this RouteHandlerBuilder builder, EntityKind kind, string routeParameter) =>
        builder.AddEndpointFilter(new VersionHeaderFilter(kind, routeParameter));
}

/// <summary>
/// Sets <c>ETag</c> on a successful read to the resource's concurrency stamp - the same value
/// <see cref="IfMatchFilter"/> compares against, so what a client reads is what it can send back.
/// </summary>
public sealed class VersionHeaderFilter : IEndpointFilter
{
    private readonly EntityKind _kind;
    private readonly string _routeParameter;

    public VersionHeaderFilter(EntityKind kind, string routeParameter)
    {
        _kind = kind;
        _routeParameter = routeParameter;
    }

    public async ValueTask<object?> InvokeAsync(
        EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var result = await next(context);

        var http = context.HttpContext;

        // Only on a read that succeeded. A 404 or a 403 has no version to report, and putting one
        // on a refusal would say the resource exists.
        if (http.Response.StatusCode is < 200 or >= 300) return result;

        if (http.Request.RouteValues[_routeParameter]?.ToString() is not { } raw
            || !Guid.TryParse(raw, out var id))
            return result;

        var versions = http.RequestServices.GetRequiredService<IEntityVersions>();
        var current = await versions.Current(_kind, id, http.RequestAborted);

        if (current is not null) http.Response.Headers.ETag = current;

        return result;
    }
}
