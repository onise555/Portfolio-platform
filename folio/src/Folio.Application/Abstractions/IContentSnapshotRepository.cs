using Folio.Domain.Common;
using Folio.Domain.Content;
using Folio.Domain.Presentation;

namespace Folio.Application.Abstractions;

public interface IContentSnapshotRepository
{
    Task<ContentSnapshot?> GetById(SnapshotId id, CancellationToken ct);
    Task<IReadOnlyList<ContentSnapshot>> ForWorkItem(WorkItemId workItemId, CancellationToken ct);
    Task<IReadOnlyList<ContentSnapshot>> ForPortfolio(PortfolioId portfolioId, CancellationToken ct);
    Task<IReadOnlyList<ContentSnapshot>> ForProfile(PresentationProfileId profileId, CancellationToken ct);
    void Add(ContentSnapshot snapshot);
    void Remove(ContentSnapshot snapshot);
}
