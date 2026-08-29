using Folio.Application.Common;
using Folio.Application.Contracts;

namespace Folio.Application.Abstractions;

/// <summary>
/// Read side of the outbox. The dispatcher owns the write side; this exists so the owner can see
/// what is queued, what failed and why, without opening a SQL client — and, until the email
/// handler ships, so a password reset token can actually be delivered by hand.
/// </summary>
public interface IOutboxReader
{
    Task<Page<OutboxMessageDto>> List(bool pendingOnly, PageRequest page, CancellationToken ct);
}
