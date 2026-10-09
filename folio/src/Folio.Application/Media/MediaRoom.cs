using System.Globalization;
using Folio.Application.Abstractions;
using Folio.Domain.Common;

namespace Folio.Application.Media;

/// <summary>
/// How much one library may hold, set by whoever runs the site (<c>Media:LibraryLimitMegabytes</c>);
/// null when they set nothing, and then nothing is refused for room. The library's summary shows
/// it ("2.1 GB of 10 GB"), and every way a file comes in - an upload, the start of one in parts,
/// a replaced file, a registered one - is held to it, so the number the owner reads is the number
/// the server keeps.
/// </summary>
public sealed record MediaLibraryLimit(long? Bytes)
{
    public static readonly MediaLibraryLimit None = new((long?)null);
}

/// <summary>Whether a file fits in the library it is going into.</summary>
internal static class MediaRoom
{
    internal static Error Full(long limit, long used) => new Error("media.library_full",
        string.Create(CultureInfo.InvariantCulture,
            $"The library holds at most {Size(limit)} and {Size(used)} of it is in use. Delete files nothing uses, or ask whoever runs this site for more room."));

    /// <summary>
    /// Ok when <paramref name="adding"/> more bytes fit, <paramref name="freeing"/> leaving at the
    /// same time - the file a replacement takes the place of.
    /// </summary>
    internal static async Task<Result> Fits(IMediaAssetRepository media, MediaLibraryLimit? limit, UserId library,
        long adding, long freeing, CancellationToken ct)
    {
        if (limit?.Bytes is not { } most) return Result.Ok();
        var used = (await media.Weigh(library, ct)).Sum(w => w.Bytes);
        return used - freeing + adding <= most ? Result.Ok() : Result.Fail(Full(most, used));
    }

    /// <summary>"2.1 GB", "412 MB" - the way the library's own line says it.</summary>
    internal static string Size(long bytes) => bytes >= 1024L * 1024 * 1024
        ? string.Create(CultureInfo.InvariantCulture, $"{bytes / (1024d * 1024 * 1024):0.#} GB")
        : string.Create(CultureInfo.InvariantCulture, $"{bytes / (1024d * 1024):0.#} MB");
}
