using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;
using Folio.Domain.Work;
using Folio.Domain.Work.Facets;

namespace Folio.Application.Abstractions;

/// <summary>
/// Reads come in two shapes on purpose. Aggregate reads return the full object graph and are
/// tracked, because a command is about to mutate them. List reads return a light summary and
/// are untracked — a list view never needs a work item's content blocks, and loading the JSON
/// for every row is the difference between a fast page and a slow one.
/// </summary>
public interface IWorkItemRepository
{
    Task<WorkItem?> GetById(WorkItemId id, CancellationToken ct);
    Task<WorkItem?> GetBySlug(PortfolioId portfolioId, string slug, CancellationToken ct);
    Task<bool> SlugExists(PortfolioId portfolioId, string slug, CancellationToken ct);

    /// <summary>
    /// A page of rows. <paramref name="narrowing"/> is the owner's: a state and words, which the
    /// public lists never send.
    /// </summary>
    Task<Page<WorkItemListRow>> ListByPortfolio(
        PortfolioId portfolioId, WorkFilter filter, bool publishedOnly, PageRequest page, CancellationToken ct,
        WorkListNarrowing? narrowing = null);

    /// <summary>Unpaged, for cascade deletes and sitemap generation only.</summary>
    Task<IReadOnlyList<WorkItem>> ListAll(PortfolioId portfolioId, bool publishedOnly, CancellationToken ct);

    /// <summary>
    /// Every other published item in the portfolio, with how much each shares with the source.
    ///
    /// <para>Counted in SQL against the projection tables - that is what they are for. Doing it
    /// in memory would mean loading every work item and its JSON to answer a question that is
    /// asked at the bottom of every case study page.</para>
    /// </summary>
    Task<IReadOnlyList<RelatedCandidate>> FindRelated(
        PortfolioId portfolioId, WorkItemId sourceId, CancellationToken ct);

    /// <summary>
    /// One page of published work continuing from <paramref name="after"/>, plus whether more
    /// follows. Stable where offset paging is not: a publish mid-read cannot make the next page
    /// repeat or skip an item.
    /// </summary>
    Task<(IReadOnlyList<WorkItem> Items, bool HasMore)> ListAfter(
        PortfolioId portfolioId, WorkFilter filter, Common.WorkCursor? after, int size, CancellationToken ct);

    void Add(WorkItem item);
    void Remove(WorkItem item);
}

/// <summary>
/// A row of a work list: everything a card needs, nothing it does not.
///
/// <para><c>Kind</c> became <c>Facets</c> and <c>Disciplines</c>, because a card now says what an
/// item contains and whose work it is rather than which of three boxes it fell into. Both come
/// from the projection tables, so the list still costs one query and never touches the JSON.</para>
/// </summary>
/// <summary>
/// Reaching into the bin. Separate from <c>GetById</c> rather than a flag on it, so every caller
/// that wants a binned item has said so in the name of the method it called - which is the only
/// way a global query filter stays a safety net instead of becoming a thing people work around.
/// </summary>
public interface IBinnedWorkItems
{
    Task<Folio.Domain.Work.WorkItem?> GetById(Folio.Domain.Common.WorkItemId id, CancellationToken ct);

    /// <summary>
    /// A binned item by the address it had, for the public read that has to tell "taken down"
    /// from "never existed". Null when nothing in the bin answers to the slug.
    /// </summary>
    Task<Folio.Domain.Work.WorkItem?> GetBySlug(
        Folio.Domain.Common.PortfolioId portfolioId, string slug, CancellationToken ct);

    Task<IReadOnlyList<Folio.Domain.Work.WorkItem>> ListForPortfolio(
        Folio.Domain.Common.PortfolioId portfolioId, CancellationToken ct);
}

/// <summary>
/// A cover, resolved to what an <c>&lt;img&gt;</c> needs. Storage key rather than id, because the
/// file is served by key; width and height, because the design system asks for them on every
/// image so nothing shifts when it loads; the placeholder, for the moment before it does.
/// </summary>
public sealed record CoverImageRow(
    Guid Id, string StorageKey, string? AltText, int? Width, int? Height, string? Placeholder,
    IReadOnlyList<CoverVariantRow>? Variants = null);

/// <summary>One rendition of a cover: its format, its width and the key its file is served by.</summary>
public sealed record CoverVariantRow(string Format, int Width, string StorageKey);

public sealed record WorkItemListRow(
    Guid Id, IReadOnlyList<FacetKind> Facets, IReadOnlyList<Guid> Disciplines,
    string Title, string Summary, string Slug,
    Guid? CoverImageId, CoverImageRow? CoverImage, PublicationState State, DateTimeOffset? PublishedAt,
    DateOnly Start, DateOnly? End,
    // What language this card's title and summary are in. A list that mixes languages - which is
    // the normal case for a Georgian owner with English case studies - could not be rendered with
    // a correct lang attribute per card, so a screen reader read Georgian with an English voice.
    string PrimaryLanguage,
    // The tags, from the projection table, so the card can carry them and the index narrow by one.
    IReadOnlyList<Guid>? Tags = null,
    // Up to three short facts chosen from the facets (see WorkFacts): what a card says on its
    // meta line without a request per card.
    IReadOnlyList<string>? Facts = null,
    // When a draft will publish itself, so the owner's list can say so; null on everything live.
    DateTimeOffset? ScheduledPublishAt = null,
    // The title and summary in every language the owner wrote, so a reader who asked for one
    // sees the cards in it - the same fallback a single piece applies, from the same column.
    IReadOnlyList<Folio.Domain.Work.Translation>? Translations = null,
    // The piece's SEO record, for the owner's list. A small JSON column, read with the row so the
    // per-piece SEO screen does not have to fetch the whole portfolio to show forty titles.
    Folio.Domain.Work.SeoMetadata? Seo = null,
    // What the card leads with - a film's clip, else its image - resolved in one read per page.
    LeadMediaDto? Lead = null,
    // When the row last changed, for the owner's list ("updated yesterday"); never public.
    DateTimeOffset? UpdatedAt = null,
    // A draft handed over as ready, and by whom (docs/ROLES.md); the owner's list only.
    DateTimeOffset? ReadyAt = null,
    Guid? ReadyBy = null);

/// <summary>
/// The owner's narrowing of their own list: one state, and words the title or summary contains.
/// A hundred pieces is a list nobody scrolls; "the drafts that mention Unity" is the question.
/// </summary>
public sealed record WorkListNarrowing(PublicationState? State = null, string? Text = null,
    WorkListOrder Order = WorkListOrder.Published)
{
    public const int MaxText = 100;
}

/// <summary>
/// How the owner's list is ordered: by publication, newest first and the never-published after
/// them, or by the last change, the piece worked on most recently first - the order the sheet's
/// list reads in ("sorted by updated").
/// </summary>
public enum WorkListOrder { Published, Updated }
