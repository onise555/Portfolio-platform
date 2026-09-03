using Folio.Domain.Assistant;
using Folio.Domain.Common;

namespace Folio.Application.Abstractions;

public interface IConversationRepository
{
    Task<Conversation?> GetById(ConversationId id, CancellationToken ct);
    void Add(Conversation conversation);
    void Remove(Conversation conversation);
}
