using Folio.Domain.Assistant;
using Folio.Domain.Common;

namespace Folio.Application.Abstractions;

public interface IConversationRepository
{
    Task<Conversation?> GetById(ConversationId id, CancellationToken ct);

    /// <summary>Newest activity first, at most <paramref name="take"/>; for the owner's transcript list.</summary>
    Task<IReadOnlyList<Conversation>> ListByPortfolio(PortfolioId portfolioId, int take, CancellationToken ct);
    void Add(Conversation conversation);
    void Remove(Conversation conversation);
}
