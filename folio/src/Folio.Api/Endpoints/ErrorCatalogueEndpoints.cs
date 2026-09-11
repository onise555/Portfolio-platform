using Folio.Api.Common;
using Folio.Application.Common;
using Folio.Domain.Common;

namespace Folio.Api.Endpoints;

public static class ErrorCatalogueEndpoints
{
    /// <summary>
    /// The error contract, published.
    ///
    /// <para>ARCHITECTURE 11 asks for this and gives the argument: the front end branches on
    /// <c>code</c>, so the codes <em>are</em> a contract, and a contract nobody can read is a
    /// contract nobody can hold you to. Everything else in that section was built - the status map
    /// derives from the code's suffix, the codes are asserted to be a lower-case dotted pair, and
    /// two documents count them - and the list itself was reachable only by grepping the source.
    /// A client cannot grep the source.</para>
    ///
    /// <para>Anonymous, cached, and version-stable. It describes the shape of every failure the
    /// API can return, which is not privileged information: a caller learns nothing from the list
    /// that they would not learn by making the request and reading the answer.</para>
    /// </summary>
    public static IEndpointRouteBuilder MapErrorCatalogue(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/errors", (HttpContext http) =>
        {
            // Statuses come from the same function that answers a real request, never from a
            // second table - a copy would disagree with the code the first time a suffix is added.
            var catalogue = ErrorCatalogue.All
                .Select(e =>
                {
                    var (status, title) = ApiResults.Describe(e.Code);
                    var dot = e.Code.IndexOf('.');

                    return new ErrorCatalogueEntry(
                        e.Code,
                        dot > 0 ? e.Code[..dot] : e.Code,
                        dot >= 0 && dot < e.Code.Length - 1 ? e.Code[(dot + 1)..] : e.Code,
                        status,
                        title,
                        e.Message);
                })
                .OrderBy(e => e.Code, StringComparer.Ordinal)
                .ToList();

            // The catalogue changes when the code does, which is at deploy time, so it is cached
            // for an hour rather than the minute a content read gets.
            return CachedResults.Public(http, Result<IReadOnlyList<ErrorCatalogueEntry>>.Ok(catalogue), 3600);
        })
            .WithTags("Errors")
            .WithName("GetErrorCatalogue")
            .Produces<IReadOnlyList<ErrorCatalogueEntry>>(StatusCodes.Status200OK)
            .WithSummary("Every error code the API can answer with, its HTTP status and its "
                         + "meaning. The codes are a contract; this is where it is published.")
            .WithFolioProblems(ownerOnly: false);

        return app;
    }
}

/// <summary>
/// <paramref name="Module"/> and <paramref name="Reason"/> are the code split at its dot, because
/// that split is the convention doing the work: the reason's suffix decides the status, so a
/// client that groups by module or switches on reason is reading the same structure the server
/// uses rather than parsing a string and hoping.
/// </summary>
public sealed record ErrorCatalogueEntry(
    string Code, string Module, string Reason, int Status, string Title, string Message);
