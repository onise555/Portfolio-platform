using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Domain.Common;

namespace Folio.Application.Outbox;

public sealed record RetryOutboxMessageCommand(Guid ActorId, Guid MessageId) : ICommand<bool>;

/// <summary>
/// Sends one message round again: a parked one is released, a pending one stops waiting out its
/// backoff.
///
/// <para>The dispatcher parks a message after its last failed attempt and says, in the log line it
/// writes, that nothing will retry it until somebody releases it. This is the somebody. Usually
/// the cause was outside - a mail provider down for an afternoon, a key rotated - and once it is
/// fixed the message is still worth sending.</para>
///
/// <para>Administrator-only, like the list it is reached from: payloads carry addresses and
/// tokens, and the choice to send something twice is the instance's, not a portfolio's.</para>
/// </summary>
public sealed class RetryOutboxMessageHandler : ICommandHandler<RetryOutboxMessageCommand, bool>
{
    private readonly IOutboxRetry _outbox;
    private readonly IUserRepository _users;

    public RetryOutboxMessageHandler(IOutboxRetry outbox, IUserRepository users)
    {
        _outbox = outbox;
        _users = users;
    }

    public async Task<Result<bool>> Handle(RetryOutboxMessageCommand c, CancellationToken ct)
    {
        var admin = await UserAccess.RequireActiveAdministrator(_users, c.ActorId, ct);
        if (admin.IsFailure) return Result<bool>.Fail(admin.Error);

        return await _outbox.Retry(c.MessageId, ct) switch
        {
            OutboxRetryOutcome.Released or OutboxRetryOutcome.MadeDue => Result<bool>.Ok(true),

            OutboxRetryOutcome.AlreadyProcessed => Result<bool>.Fail(new Error("outbox.already_processed",
                "This message was delivered already; retrying it would deliver it twice.")),

            // The handler that cleared it did so because the body was a credential, and a parked
            // message's credential is one nobody will use. Sending an empty body would fail five
            // more times and park again, so the refusal says what to do instead.
            OutboxRetryOutcome.Redacted => Result<bool>.Fail(new Error("outbox.redacted",
                "This message carried a credential and its body was cleared when it was parked; "
                + "raise it again instead, for example by requesting a new reset link.")),

            _ => Result<bool>.Fail(new Error("outbox.not_found", "No outbox message has that id.")),
        };
    }
}
