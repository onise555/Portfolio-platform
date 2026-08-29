using Folio.Domain.Common;
using Folio.Domain.Presentation;

namespace Folio.Application.Abstractions;

public interface IPresentationProfileRepository
{
    Task<PresentationProfile?> GetById(PresentationProfileId id, CancellationToken ct);
    Task<IReadOnlyList<PresentationProfile>> ListByPortfolio(PortfolioId portfolioId, CancellationToken ct);
    void Add(PresentationProfile profile);
    void Remove(PresentationProfile profile);
}
