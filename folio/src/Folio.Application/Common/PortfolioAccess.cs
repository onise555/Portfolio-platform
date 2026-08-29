using Folio.Application.Abstractions;
using Folio.Domain.Common;
using Folio.Domain.Portfolios;

namespace Folio.Application.Common;

/// <summary>
/// Load-and-authorize, in one place. Every owner-scoped use case begins the same way, and a
/// missing check here would be a silent hole rather than a visible bug — so it is not repeated
/// per handler.
/// </summary>
public static class PortfolioAccess
{
    public static async Task<Result<Portfolio>> ForOwner(
        IPortfolioRepository portfolios, Guid portfolioId, Guid actorId, CancellationToken ct)
    {
        var portfolio = await portfolios.GetById(new PortfolioId(portfolioId), ct);
        if (portfolio is null) return Result<Portfolio>.Fail(ApplicationErrors.PortfolioNotFound);
        if (portfolio.OwnerId.Value != actorId) return Result<Portfolio>.Fail(ApplicationErrors.PortfolioForbidden);
        return Result<Portfolio>.Ok(portfolio);
    }
}
