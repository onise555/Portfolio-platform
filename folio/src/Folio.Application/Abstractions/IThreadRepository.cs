using Folio.Domain.Common;
using Thread = Folio.Domain.Threads.Thread;

namespace Folio.Application.Abstractions;

public interface IThreadRepository
{
    Task<Thread?> GetById(ThreadId id, CancellationToken ct);
    Task<IReadOnlyList<Thread>> ListByPortfolio(PortfolioId portfolioId, CancellationToken ct);

    /// <summary>One thread by its address, which is how a link to a throughline resolves.</summary>
    Task<Thread?> GetBySlug(PortfolioId portfolioId, string slug, CancellationToken ct);

    /// <summary>Asked before writing, so two threads cannot answer to the same address.</summary>
    Task<bool> SlugExists(PortfolioId portfolioId, string slug, ThreadId? excluding, CancellationToken ct);
    void Add(Thread thread);
    void Remove(Thread thread);
}
