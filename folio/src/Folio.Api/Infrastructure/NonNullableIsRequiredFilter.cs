using Microsoft.OpenApi.Models;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace Folio.Api.Infrastructure;

/// <summary>
/// A property the C# says cannot be null is one the contract says is required.
///
/// <para>Every DTO already states this precisely - <c>string FullName</c> beside
/// <c>string? Headline</c> - and Swashbuckle threw the distinction away: with nothing told, every
/// property came out optional and nullable, so a generated client saw <c>fullName?: string |
/// null</c> for a value the server never omits. The front end then either guards against a null
/// that cannot happen on every line, or casts it away and learns nothing from the types.</para>
///
/// <para><c>SupportNonNullableReferenceTypes</c> keeps the nullability; this keeps the presence.
/// Together they make the contract as exact as the record it was generated from, which is the
/// only reason to generate it.</para>
/// </summary>
public sealed class NonNullableIsRequiredFilter : ISchemaFilter
{
    public void Apply(OpenApiSchema schema, SchemaFilterContext context)
    {
        if (schema.Properties is null || schema.Properties.Count == 0) return;

        foreach (var (name, property) in schema.Properties)
        {
            // Nullable is what the reference-type support set from the annotations; a value type
            // arrives here non-nullable unless it was declared Nullable<T>. Either way the answer
            // is the same question: could the server leave this out?
            if (!property.Nullable)
                schema.Required.Add(name);
        }
    }
}
