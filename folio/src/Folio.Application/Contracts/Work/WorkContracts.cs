namespace Folio.Application.Contracts;

/// <summary>
/// <paramref name="OgImageId"/> is the picture a shared link shows. Null means the page named
/// none and the site default applies - which is the reader's decision to make, not this DTO's.
/// </summary>
public sealed record SeoDto(string? MetaTitle, string? MetaDescription, Guid? OgImageId = null);

/// <summary>
/// A card in a list. <c>Kind</c> became <c>Facets</c> and <c>Disciplines</c>: a card now says what
/// the work contains and whose work it is, which is two answers where there used to be one.
/// </summary>
/// <summary>
/// What an <c>&lt;img&gt;</c> needs, resolved. The list used to hand a card the cover's id and
/// nothing else, and a visitor cannot turn an id into a file - the media library is the owner's,
/// and the file route is keyed by storage key. So the public page named its images and could
/// not show one. Width and height ride along because the design system asks for them on every
/// image, so nothing shifts when it loads; the placeholder covers the moment before it does.
/// </summary>
/// <para><c>Variants</c> are the renditions the media pipeline made - the same shape a media
/// reference carries - so a card can write a <c>srcset</c> and a phone stops downloading the
/// full-size original. Empty while the renditions are still being made, or for a format that has
/// none; the original at <c>Url</c> is always there.</para>
public sealed record CoverImageDto(
    Guid Id, string StorageKey, string? AltText, int? Width, int? Height, string? Placeholder,
    IReadOnlyList<MediaVariantRefDto>? Variants = null)
{
    /// <summary>A cover from a resolved media reference, which already carries its renditions.</summary>
    public static CoverImageDto From(MediaRefDto media) =>
        new(media.Id, media.Url["/media/".Length..], media.AltText, media.Width, media.Height,
            media.Placeholder, media.Variants);

    /// <summary>A cover from a list row, its renditions turned into served addresses.</summary>
    public static CoverImageDto From(Abstractions.CoverImageRow row) =>
        new(row.Id, row.StorageKey, row.AltText, row.Width, row.Height, row.Placeholder,
            (row.Variants ?? []).Select(v => new MediaVariantRefDto(v.Format, v.Width, $"/media/{v.StorageKey}")).ToList());

    /// <summary>Where the bytes are. The file route is outside /api/v1 and keyed by storage key.</summary>
    public string Url => $"/media/{StorageKey}";
}

/// <remarks>Not sealed: the owner's list answers <see cref="OwnerWorkItemSummaryDto"/>, which is
/// this card and the fields only the owner reads, so the public contract stays exactly as it was.</remarks>
public record WorkItemSummaryDto(
    Guid Id, IReadOnlyList<string> Facets, IReadOnlyList<Guid> DisciplineIds,
    string Title, string Summary, string Slug,
    Guid? CoverImageId, CoverImageDto? CoverImage, string State, DateTimeOffset? PublishedAt,
    DateOnly Start, DateOnly? End,
    string PrimaryLanguage,
    // When it went to the bin, and null while it is live. The bin listing is the only place this
    // is ever not null, and it is the whole reason that listing is usable: "which of these did I
    // delete yesterday" is the question somebody restoring is actually asking.
    DateTimeOffset? DeletedAt = null,
    // The tags, so an index can show them and narrow by one without a request per card. The
    // list route already filters by tag; the row it answered with did not say which tags a
    // piece had, so a reader could narrow and never see why a piece was in the result.
    IReadOnlyList<Guid>? TagIds = null,
    // Up to three facts a card can say - "Unity 6 · Web, Windows · 15 minutes" - chosen on the
    // server from the facets (WorkFacts), because the summary carries no facet detail and a
    // card should not need a second request to say what a piece is. UI-PLAN §6.6.
    IReadOnlyList<string>? Facts = null,
    // When a draft will publish itself. Only the owner's list ever carries one: publishing clears
    // it, and the public lists hold nothing that is not already published.
    DateTimeOffset? ScheduledPublishAt = null,
    // What the card leads with - a film's clip with its poster, else the image - so a hero can
    // play the lead clip without a request per piece. Filled by the paged lists (public and the
    // owner's); null on lists built from single pieces, and when the piece has no image at all.
    LeadMediaDto? LeadMedia = null);

/// <summary>
/// One work item in full.
///
/// <para>The twelve trailing fields this record used to carry - repository, live url, video,
/// duration, role, discipline, gallery, client, tools - were three kinds' worth of shape flattened
/// into one DTO, where at most one group was ever populated and a reader had to know the Kind to
/// tell which. They are one list of facets now, each carrying its own shape, and the reader is
/// told which by the facet's own type.</para>
/// </summary>
public sealed record WorkItemDto(
    Guid Id, Guid PortfolioId, string Title, string Summary, string Slug,
    Guid? CoverImageId, string State, DateTimeOffset? PublishedAt,
    DateOnly Start, DateOnly? End,
    SeoDto Seo,
    LayoutSpecDto? CustomLayout,
    IReadOnlyList<BlockDto> Blocks,
    IReadOnlyList<Guid> TagIds,
    IReadOnlyList<Guid> DisciplineIds,
    IReadOnlyList<FacetDto> Facets,
    IReadOnlyList<AwardDto> Awards,
    // Every asset the ids in this item point at - cover, og:image, media and comparison
    // blocks, a film's video and poster, a gallery, a game's clips, provenance references and
    // outputs - resolved once. See MediaRefDto.
    IReadOnlyList<MediaRefDto> Media,
    // The language Title and Summary are written in, which decides the item's hreflang and which
    // language it will refuse a translation into.
    string PrimaryLanguage,
    // Set by SchedulePublish, stored, and acted on by ScheduledPublisher - and readable by
    // nobody, so an owner who scheduled a publication could not see that they had. Always null
    // on a published item: Publish clears it, by hand or on schedule.
    DateTimeOffset? ScheduledPublishAt = null,
    // The language this read's title and summary are in: the translation asked for, or the
    // primary language when there is none. The blocks stay in PrimaryLanguage.
    string? Language = null,
    // Every language the piece has a translation in, so a page can write an hreflang alternate
    // for each address that really answers in another language - and none for one that falls back.
    IReadOnlyList<string>? Translations = null,
    // A draft handed over as ready for the owner, and by whom (docs/ROLES.md). The owner's read
    // only; null on every public one.
    DateTimeOffset? ReadyAt = null,
    Guid? ReadyById = null);

/// <summary>
/// A card in the owner's own list: the public card, and what only the owner's screens read.
///
/// <para><c>Seo</c> is the piece's SEO record, the same shape <c>WorkItemDto.Seo</c> has. The
/// per-piece SEO screen lists every piece with its title and description, and the only way to
/// get forty SEO records was to read the whole portfolio export. A derived type rather than a
/// field on the card, so the public list's contract does not grow a field it would always send
/// as null.</para>
/// </summary>
public sealed record OwnerWorkItemSummaryDto : WorkItemSummaryDto
{
    public OwnerWorkItemSummaryDto(WorkItemSummaryDto card, SeoDto seo, IReadOnlyList<string>? translations = null,
        DateTimeOffset? updatedAt = null)
        : base(card)
    {
        Seo = seo;
        Translations = translations ?? [];
        UpdatedAt = updatedAt;
    }

    public SeoDto Seo { get; init; }

    /// <summary>
    /// The languages the piece is translated into, beside its own: what the translations screen
    /// lists per piece, which it had to read one piece at a time to learn.
    /// </summary>
    public IReadOnlyList<string> Translations { get; init; }

    /// <summary>
    /// When the piece last changed - an edit, a publish, a cover - for the owner's lists
    /// ("updated yesterday"). The owner's only: the public card has no use for it.
    /// </summary>
    public DateTimeOffset? UpdatedAt { get; init; }

    /// <summary>A draft handed over as ready (docs/ROLES.md): when, and by which account.</summary>
    public DateTimeOffset? ReadyAt { get; init; }

    /// <summary>Who handed it over. See <see cref="ReadyAt"/>.</summary>
    public Guid? ReadyById { get; init; }
}
