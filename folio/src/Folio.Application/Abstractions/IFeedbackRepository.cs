using Folio.Application.Common;
using Folio.Domain.Common;
using Folio.Domain.Feedbacks;

namespace Folio.Application.Abstractions;

public interface IFeedbackRepository
{
    Task<Feedback?> GetById(FeedbackId id, CancellationToken ct);

    Task<Page<Feedback>> ListByPortfolio(
        PortfolioId portfolioId, ModerationStatus? status, PageRequest page, CancellationToken ct,
        FeedbackKind? kind = null);

    /// <param name="about">Only feedback about this piece, when given.</param>
    Task<Page<Feedback>> ListPublished(PortfolioId portfolioId, PageRequest page, CancellationToken ct,
        WorkItemId? about = null);

    /// <summary>Unpaged, for cascade deletes only.</summary>
    Task<IReadOnlyList<Feedback>> ListAll(PortfolioId portfolioId, CancellationToken ct);

    /// <summary>Counts pending items without loading them — the admin badge.</summary>
    Task<int> CountPending(PortfolioId portfolioId, CancellationToken ct);

    void Add(Feedback feedback);
    void Remove(Feedback feedback);
}
