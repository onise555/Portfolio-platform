using Folio.Application.Abstractions;
using Folio.Domain.Common;
using Folio.Domain.Media;

namespace Folio.Application.Contracts;

/// <summary>
/// A media asset as a visitor needs it: an address, a kind, a size, an alt text, a placeholder.
///
/// <para>Every public response refers to media by id - <c>avatarId</c>, a certificate's
/// <c>imageId</c>, a film's <c>videoId</c> and <c>posterId</c>, a block's <c>mediaId</c>, a
/// panel's <c>imageId</c> - and the one route that resolved an id was the owner's. The cover
/// had been resolved inline (<see cref="CoverImageDto"/>) because a list was unusable without
/// it; everything else was left as a GUID, so a visitor could draw a case study's cover and
/// nothing else on the page. The ids stay, as the stable keys they are; each public response
/// now also carries a <c>media</c> list with one of these per id it mentions, resolved in one
/// query, so a renderer builds a map and never makes a second request.</para>
///
/// <para>Not <see cref="MediaAssetDto"/>: that one carries bytes, content type and the checksum,
/// which are the owner's concerns and not a page's.</para>
/// </summary>
public sealed record MediaRefDto(
    Guid Id, string Kind, string Url, string? AltText, int? Width, int? Height,
    string? Placeholder, decimal? FocalX, decimal? FocalY, int? DurationMs,
    IReadOnlyList<MediaVariantRefDto> Variants,
    // A video's still and its subtitle tracks, so a player has a picture before play and a
    // subtitles menu; null on anything that is not a video.
    string? PosterUrl = null, IReadOnlyList<CaptionRefDto>? Captions = null);

/// <summary>One subtitle track, as a &lt;track&gt; element needs it.</summary>
public sealed record CaptionRefDto(string Language, string Label, string Url);

/// <summary>One encoded size of an image, for a <c>srcset</c>.</summary>
public sealed record MediaVariantRefDto(string Format, int Width, string Url);

public static class MediaRefs
{
    public static MediaRefDto From(MediaAsset m) => new(
        m.Id.Value, m.Kind.ToString(), $"/media/{m.StorageKey}", m.AltText, m.Width, m.Height,
        m.Placeholder, m.FocalX, m.FocalY, m.DurationMs,
        m.Variants.Select(v => new MediaVariantRefDto(v.Format.ToString(), v.Width, $"/media/{v.StorageKey}")).ToList(),
        null,
        m.Kind == MediaKind.Video ? m.Captions.Select(c => new CaptionRefDto(c.Language, c.Label, $"/media/{c.StorageKey}")).ToList() : null);

    /// <summary>The assets behind a set of ids, in id order. An id nothing answers is left out.</summary>
    public static async Task<IReadOnlyList<MediaRefDto>> Resolve(
        IMediaAssetRepository media, IReadOnlySet<MediaId> ids, CancellationToken ct)
    {
        if (ids.Count == 0) return [];
        var assets = await media.GetByIds(ids.ToList(), ct);

        // A video's poster is another asset. One more read, only when a video names a still the
        // first read did not bring; the address is filled in, the id stays the page's key.
        var wanted = assets.Where(a => a.Poster is { } p && !ids.Contains(p)).Select(a => a.Poster!.Value).Distinct().ToList();
        var stills = wanted.Count == 0 ? new List<MediaAsset>() : (await media.GetByIds(wanted, ct)).ToList();
        var byId = assets.Concat(stills).GroupBy(a => a.Id).ToDictionary(g => g.Key, g => g.First());

        return assets
            .Select(a => a.Poster is { } p && byId.TryGetValue(p, out var still)
                ? From(a) with { PosterUrl = $"/media/{still.StorageKey}" }
                : From(a))
            .OrderBy(r => r.Id).ToList();
    }
}
