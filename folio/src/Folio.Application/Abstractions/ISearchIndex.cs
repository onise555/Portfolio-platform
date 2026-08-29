using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;

namespace Folio.Application.Abstractions;

/// <summary>
/// Full-text search over published content. Backed by plain SQL LIKE for now: the corpus of a
/// portfolio is a few hundred rows, and a real index would be infrastructure without a problem.
/// The port exists so semantic search can replace it later without touching the use case.
/// </summary>
public interface ISearchIndex
{
    Task<Page<SearchHitDto>> Search(PortfolioId portfolioId, string term, PageRequest page, CancellationToken ct);
}
