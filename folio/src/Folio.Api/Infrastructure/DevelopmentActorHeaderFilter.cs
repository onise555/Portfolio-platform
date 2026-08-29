using Folio.Api.Common;
using Microsoft.OpenApi.Models;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace Folio.Api.Infrastructure;

/// <summary>
/// Adds the Development-only actor header to Swagger UI so owner endpoints are testable
/// before authentication exists. Registered only when the environment is Development.
/// </summary>
public sealed class DevelopmentActorHeaderFilter : IOperationFilter
{
    public void Apply(OpenApiOperation operation, OperationFilterContext context)
    {
        operation.Parameters ??= new List<OpenApiParameter>();
        operation.Parameters.Add(new OpenApiParameter
        {
            Name = HttpContextCurrentUser.DevelopmentActorHeader,
            In = ParameterLocation.Header,
            Required = false,
            Description = "Development only: the owner's user id, standing in for authentication.",
            Schema = new OpenApiSchema { Type = "string", Format = "uuid" }
        });
    }
}
