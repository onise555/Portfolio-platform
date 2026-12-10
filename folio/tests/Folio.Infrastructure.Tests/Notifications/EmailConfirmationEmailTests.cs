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
/// The two letters a move of address writes: the link, to the new address and only while it is the
/// one waiting; and the notice, to the old address, naming the new one without spelling it out.
/// </summary>
public static class EmailConfirmationEmailTests
{
    public static async Task Run(SqliteHarness harness, FixedClock clock)
    {
        Check.Section("Email / the link goes to the new address");

        var user = User.Register(EmailAddress.Create("letter-old@example.com").Value, "Letters", UserRole.Owner, clock).Value;
        var first = user.RequestEmailChange(EmailAddress.Create("letter-new@example.com").Value, clock, TimeSpan.FromDays(1)).Value;
        var firstAsked = user.DomainEvents.OfType<EmailConfirmationRequested>().Last();
        var second = user.RequestEmailChange(EmailAddress.Create("letter-newer@example.com").Value, clock, TimeSpan.FromDays(1)).Value;
        var secondAsked = user.DomainEvents.OfType<EmailConfirmationRequested>().Last();

        await using (var db = harness.NewContext())
        {
            db.Users.Add(user);
            await db.SaveChangesAsync();
        }

        var mail = new Mail();
        await Link(harness, clock, secondAsked, mail);
        Check.True(mail.Sent is { Address: "letter-newer@example.com", Subject: "Confirm your new address for Folio" } sent
                   && sent.Body.Contains($"/confirm-email?token={Uri.EscapeDataString(second.Plaintext)}", StringComparison.Ordinal)
                   && sent.Body.Contains("ვიღაცამ მოითხოვა", StringComparison.Ordinal),
            $"the link goes to the address waiting for it, in both languages ({mail.Sent?.Address})");

        var stale = new Mail();
        await Link(harness, clock, firstAsked, stale);
        Check.True(stale.Sent is null, "a link a later request replaced is not sent at all");

        var late = new Mail();
        var lateClock = new FixedClock { UtcNow = clock.UtcNow.AddDays(2) };
        await Link(harness, lateClock, secondAsked, late);
        Check.True(late.Sent is null, "nor one whose day has passed");
        Check.True(first.Plaintext != second.Plaintext, "and every request is its own link");

        Check.Section("Email / the old address is told where the account went");

        var told = new Mail();
        await Changed(harness, new EmailChanged(user.Id, "letter-old@example.com", "nino.k@example.ge", clock.UtcNow), told);
        Check.True(told.Sent is { Address: "letter-old@example.com", Subject: "Your Folio account has a new address" } notice
                   && notice.Body.Contains("n·····@example.ge", StringComparison.Ordinal)
                   && !notice.Body.Contains("nino.k", StringComparison.Ordinal)
                   && notice.Body.Contains("/admin/forgot", StringComparison.Ordinal),
            $"the old address hears of the move, the new one shortened, with the way to a reset ({told.Sent?.Address})");

        var refused = false;
        try { await Changed(harness, new EmailChanged(user.Id, "letter-old@example.com", "x@example.com", clock.UtcNow), new Mail(fails: true)); }
        catch (InvalidOperationException) { refused = true; }
        Check.True(refused, "and a refused send is thrown, so the outbox retries the warning");
    }

    private static async Task Link(SqliteHarness harness, IDateTimeProvider clock, EmailConfirmationRequested asked, Mail mail)
    {
        await using var db = harness.NewContext();
        var handler = new EmailConfirmationEmailHandler(
            db, new INotificationSender[] { mail }, clock, NullLogger<EmailConfirmationEmailHandler>.Instance);
        await handler.Handle(new OutboxMessage
        {
            MessageId = Guid.NewGuid(),
            Type = nameof(EmailConfirmationRequested),
            Payload = JsonStore.WriteObject(asked),
        }, CancellationToken.None);
    }

    private static async Task Changed(SqliteHarness harness, EmailChanged changed, Mail mail)
    {
        await using var db = harness.NewContext();
        var handler = new EmailChangedEmailHandler(db, new INotificationSender[] { mail }, NullLogger<EmailChangedEmailHandler>.Instance);
        await handler.Handle(new OutboxMessage
        {
            MessageId = Guid.NewGuid(),
            Type = nameof(EmailChanged),
            Payload = JsonStore.WriteObject(changed),
        }, CancellationToken.None);
    }

    private sealed class Mail : INotificationSender
    {
        private readonly bool _fails;

        public Mail(bool fails = false) => _fails = fails;

        public (string Address, string Subject, string Body)? Sent { get; private set; }

        public Channel Channel => Channel.Email;

        public Task<Result> Send(string address, string subject, string body, CancellationToken ct)
        {
            if (_fails)
                return Task.FromResult(Result.Fail(new Error("email.unreachable", "The mail server could not be reached.")));

            Sent = (address, subject, body);
            return Task.FromResult(Result.Ok());
        }
    }
}
