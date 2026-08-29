using Folio.Domain.Common;
using Folio.Domain.Sharing;

namespace Folio.Application.Abstractions;

public interface IShareLinkRepository
{
    Task<ShareLink?> GetById(ShareLinkId id, CancellationToken ct);
    Task<ShareLink?> GetByToken(string token, CancellationToken ct);
    Task<IReadOnlyList<ShareLink>> ListByPortfolio(PortfolioId portfolioId, CancellationToken ct);
    void Add(ShareLink link);
    void Remove(ShareLink link);
}
