using Folio.Domain.Common;

namespace Folio.Application.Common;

public static class Mapping
{
    /// <summary>
    /// Projects a request collection through a domain factory, stopping at the first failure
    /// so the caller sees the actual invariant that was violated rather than a generic message.
    /// </summary>
    /// <summary>
    /// Maps a list of payload objects, stopping at the first one the domain refuses.
    ///
    /// <para>A null entry is refused here rather than handed to the factory. Every collection on
    /// these requests is declared with non-nullable elements and System.Text.Json does not enforce
    /// that: <c>{"entries":[null]}</c> deserialises to a list holding one null, the factory
    /// dereferences it, and the caller gets a 500 with a trace id. Nine endpoints did this - every
    /// list the API accepts - because they all pass through here, which is also why one guard
    /// fixes all nine.</para>
    ///
    /// <para>A body in the wrong shape is a mistake worth naming. It is also the shape a
    /// half-written client sends: an editor that renders an empty row and posts it before the
    /// person has typed anything.</para>
    /// </summary>
    public static Result<List<TDomain>> All<TDto, TDomain>(
        IReadOnlyList<TDto>? items, Func<TDto, Result<TDomain>> factory)
    {
        var source = items ?? Array.Empty<TDto>();
        var mapped = new List<TDomain>(source.Count);

        for (var i = 0; i < source.Count; i++)
        {
            var item = source[i];

            if (item is null)
                return Result<List<TDomain>>.Fail(new Error("request.null_entry",
                    $"Entry {i + 1} of the list is empty; send every entry as an object."));

            var result = factory(item);
            if (result.IsFailure) return Result<List<TDomain>>.Fail(result.Error);
            mapped.Add(result.Value);
        }

        return Result<List<TDomain>>.Ok(mapped);
    }

    /// <summary>
    /// A name off the wire as one of an enum's members. The refusal names what was sent and the
    /// values that would have been taken, because "invalid value" alone leaves the caller to find
    /// the list - and /api/v1/public/enums is where it is for a client that wants all of them.
    ///
    /// <para>A number is refused as well as a name nobody defined: Enum.TryParse takes "7" for any
    /// enum, and an owner's page set to a value the enum does not have is the kind of row that
    /// later throws on the way out.</para>
    /// </summary>
    public static Result<TEnum> ToEnum<TEnum>(string? value, string errorCode) where TEnum : struct, Enum =>
        IsName(value)
        && System.Enum.TryParse<TEnum>(value, ignoreCase: true, out var parsed)
        && System.Enum.IsDefined(parsed)
            ? Result<TEnum>.Ok(parsed)
            : Result<TEnum>.Fail(new Error(errorCode, string.IsNullOrWhiteSpace(value)
                ? $"A {typeof(TEnum).Name} is required; send one of {string.Join(", ", System.Enum.GetNames<TEnum>())}."
                : $"'{value}' is not one of the {typeof(TEnum).Name} values; send one of {string.Join(", ", System.Enum.GetNames<TEnum>())}."));

    private static bool IsName(string? value) => !string.IsNullOrWhiteSpace(value) && char.IsLetter(value.Trim()[0]);

    public static Result<TEnum?> ToOptionalEnum<TEnum>(string? value, string errorCode) where TEnum : struct, Enum
    {
        if (string.IsNullOrWhiteSpace(value)) return Result<TEnum?>.Ok(null);
        var parsed = ToEnum<TEnum>(value, errorCode);
        return parsed.IsFailure ? Result<TEnum?>.Fail(parsed.Error) : Result<TEnum?>.Ok(parsed.Value);
    }

    public static Result<TValue?> Optional<TValue>(string? raw, Func<string, Result<TValue>> factory)
        where TValue : class
    {
        if (string.IsNullOrWhiteSpace(raw)) return Result<TValue?>.Ok(null);

        var result = factory(raw);
        return result.IsFailure
            ? Result<TValue?>.Fail(result.Error)
            : Result<TValue?>.Ok(result.Value);
    }
}
