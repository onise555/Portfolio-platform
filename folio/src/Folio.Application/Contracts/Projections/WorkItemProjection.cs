using Folio.Application.Abstractions;
using Folio.Domain.Common;
using Folio.Domain.Sharing;
using Folio.Domain.Work;

namespace Folio.Application.Contracts;

public static class WorkItemProjection
{
    /// <summary>From the light list row - no content blocks are loaded for a list view.</summary>
    public static WorkItemSummaryDto ToSummary(WorkItemListRow r) => ToSummary(r, null);

    /// <summary>
    /// A card in the language the reader asked for, falling back to the piece's own the way
    /// <c>WorkItem.InLanguage</c> does - title, summary and language together, never mixed.
    /// </summary>
    public static WorkItemSummaryDto ToSummary(WorkItemListRow r, string? language)
    {
        var code = (language ?? string.Empty).Trim().ToLowerInvariant();
        var match = code.Length == 0
            ? null
            : r.Translations?.FirstOrDefault(t => string.Equals(t.Language, code, StringComparison.Ordinal));

        return new(r.Id, r.Facets.Select(f => f.ToString()).ToList(), r.Disciplines,
            match?.Title ?? r.Title, match?.Summary ?? r.Summary, r.Slug,
            r.CoverImageId,
            r.CoverImage is { } c ? CoverImageDto.From(c) : null,
            r.State.ToString(), r.PublishedAt, r.Start, r.End, match?.Language ?? r.PrimaryLanguage,
            TagIds: r.Tags ?? [], Facts: r.Facts ?? [], ScheduledPublishAt: r.ScheduledPublishAt)
        {
            LeadMedia = r.Lead,
        };
    }

    // From the aggregate, which holds the cover's id and not the asset: the media library is a
    // different aggregate, and ARCHITECTURE 05 puts no reference across that boundary. The
    // listing above is the path a visitor's page takes, and it resolves the cover in SQL.
    public static WorkItemSummaryDto ToSummary(
        WorkItem w, CoverImageDto? cover = null, Func<TechnologyId, string?>? technologyName = null) =>
        new(w.Id.Value, w.Facets.Select(f => f.Kind.ToString()).ToList(),
            w.Disciplines.Select(d => d.Value).ToList(),
            w.Title, w.Summary, w.Slug.Value,
            w.CoverImage?.Value, cover, w.State.ToString(), w.PublishedAt, w.Period.Start, w.Period.End,
            w.PrimaryLanguage, w.DeletedAt, w.Tags.Select(t => t.Value).ToList(),
            WorkFacts.Describe(w.Facets, technologyName ?? (_ => null)),
            w.ScheduledPublishAt);

    /// <summary>
    /// The whole item. What used to be a switch over three subtypes, grafting a different set of
    /// fields onto the same DTO for each, is now one projection: the facets carry their own shape,
    /// so adding an eighth changes nothing here.
    /// </summary>
    /// <summary>
    /// The owner's own view: nothing withheld, because it is all theirs.
    /// </summary>
    /// <summary>The owner sees their own page whole, whoever it was written for.</summary>
    public static WorkItemDto ToOwnerDto(WorkItem w, IReadOnlyList<MediaRefDto>? media = null) =>
        ToDto(w, asOwner: true, media: media);

    /// <summary>
    /// What a visitor sees. The default, and deliberately the safe one: a provenance step marked
    /// private arrives without its prompt, negative prompt, seed or notes. A read path that
    /// forgets to say who is asking therefore under-discloses rather than leaking.
    /// </summary>
    /// <summary>
    /// <paramref name="language"/> picks which version of the title and summary to return. Null,
    /// and anything the item has no translation for, gives the language it was written in -
    /// <c>InLanguage</c> owns that fallback and returns the pair together, so a half-translated
    /// item can never show a Georgian title above an English summary.
    /// </summary>
    public static WorkItemDto ToDto(
        WorkItem w, bool asOwner = false, AudienceLens? lens = null, bool summarise = false,
        string? language = null, IReadOnlyList<MediaRefDto>? media = null) =>
        Build(w, w.InLanguage(language), asOwner, lens, summarise, media ?? []);

    private static WorkItemDto Build(
        WorkItem w, (string Title, string Summary, string Language) text,
        bool asOwner, AudienceLens? lens, bool summarise, IReadOnlyList<MediaRefDto> media) =>
        new(w.Id.Value, w.PortfolioId.Value, text.Title, text.Summary, w.Slug.Value,
            w.CoverImage?.Value, w.State.ToString(), w.PublishedAt, w.Period.Start, w.Period.End,
            new SeoDto(w.Seo.MetaTitle, w.Seo.MetaDescription, w.Seo.OgImage?.Value),
            CompositionMapper.FromDomain(w.CustomLayout),
            // Blocks carry the same lens as sections, and for the same reason: a decision log
            // that speaks to an engineer is noise to a recruiter reading for two minutes.
            // In the language the title was resolved to, so the case study under a Georgian
            // title is the Georgian one when it exists and the original when it does not.
            w.BlocksIn(text.Language)
                .Where(b => lens is not { } who || b.Style.Lens is null || b.Style.Lens.IsVisibleTo(who))
                .Select(BlockMapper.FromDomain)
                .ToList(),
            w.Tags.Select(t => t.Value).ToList(),
            w.Disciplines.Select(d => d.Value).ToList(),
            w.Facets.Select(f => FacetMapper.FromDomain(f, asOwner, summarise)).ToList(),
            w.Awards.Select(a => new AwardDto(a.Title, a.Issuer, a.ReceivedOn, a.Note, a.Url?.Value)).ToList(),
            media,
            w.PrimaryLanguage,
            w.ScheduledPublishAt,
            text.Language,
            w.Translations.Select(t => t.Language).OrderBy(l => l, StringComparer.Ordinal).ToList(),
            // The hand-over is the owner's business, never a visitor's.
            asOwner ? w.ReadyAt : null,
            asOwner ? w.ReadyBy?.Value : null);
}
