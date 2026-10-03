using System.Text.Json;
using System.Text.Json.Nodes;
using Folio.Domain.Composition;
using Folio.Domain.Sharing;
using Microsoft.OpenApi;
using Microsoft.OpenApi.Models;
using Microsoft.OpenApi.Writers;
using Swashbuckle.AspNetCore.Swagger;

namespace Folio.Api.Infrastructure;

/// <summary>
/// The composition language - LayoutSpec, MotionSpec, StyleSpec, LensSpec, BlockStyle - as one
/// JSON Schema document, for the editor SPEC §2.5 describes: Monaco with a schema gives
/// autocomplete on every property and validation while typing, which is the whole editor at
/// a tenth of the cost of a GUI.
///
/// <para>Derived from the served OpenAPI document rather than written by hand, so it cannot
/// drift from the contract; what OpenAPI cannot say is added here, which is the one thing an
/// editor most wants: the enum values. The DTOs carry those as strings (the mapper parses
/// them), so each known property is given the domain enum's names as its <c>enum</c>.</para>
/// </summary>
public sealed class CompositionSchema
{
    private static readonly string[] Roots =
        ["LayoutSpecDto", "MotionSpecDto", "StyleSpecDto", "LensSpecDto", "BlockStyleDto"];

    /// <summary>Property → enum, keyed "Schema.property". Every string-typed choice in the language.</summary>
    private static readonly Dictionary<string, Type> Enums = new(StringComparer.Ordinal)
    {
        ["LayoutSpecDto.primitive"] = typeof(LayoutPrimitive),
        ["CarouselSpecDto.axis"] = typeof(CarouselAxis),
        ["CarouselSpecDto.snapAlign"] = typeof(SnapAlign),
        ["ResponsiveOverrideDto.breakpoint"] = typeof(Breakpoint),
        ["MotionSpecDto.trigger"] = typeof(MotionTrigger),
        ["MotionTrackDto.property"] = typeof(AnimatableProperty),
        ["EasingDto.kind"] = typeof(EasingKind),
        ["StaggerDto.from"] = typeof(StaggerFrom),
        ["StaggerDto.order"] = typeof(StaggerOrder),
        ["StyleSpecDto.tag"] = typeof(SemanticTag),
        ["StyleSpecDto.textRole"] = typeof(ColorRole),
        ["StyleSpecDto.backgroundRole"] = typeof(ColorRole),
        ["StyleSpecDto.align"] = typeof(Alignment),
        ["BlockStyleDto.variant"] = typeof(BlockVariant),
        ["BlockStyleDto.emphasis"] = typeof(Emphasis),
        ["LensSpecDto.emphasis"] = typeof(Emphasis),
        ["LensSpecDto.visibleTo"] = typeof(AudienceLens),
    };

    private readonly Lazy<string> _document;

    public CompositionSchema(ISwaggerProvider swagger) =>
        _document = new Lazy<string>(() => Build(swagger.GetSwagger("v1")));

    public string Document => _document.Value;

    private static string Build(OpenApiDocument document)
    {
        var defs = new JsonObject();
        var queue = new Queue<string>(Roots);
        var seen = new HashSet<string>(StringComparer.Ordinal);

        while (queue.TryDequeue(out var name))
        {
            if (!seen.Add(name)) continue;
            if (!document.Components.Schemas.TryGetValue(name, out var schema))
                throw new InvalidOperationException($"The OpenAPI document has no schema named {name}.");

            var node = ToJson(schema);
            foreach (var referenced in ReferencedSchemas(node)) queue.Enqueue(referenced);
            AddEnums(name, node);
            defs[name] = node;
        }

        var root = new JsonObject
        {
            ["$schema"] = "https://json-schema.org/draft/2020-12/schema",
            ["$id"] = "https://folio.local/schemas/composition",
            ["title"] = "Folio composition",
            ["description"] = "The layout, motion, style and lens specifications a section or a block carries. "
                              + "Reference one of $defs as the schema for the field being edited.",
            ["$defs"] = defs,
            ["oneOf"] = new JsonArray(Roots.Select(r => (JsonNode)new JsonObject { ["$ref"] = $"#/$defs/{r}" }).ToArray()),
        };

        return root.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
    }

    private static JsonObject ToJson(OpenApiSchema schema)
    {
        using var text = new StringWriter();
        var writer = new OpenApiJsonWriter(text);
        schema.SerializeAsV3WithoutReference(writer);
        writer.Flush();
        var node = JsonNode.Parse(text.ToString())!.AsObject();
        RewriteRefs(node);
        return node;
    }

    /// <summary>OpenAPI points at #/components/schemas/X; JSON Schema's own place is #/$defs/X.</summary>
    private static void RewriteRefs(JsonNode node)
    {
        switch (node)
        {
            case JsonObject o:
                foreach (var (key, value) in o.ToList())
                {
                    if (key == "$ref" && value is JsonValue v && v.TryGetValue<string>(out var reference)
                        && reference.StartsWith("#/components/schemas/", StringComparison.Ordinal))
                        o[key] = "#/$defs/" + reference["#/components/schemas/".Length..];
                    else if (key == "nullable")
                        o.Remove(key); // OpenAPI 3.0 only; the type union below says it in JSON Schema terms
                    else if (value is not null)
                        RewriteRefs(value);
                }
                break;
            case JsonArray a:
                foreach (var item in a) if (item is not null) RewriteRefs(item);
                break;
        }
    }

    private static IEnumerable<string> ReferencedSchemas(JsonNode node)
    {
        switch (node)
        {
            case JsonObject o:
                foreach (var (key, value) in o)
                {
                    if (key == "$ref" && value is JsonValue v && v.TryGetValue<string>(out var reference)
                        && reference.StartsWith("#/$defs/", StringComparison.Ordinal))
                        yield return reference["#/$defs/".Length..];
                    else if (value is not null)
                        foreach (var inner in ReferencedSchemas(value)) yield return inner;
                }
                break;
            case JsonArray a:
                foreach (var item in a)
                    if (item is not null)
                        foreach (var inner in ReferencedSchemas(item)) yield return inner;
                break;
        }
    }

    private static void AddEnums(string schemaName, JsonObject schema)
    {
        if (schema["properties"] is not JsonObject properties) return;
        foreach (var (property, type) in Enums)
        {
            var dot = property.IndexOf('.');
            if (property[..dot] != schemaName) continue;
            var field = property[(dot + 1)..];
            if (properties[field] is not JsonObject target) continue;

            var names = new JsonArray(Enum.GetNames(type).Select(n => (JsonNode)n).ToArray());
            // visibleTo is a list of lenses: the enum belongs on its items.
            if (target["items"] is JsonObject items) items["enum"] = names;
            else target["enum"] = names;
        }
    }
}
