using Folio.Application.Abstractions;
using Folio.Application.Contracts;
using Folio.Domain.Common;
using Folio.Domain.Media;
using Folio.Domain.Work;
using Folio.Domain.Work.Facets;

namespace Folio.Application.Common;

/// <summary>
/// Pieces as the cards a reader's page draws, built from the aggregates - the same card the
/// public list answers from its SQL row: the cover, the lead (a film's clip, else its poster,
/// else the cover), the facts with the stack named, and the title and summary in the language
/// the reader asked for.
///
/// <para>The share page and a throughline's evidence read aggregates rather than list rows, and
/// built thinner cards from them: no clip on a film's card, the stack missing from the facts,
/// and the English title under a Georgian page. One builder, so the three lists cannot drift
/// from each other again.</para>
/// </summary>
public static class WorkCards
{
    /// <summary>
    /// One read of the assets behind every card's cover and lead and one of the technology
    /// names, then a card per piece from them.
    /// </summary>
    public static async Task<Func<WorkItem, WorkItemSummaryDto>> For(
        IReadOnlyCollection<WorkItem> items, IMediaAssetRepository media, ITechnologyRepository technologies,
        string? language, CancellationToken ct)
    {
        var wanted = items.SelectMany(w => LeadMedia.Candidates(w.Facets, w.CoverImage)).Distinct().ToList();
        var assets = wanted.Count == 0
            ? new Dictionary<MediaId, MediaAsset>()
            : (await media.GetByIds(wanted, ct)).ToDictionary(a => a.Id);

        var names = await TechnologyNames.For(technologies,
            items.SelectMany(w => w.Facets.OfType<CodeFacet>().SelectMany(c => c.TechStack)), ct);

        return w =>
        {
            var text = w.InLanguage(language);
            var cover = w.CoverImage is { } c && assets.TryGetValue(c, out var asset)
                ? CoverImageDto.From(MediaRefs.From(asset))
                : null;

            return WorkItemProjection.ToSummary(w, cover, id => names.TryGetValue(id.Value, out var n) ? n : null) with
            {
                Title = text.Title,
                Summary = text.Summary,
                PrimaryLanguage = text.Language,
                LeadMedia = LeadMedia.Choose(w.Facets, w.CoverImage, assets),
            };
        };
    }
}
