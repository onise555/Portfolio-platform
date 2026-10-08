using Folio.Domain.Common;
using Folio.Domain.Media;
using Folio.Domain.Work.Facets;

namespace Folio.Application.Contracts;

/// <summary>
/// What a card leads with, resolved: a clip when the piece is a film with one, its image
/// otherwise.
///
/// <para><c>Kind</c> is Video or Image. <c>Media</c> is the clip or the image as a full media
/// reference - url, size, placeholder and renditions - so a hero can play the lead clip without a
/// request per piece. <c>Poster</c> is what shows before a clip plays: the film's own poster, or
/// the cover when the film has none; null for an image.</para>
/// </summary>
public sealed record LeadMediaDto(string Kind, MediaRefDto Media, MediaRefDto? Poster = null);

public static class LeadMedia
{
    /// <summary>Every media id a card's lead could need, so a list resolves them in one read.</summary>
    public static IEnumerable<MediaId> Candidates(IEnumerable<WorkFacet> facets, MediaId? cover)
    {
        var film = facets.OfType<FilmFacet>().FirstOrDefault();
        if (film?.Video is { } video) yield return video;
        if (film?.Poster is { } poster) yield return poster;
        if (cover is { } image) yield return image;
    }

    /// <summary>
    /// The film's video when it has one and the file is there; else the film's poster, else the
    /// cover, as an image; else nothing. An id whose asset is missing is skipped rather than
    /// answered as a broken reference.
    /// </summary>
    public static LeadMediaDto? Choose(
        IEnumerable<WorkFacet> facets, MediaId? cover, IReadOnlyDictionary<MediaId, MediaAsset> assets)
    {
        var film = facets.OfType<FilmFacet>().FirstOrDefault();

        MediaRefDto? Ref(MediaId? id) =>
            id is { } known && assets.TryGetValue(known, out var asset) ? MediaRefs.From(asset) : null;

        var poster = Ref(film?.Poster) ?? Ref(cover);

        if (Ref(film?.Video) is { } clip) return new LeadMediaDto("Video", clip, poster);
        return poster is null ? null : new LeadMediaDto("Image", poster);
    }
}
