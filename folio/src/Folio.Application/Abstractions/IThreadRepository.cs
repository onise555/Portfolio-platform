using Folio.Domain.Common;
using Thread = Folio.Domain.Threads.Thread;

namespace Folio.Application.Abstractions;

public interface IThreadRepository
{
    Task<Thread?> GetById(ThreadId id, CancellationToken ct);
    Task<IReadOnlyList<Thread>> ListByPortfolio(PortfolioId portfolioId, CancellationToken ct);
    void Add(Thread thread);
    void Remove(Thread thread);
}
