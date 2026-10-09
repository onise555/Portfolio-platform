using Folio.Domain.Common;
using Folio.Domain.Portfolios;

namespace Folio.Application.Abstractions;

public interface IPortfolioRepository
{
    Task<Portfolio?> GetById(PortfolioId id, CancellationToken ct);
    Task<Portfolio?> GetBySlug(string slug, CancellationToken ct);
    Task<IReadOnlyList<Portfolio>> ListByOwner(UserId ownerId, CancellationToken ct);

    /// <summary>The portfolios an account helps on (docs/ROLES.md), untracked: a read.</summary>
    Task<IReadOnlyList<Portfolio>> ListCollaboratingOn(UserId user, CancellationToken ct);
    Task<bool> SlugExists(string slug, CancellationToken ct);
    void Add(Portfolio portfolio);
    void Remove(Portfolio portfolio);
}
