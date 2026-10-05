namespace Folio.Infrastructure.Outbox;

/// <summary>
/// A handler saying "not now, at this time" - which is not a failure.
///
/// <para>Thrown by a handler that has decided the message should be handled later: a notice held
/// for the end of the owner's quiet hours. The dispatcher schedules the message for
/// <see cref="Until"/> without counting an attempt or recording an error, so a night of quiet
/// hours can never walk a message towards being parked the way five real failures would.</para>
/// </summary>
public sealed class OutboxDeferredException : Exception
{
    public OutboxDeferredException(DateTimeOffset until, string reason) : base(reason) => Until = until;

    public OutboxDeferredException() : base("Deferred.") { }

    public OutboxDeferredException(string message) : base(message) { }

    public OutboxDeferredException(string message, Exception innerException) : base(message, innerException) { }

    public DateTimeOffset Until { get; }
}
