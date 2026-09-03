using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Folio.Domain.Common;

namespace Folio.Api.Common;

/// <summary>
/// Conditional responses for public reads. The ETag is a hash of the payload, so a portfolio
/// that has not changed answers 304 with an empty body — the cheapest possible response, and
/// the one a CDN and a browser both understand without extra configuration.
/// </summary>
public static class CachedResults
{
    /// <summary>
    /// <c>JsonSerializerDefaults.Web</c>, matching what <c>Results.Ok</c> uses everywhere else.
    ///
    /// <para>A bare <c>new JsonSerializerOptions()</c> is <c>General</c>, which serialises
    /// PascalCase - so every cached public response used to disagree with every uncached one
    /// about the shape of its own field names. A client reading the portfolio would have got
    /// <c>Slug</c> from one route and <c>slug</c> from the next, and the endpoint most likely to
    /// be consumed by somebody else's code was the one that differed.</para>
    /// </summary>
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() }
    };

    public static IResult Public<T>(HttpContext http, Result<T> result, int maxAgeSeconds = 60)
    {
        if (result.IsFailure) return ApiResults.Problem(result.Error);

        var payload = JsonSerializer.SerializeToUtf8Bytes(result.Value, Options);
        var etag = $"\"{Convert.ToHexString(SHA256.HashData(payload))[..32]}\"";

        http.Response.Headers.CacheControl = $"public, max-age={maxAgeSeconds}, stale-while-revalidate=300";
        http.Response.Headers.ETag = etag;
        http.Response.Headers.Vary = "Accept-Encoding";

        var requested = http.Request.Headers.IfNoneMatch.ToString();
        if (!string.IsNullOrEmpty(requested) && requested.Split(',').Any(t => t.Trim() == etag))
            return Results.StatusCode(StatusCodes.Status304NotModified);

        return Results.Bytes(payload, "application/json");
    }
}
