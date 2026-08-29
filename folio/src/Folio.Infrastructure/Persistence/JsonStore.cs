using System.Text.Json;
using System.Text.Json.Serialization;

namespace Folio.Infrastructure.Persistence;

/// <summary>
/// Single serialization policy for every JSON-backed column. Enums are written as
/// strings so a stored payload stays readable and survives enum reordering.
/// </summary>
public static class JsonStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() }
    };

    public static string Write<T>(T value) => JsonSerializer.Serialize(value, Options);

    public static string WriteObject(object value) => JsonSerializer.Serialize(value, value.GetType(), Options);

    public static T Read<T>(string json) =>
        JsonSerializer.Deserialize<T>(json, Options)
        ?? throw new InvalidOperationException($"Null JSON payload for {typeof(T).Name}.");
}
