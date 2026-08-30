using Folio.Application.Common;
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

    Task<Page<WorkItemListRow>> ListByPortfolio(
        PortfolioId portfolioId, WorkFilter filter, bool publishedOnly, PageRequest page, CancellationToken ct);

    /// <summary>Unpaged, for cascade deletes and sitemap generation only.</summary>
    Task<IReadOnlyList<WorkItem>> ListAll(PortfolioId portfolioId, bool publishedOnly, CancellationToken ct);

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
public sealed record WorkItemListRow(
    Guid Id, IReadOnlyList<FacetKind> Facets, IReadOnlyList<Guid> Disciplines,
    string Title, string Summary, string Slug,
    Guid? CoverImageId, PublicationState State, DateTimeOffset? PublishedAt,
    DateOnly Start, DateOnly? End);
