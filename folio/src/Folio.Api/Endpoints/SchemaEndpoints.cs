using Folio.Api.Common;
using Folio.Api.Infrastructure;
using Folio.Application.Abstractions;

namespace Folio.Api.Endpoints;

public static class SchemaEndpoints
{
    public static IEndpointRouteBuilder MapSchemaEndpoints(this IEndpointRouteBuilder app)
    {
        // SPEC §2.5, §11: the composition language as JSON Schema for the Monaco editor. Owner
        // only, because it is the editor's reference and nothing a visitor renders.
        app.MapGet("/api/v1/schemas/composition", (ICurrentUser user, CompositionSchema schema) =>
                user.Guarded(_ => Task.FromResult(Results.Content(schema.Document, "application/schema+json"))))
            .WithTags("Schemas")
            .WithFolioProblems()
            .RequireAuthorization()
            .WithName("GetCompositionSchema")
            .Produces<string>(StatusCodes.Status200OK, "application/schema+json")
            .WithSummary("LayoutSpec, MotionSpec, StyleSpec, LensSpec and BlockStyle as one JSON Schema "
                         + "(draft 2020-12) with the enum values the editor needs for autocomplete. "
                         + "Derived from this API's own OpenAPI document, so it cannot drift from it.");
        return app;
    }
}
