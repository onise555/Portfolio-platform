using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;

namespace Folio.Application.Outbox;

public sealed record ListOutboxQuery(Guid ActorId, string? View, int? Page, int? Size)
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

        var page = await _outbox.List(Parse(q.View), PageRequest.Of(q.Page, q.Size), ct);

        // Secrets masked on the way to a person. The row keeps them - a handler that has not run
        // yet still needs the token - but nobody reading the list does.
        return Result<Page<OutboxMessageDto>>.Ok(page with
        {
            Items = page.Items.Select(m => m with { Payload = PayloadMask.Apply(m.Payload) }).ToList(),
        });
    }

    /// <summary>
    /// An unrecognised view is Pending rather than an error: the default is the one somebody
    /// checking on the queue wants, and a typo in a query string should not be a 400 on a
    /// read-only admin list.
    /// </summary>
    private static OutboxView Parse(string? view) => view?.Trim().ToLowerInvariant() switch
    {
        "all" => OutboxView.All,
        "parked" => OutboxView.Parked,
        _ => OutboxView.Pending,
    };
}
