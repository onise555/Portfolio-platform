using System.Text.Json;

namespace Folio.Application.Assistant.Tools;

/// <summary>
/// The arguments a proposal carries, as the loosely typed JSON object they are. A model, a
/// visitor and a regex all produce them; none can be trusted to spell a field the same way,
/// so every read is by name, case-insensitively, and absent means null.
/// </summary>
public sealed class ToolArguments
{
    private readonly JsonElement _root;

    private ToolArguments(JsonElement root) => _root = root;

    public static ToolArguments Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new ToolArguments(default);
        try
        {
            using var document = JsonDocument.Parse(json);
            return new ToolArguments(document.RootElement.Clone());
        }
        catch (JsonException)
        {
            return new ToolArguments(default);
        }
    }

    public string? Text(string name)
    {
        var element = Find(name);
        return element.ValueKind switch
        {
            JsonValueKind.String => element.GetString(),
            JsonValueKind.Number => element.GetRawText(),
            _ => null,
        };
    }

    public int? WholeNumber(string name)
    {
        var element = Find(name);
        if (element.ValueKind == JsonValueKind.Number && element.TryGetInt32(out var n)) return n;
        if (element.ValueKind == JsonValueKind.String && int.TryParse(element.GetString(), out var parsed)) return parsed;
        return null;
    }

    public IReadOnlyList<string> Strings(string name)
    {
        var element = Find(name);
        return element.ValueKind switch
        {
            JsonValueKind.Array => element.EnumerateArray()
                .Where(e => e.ValueKind == JsonValueKind.String)
                .Select(e => e.GetString()!)
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .ToList(),
            JsonValueKind.String => (element.GetString() ?? string.Empty)
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
            _ => Array.Empty<string>(),
        };
    }

    private JsonElement Find(string name)
    {
        if (_root.ValueKind != JsonValueKind.Object) return default;
        foreach (var property in _root.EnumerateObject())
            if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
                return property.Value;
        return default;
    }
}
