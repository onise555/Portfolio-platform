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
    Task<Page<OutboxMessageDto>> List(OutboxView view, PageRequest page, CancellationToken ct);
}

/// <summary>
/// Which messages to look at.
///
/// <para>ARCHITECTURE 18, item 29. There used to be one flag, <c>pendingOnly</c>, and it meant
/// "not processed" - which quietly included the messages that had given up. A message parked after
/// five failed attempts sat in the pending list forever, indistinguishable from one that arrived a
/// second ago, so the list that exists to show what is waiting could not show what was stuck.</para>
///
/// <para>Splitting them is the whole fix: <see cref="Pending"/> is work still to come,
/// <see cref="Parked"/> is work that has stopped and needs a person.</para>
/// </summary>
public enum OutboxView
{
    /// <summary>Everything, whatever state it is in.</summary>
    All,

    /// <summary>Not yet processed, and not given up on. What the dispatcher will get to.</summary>
    Pending,

    /// <summary>Given up on after the last attempt. Nothing will retry these.</summary>
    Parked,
}
