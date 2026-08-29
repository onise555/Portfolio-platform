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

            // Declaring 401/403 and enforcing them are the same statement, so they are made the
            // same act: a group that documents the owner contract cannot then forget to require
            // it. Guarded() remains the second layer — the framework answers "who are you", the
            // domain answers "is this yours". An endpoint that genuinely accepts an anonymous
            // caller opts out with AllowAnonymous, which is visible at the call site rather than
            // implied by its absence.
            builder.RequireAuthorization();
        }

        return builder;
    }

    private static ProducesResponseTypeAttribute Problem(int statusCode) =>
        new(typeof(ProblemDetails), statusCode);
}
