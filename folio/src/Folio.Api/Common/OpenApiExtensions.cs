using Microsoft.AspNetCore.Mvc;

namespace Folio.Api.Common;

public static class OpenApiExtensions
{
    /// <summary>
    /// Declares the shared error contract on a whole route group. Every Folio endpoint answers
    /// with ProblemDetails carrying a stable <c>code</c>, so documenting it once per group beats
    /// repeating it on eighty-seven endpoints — and beats leaving a consumer to guess.
    ///
    /// Uses <c>WithMetadata</c> rather than <c>ProducesProblem</c>: in .NET 8 the latter is
    /// defined only on <see cref="RouteHandlerBuilder"/>, so it cannot be applied to a group.
    /// </summary>
    public static TBuilder WithFolioProblems<TBuilder>(this TBuilder builder, bool ownerOnly = true)
        where TBuilder : IEndpointConventionBuilder
    {
        builder.WithMetadata(
            Problem(StatusCodes.Status400BadRequest),
            Problem(StatusCodes.Status404NotFound),
            Problem(StatusCodes.Status409Conflict),
            Problem(StatusCodes.Status500InternalServerError));

        if (ownerOnly)
        {
            builder.WithMetadata(
                Problem(StatusCodes.Status401Unauthorized),
                Problem(StatusCodes.Status403Forbidden));
        }

        return builder;
    }

    private static ProducesResponseTypeAttribute Problem(int statusCode) =>
        new(typeof(ProblemDetails), statusCode);
}
