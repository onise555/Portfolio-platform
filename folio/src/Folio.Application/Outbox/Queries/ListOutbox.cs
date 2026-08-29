using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;

namespace Folio.Application.Outbox;

public sealed record ListOutboxQuery(Guid ActorId, bool PendingOnly, int? Page, int? Size)
    : IQuery<Page<OutboxMessageDto>>;

public sealed class ListOutboxHandler : IQueryHandler<ListOutboxQuery, Page<OutboxMessageDto>>
{
    private readonly IOutboxReader _outbox;
    private readonly IUserRepository _users;

    public ListOutboxHandler(IOutboxReader outbox, IUserRepository users)
    {
        _outbox = outbox;
        _users = users;
    }

    public async Task<Result<Page<OutboxMessageDto>>> Handle(ListOutboxQuery q, CancellationToken ct)
    {
        // Payloads carry reset tokens and email addresses, so this is owner-only.
        var owner = await UserAccess.RequireActiveAdministrator(_users, q.ActorId, ct);
        if (owner.IsFailure) return Result<Page<OutboxMessageDto>>.Fail(owner.Error);

        return Result<Page<OutboxMessageDto>>.Ok(
            await _outbox.List(q.PendingOnly, PageRequest.Of(q.Page, q.Size), ct));
    }
}
