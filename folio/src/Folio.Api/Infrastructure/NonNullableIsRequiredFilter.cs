using System.Reflection;
using Microsoft.OpenApi.Models;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace Folio.Api.Infrastructure;

/// <summary>
/// A property the C# says cannot be null is one the contract says is required - and one the C#
/// says can be null is one the contract says so about, whatever its type.
///
/// <para>Every DTO already states this precisely - <c>string FullName</c> beside
/// <c>string? Headline</c> - and Swashbuckle threw the distinction away: with nothing told, every
/// property came out optional and nullable, so a generated client saw <c>fullName?: string |
/// null</c> for a value the server never omits. The front end then either guards against a null
/// that cannot happen on every line, or casts it away and learns nothing from the types.</para>
///
/// <para><c>SupportNonNullableReferenceTypes</c> keeps the nullability for strings and lists.
/// It cannot for a property whose type is another schema: that comes out as a bare
/// <c>$ref</c>, which OpenAPI 3.0 forbids from carrying <c>nullable</c>, so <c>LayoutSpecDto?
/// Layout</c> arrived as required and non-null. The first version of this filter then marked it
/// required, the generated client believed it, and the first component to read a section
/// failed to compile against a layout the server had never sent. So the nullability is read
/// from the member itself here, and a nullable reference to another schema is written the one
/// way 3.0 allows: <c>allOf: [$ref]</c> with <c>nullable: true</c> beside it.</para>
/// </summary>
public sealed class NonNullableIsRequiredFilter : ISchemaFilter
{
    public void Apply(OpenApiSchema schema, SchemaFilterContext context)
    {
        if (schema.Properties is null || schema.Properties.Count == 0) return;

        // Per call: the context is documented as not thread-safe, and the document is built on
        // whichever request asks for it first.
        var nullability = new NullabilityInfoContext();

        var members = context.Type
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .GroupBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        foreach (var name in schema.Properties.Keys.ToList())
        {
            var property = schema.Properties[name];

            // The member decides. A property the reflection cannot find - a computed one, or a
            // name the serializer changed - keeps what Swashbuckle said about it.
            var nullable = members.TryGetValue(name, out var member) ? IsNullable(nullability, member) : property.Nullable;

            if (!nullable)
            {
                schema.Required.Add(name);
                continue;
            }

            if (property.Reference is not null)
            {
                // A bare $ref cannot say nullable; this can.
                schema.Properties[name] = new OpenApiSchema
                {
                    AllOf = { new OpenApiSchema { Reference = property.Reference } },
                    Nullable = true
                };
            }
            else
            {
                property.Nullable = true;
            }
        }
    }

    private static bool IsNullable(NullabilityInfoContext nullability, PropertyInfo member)
    {
        if (Nullable.GetUnderlyingType(member.PropertyType) is not null) return true;
        if (member.PropertyType.IsValueType) return false;

        return nullability.Create(member).ReadState == NullabilityState.Nullable;
    }
}
