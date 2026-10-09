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

    /// <summary>
    /// The portfolio for its owner or for someone who helps on it (docs/ROLES.md). Only the use
    /// cases that table names call this; every other one keeps <see cref="ForOwner"/>, and
    /// RoleRules (Guardrails) holds the two lists to each other.
    /// </summary>
    public static async Task<Result<Portfolio>> ForEditor(
        IPortfolioRepository portfolios, Guid portfolioId, Guid actorId, CancellationToken ct)
    {
        var portfolio = await portfolios.GetById(new PortfolioId(portfolioId), ct);
        if (portfolio is null) return Result<Portfolio>.Fail(ApplicationErrors.PortfolioNotFound);
        if (!MayEdit(portfolio, actorId)) return Result<Portfolio>.Fail(ApplicationErrors.PortfolioForbidden);
        return Result<Portfolio>.Ok(portfolio);
    }

    /// <summary>The owner, or an account the owner added to help.</summary>
    public static bool MayEdit(Portfolio portfolio, Guid actorId) =>
        portfolio.OwnerId.Value == actorId || portfolio.IsCollaborator(new UserId(actorId));
}
