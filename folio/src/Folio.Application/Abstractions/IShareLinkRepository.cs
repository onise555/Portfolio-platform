using Folio.Domain.Common;
using Folio.Domain.Sharing;

namespace Folio.Application.Abstractions;

public interface IShareLinkRepository
{
    Task<ShareLink?> GetById(ShareLinkId id, CancellationToken ct);
    Task<ShareLink?> GetByToken(string token, CancellationToken ct);
    Task<IReadOnlyList<ShareLink>> ListByPortfolio(PortfolioId portfolioId, CancellationToken ct);
    /// <summary>
    /// Tracked and unpaged, for cascade deletes only.
    ///
    /// <para>The listing above is untracked, which is right for a read and wrong for a delete: the
    /// concurrency stamp is a shadow property, an untracked entity does not carry one, and
    /// removing it issues a DELETE whose WHERE clause matches nothing. That surfaced as a 500 on
    /// deleting a portfolio that had ever been shared.</para>
    /// </summary>
    Task<IReadOnlyList<ShareLink>> ListAllForDeletion(PortfolioId portfolioId, CancellationToken ct);
    /// <summary>
    /// How many links this portfolio has minted since <paramref name="since"/>. Backs the daily
    /// cap on CV requests: a backstop under the rate limiter, not a replacement for it.
    /// </summary>
    Task<int> CountCreatedSince(PortfolioId portfolioId, DateTimeOffset since, CancellationToken ct);

    void Add(ShareLink link);
    void Remove(ShareLink link);

    /// <summary>One row per opening; appended, never updated. See <see cref="ShareLinkView"/>.</summary>
    void AddView(ShareLinkView view);

    /// <summary>Newest first, at most <paramref name="take"/> rows.</summary>
    Task<IReadOnlyList<ShareLinkView>> ListViews(ShareLinkId id, int take, CancellationToken ct);
}
