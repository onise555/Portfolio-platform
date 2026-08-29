using Folio.Domain.Common;

namespace Folio.Application.Common;

public static class Mapping
{
    /// <summary>
    /// Projects a request collection through a domain factory, stopping at the first failure
    /// so the caller sees the actual invariant that was violated rather than a generic message.
    /// </summary>
    public static Result<List<TDomain>> All<TDto, TDomain>(
        IReadOnlyList<TDto>? items, Func<TDto, Result<TDomain>> factory)
    {
        var source = items ?? Array.Empty<TDto>();
        var mapped = new List<TDomain>(source.Count);

        foreach (var item in source)
        {
            var result = factory(item);
            if (result.IsFailure) return Result<List<TDomain>>.Fail(result.Error);
            mapped.Add(result.Value);
        }

        return Result<List<TDomain>>.Ok(mapped);
    }

    public static Result<TEnum> ToEnum<TEnum>(string? value, string errorCode) where TEnum : struct, Enum =>
        System.Enum.TryParse<TEnum>(value, ignoreCase: true, out var parsed)
            ? Result<TEnum>.Ok(parsed)
            : Result<TEnum>.Fail(new Error(errorCode, $"Invalid value '{value}' for {typeof(TEnum).Name}."));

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
