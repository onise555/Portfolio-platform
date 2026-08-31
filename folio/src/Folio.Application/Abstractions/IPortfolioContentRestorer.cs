using Folio.Domain.Common;
using Folio.Domain.Portfolios;

namespace Folio.Application.Abstractions;

/// <summary>
/// Puts a stored portfolio snapshot back. Behind an abstraction for the same reason as the work
/// item's: the payload's shape is a persistence concern, and the application layer needs to know
/// there is a way back without knowing what the bytes look like.
/// </summary>
public interface IPortfolioContentRestorer
{
    Result Restore(Portfolio portfolio, string payload);
}
