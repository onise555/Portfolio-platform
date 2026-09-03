using Folio.Domain.Common;

namespace Folio.Application.Abstractions;

/// <summary>
/// Removes everything scoped to one portfolio.
///
/// <para>Deleting a portfolio is a hard delete because a portfolio is personal data and "delete"
/// has to mean gone. The database cannot help: ARCHITECTURE 05 decides that no foreign key
/// crosses an aggregate boundary, so nothing cascades on its own and every scoped row has to be
/// removed by name.</para>
///
/// <para>One port rather than eleven repositories on the delete handler, because the thing that
/// goes wrong here is not a bad line of code - it is a table nobody remembered. Eleven aggregates
/// carry a <c>PortfolioId</c> and the cascade covered four; site settings and the redirect history
/// outlived the portfolio that owned them, reachable by nothing and deletable by no one. Keeping
/// the list in one place is what lets a guardrail check it is complete.</para>
/// </summary>
public interface IPortfolioCascade
{
    /// <summary>
    /// Marks every row scoped to the portfolio for deletion. The caller saves; this does not, so
    /// the portfolio and everything under it commit or fail together.
    /// </summary>
    Task Erase(PortfolioId portfolioId, CancellationToken ct);
}
