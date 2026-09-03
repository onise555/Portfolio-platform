using Folio.Domain.Common;
using Folio.Domain.Presentation;

namespace Folio.Application.Abstractions;

public interface IPresentationProfileRepository
{
    Task<PresentationProfile?> GetById(PresentationProfileId id, CancellationToken ct);
    Task<IReadOnlyList<PresentationProfile>> ListByPortfolio(PortfolioId portfolioId, CancellationToken ct);
    /// <summary>
    /// Tracked and unpaged, for cascade deletes only.
    ///
    /// <para>The listing above is untracked, which is right for a read and wrong for a delete: the
    /// concurrency stamp is a shadow property, an untracked entity does not carry one, and
    /// removing it issues a DELETE whose WHERE clause matches nothing. That surfaced as a 500 on
    /// deleting a portfolio that had ever been shared.</para>
    /// </summary>
    Task<IReadOnlyList<PresentationProfile>> ListAllForDeletion(PortfolioId portfolioId, CancellationToken ct);
    void Add(PresentationProfile profile);
    void Remove(PresentationProfile profile);
}
