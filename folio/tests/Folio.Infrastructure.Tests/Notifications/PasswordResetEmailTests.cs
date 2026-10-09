using Folio.Application.Abstractions;
using Folio.Domain.Common;
using Folio.Domain.Notifications;
using Folio.Domain.Users;
using Folio.Infrastructure.Notifications;
using Folio.Infrastructure.Outbox;
using Folio.Infrastructure.Persistence;
using Folio.TestKit;
using Microsoft.Extensions.Logging.Abstractions;

namespace Folio.Infrastructure.Tests;

/// <summary>
/// "Forgot password" reaches the person who asked, and the token it carries does not outlive the
/// message.
///
/// <para>Every layer of this existed except the subscription. <c>User.BeginPasswordReset</c>
/// minted a token, stored its digest and raised <c>PasswordResetRequested</c> carrying the
/// plaintext; the endpoint answered 204 by design; the redemption endpoint was written and
/// tested. Nothing handled the event, so the message went to the outbox and was dispatched to
/// nobody. The button worked, the row appeared, and no email was ever going to arrive.</para>
///
/// <para>The second half matters as much as the first. Outbox rows are kept rather than deleted -
/// that is what makes the outbox auditable - so the plaintext reset token would have sat in the
/// database permanently, which is the exact thing storing only a digest on the user was meant to
/// prevent. A reader of the database could mint a reset for any account, forever.</para>
/// </summary>
public static class PasswordResetEmailTests
{
    public static async Task Run(SqliteHarness harness, FixedClock clock)
    {
        Check.Section("Password reset / the email that made the button real");

        var user = User.Register(
            EmailAddress.Create("reset.owner@example.com").Value, "Owner", UserRole.Owner, clock).Value;

        var started = user.BeginPasswordReset(clock, TimeSpan.FromHours(1));

        Check.True(started.IsSuccess, "a reset can be started");

        var raised = user.DomainEvents.OfType<PasswordResetRequested>().Single();

        Check.True(raised.Token.Length > 0 && raised.Email == "reset.owner@example.com",
            "and the event carries the token and the address it has to reach");

        var recorder = new Recorder();

        await using var db = harness.NewContext();

        // The account is stored, as it is when somebody asks for a reset: the handler writes only
        // to an account that still exists and has not been erased.
        db.Users.Add(user);
        await db.SaveChangesAsync();

        var handler = new PasswordResetEmailHandler(
            db, new INotificationSender[] { recorder }, clock,
            NullLogger<PasswordResetEmailHandler>.Instance);

        var message = new OutboxMessage
        {
            MessageId = Guid.NewGuid(),
            Type = nameof(PasswordResetRequested),
            Payload = JsonStore.WriteObject(raised),
        };

        await handler.Handle(message, CancellationToken.None);

        Check.True(recorder.Sent is not null,
            recorder.Sent is not null
                ? "the reset reaches an email sender"
                : "nothing was sent - which is what 'forgot password' did before this handler: "
                  + "a row in the outbox and a person waiting for a message that was never coming");

        Check.True(recorder.Sent?.Address == "reset.owner@example.com",
            $"addressed to the account holder ({recorder.Sent?.Address})");

        Check.True(recorder.Sent?.Body.Contains(raised.Token, StringComparison.Ordinal) == true,
            "and carries the token, because a reset link without one is a link to a form that "
            + "cannot be submitted");

        Check.True(recorder.Sent?.Body.Contains("reset-password", StringComparison.Ordinal) == true,
            "as a link to the page that redeems it");

        // ---- and the token does not stay behind ----
        var dispatched = new OutboxMessage
        {
            MessageId = Guid.NewGuid(),
            Type = nameof(PasswordResetRequested),
            Payload = JsonStore.WriteObject(raised),
        };

        Check.True(dispatched.Payload.Contains(raised.Token, StringComparison.Ordinal),
            "the outbox row does hold the plaintext token before dispatch - so the check below "
            + "is measuring something");

        // What the dispatcher does on a terminal outcome, for a handler that declared its payload
        // a secret. Asserted through the marker interface rather than by running the background
        // service, because the rule under test is "which messages get cleared", not the loop.
        Check.True(handler is IRedactAfterHandling,
            handler is IRedactAfterHandling
                ? "and the handler declares its payload a secret, so the dispatcher clears it"
                : "the handler does not declare its payload a secret, so the plaintext token "
                  + "stays in the outbox permanently - rows are never deleted, and User stores "
                  + "only a digest precisely so the database cannot mint a reset");

        // An expired message must not go out at all. At-least-once delivery means a handler can
        // run late, and a dead link teaches the person that resets are broken.
        var stale = user.BeginPasswordReset(clock, TimeSpan.FromHours(1)).Value;
        var expired = new PasswordResetRequested(
            user.Id, user.Email.Value, stale.Plaintext,
            clock.UtcNow.AddHours(-1), clock.UtcNow.AddHours(-2));

        var second = new Recorder();

        var lateHandler = new PasswordResetEmailHandler(
            db, new INotificationSender[] { second }, clock,
            NullLogger<PasswordResetEmailHandler>.Instance);

        await lateHandler.Handle(new OutboxMessage
        {
            MessageId = Guid.NewGuid(),
            Type = nameof(PasswordResetRequested),
            Payload = JsonStore.WriteObject(expired),
        }, CancellationToken.None);

        Check.True(second.Sent is null,
            second.Sent is null
                ? "a reset that expired before it could be sent is dropped rather than delivered dead"
                : "an expired reset link was emailed anyway");

        // Erased between the request and the delivery: the account can no longer be signed into,
        // so its former owner is not sent a link to it.
        user.Erase();
        await db.SaveChangesAsync();

        var third = new Recorder();
        await lateHandler.Handle(new OutboxMessage
        {
            MessageId = Guid.NewGuid(),
            Type = nameof(PasswordResetRequested),
            Payload = JsonStore.WriteObject(new PasswordResetRequested(
                user.Id, "reset.owner@example.com", "a-token", clock.UtcNow.AddHours(1), clock.UtcNow)),
        }, CancellationToken.None);

        Check.True(third.Sent is null && second.Sent is null,
            "and a reset for an account erased before it was delivered is not sent");
    }

    private sealed class Recorder : INotificationSender
    {
        public (string Address, string Subject, string Body)? Sent { get; private set; }

        public Channel Channel => Channel.Email;

        public Task<Result> Send(string address, string subject, string body, CancellationToken ct)
        {
            Sent = (address, subject, body);
            return Task.FromResult(Result.Ok());
        }
    }
}
