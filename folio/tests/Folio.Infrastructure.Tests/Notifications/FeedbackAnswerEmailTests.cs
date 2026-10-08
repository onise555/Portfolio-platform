using Folio.Application.Abstractions;
using Folio.Domain.Common;
using Folio.Domain.Feedbacks;
using Folio.Domain.Notifications;
using Folio.Infrastructure.Notifications;
using Folio.Infrastructure.Outbox;
using Folio.Infrastructure.Persistence;
using Folio.TestKit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Folio.Infrastructure.Tests;

/// <summary>
/// The owner's private answer reaches the person who wrote, signed with the portfolio's name and
/// quoting what it answers - and still goes out if the note was erased before delivery.
/// </summary>
public static class FeedbackAnswerEmailTests
{
    public static async Task Run(SqliteHarness harness, FixedClock clock, PortfolioId portfolioId)
    {
        Check.Section("Feedback / a private answer goes out by email");

        var note = Feedback.Submit(portfolioId, FeedbackPolicy.Default, FeedbackTarget.ForPortfolio(),
            FeedbackKind.PrivateNote,
            Author.Create("Mariam", EmailAddress.Create("mariam@studio.example").Value).Value, null,
            FeedbackBody.Create("Do you take on short Unity contracts in spring?").Value, clock).Value;

        Check.Ok(note.AnswerPrivately("Yes - from March. Write with the dates.", clock), "the owner answers");
        var raised = note.DomainEvents.OfType<FeedbackAnswered>().Single();

        await using (var db = harness.NewContext())
        {
            db.Feedbacks.Add(note);
            await db.SaveChangesAsync();

            Check.True(await db.Outbox.AnyAsync(m => m.Type == nameof(FeedbackAnswered)
                                                     && m.Payload.Contains(note.Id.Value.ToString())),
                "the answer is queued in the same transaction that records it");
        }

        await using (var db = harness.NewContext())
        {
            var stored = await db.Feedbacks.FirstAsync(f => f.Id == note.Id);
            Check.True(stored.Answer == "Yes - from March. Write with the dates." && stored.AnsweredAt == clock.UtcNow
                       && stored.Status == ModerationStatus.Handled,
                "and the record says what was answered, when, and that the note is dealt with");
        }

        var mailbox = new Recorder();
        await Deliver(harness, raised, mailbox);

        var signature = await Signature(harness, portfolioId);
        Check.True(mailbox.Sent?.Address == "mariam@studio.example",
            $"the mail goes to the address the author gave ({mailbox.Sent?.Address})");
        Check.True(mailbox.Sent?.Subject == $"A reply from {signature}"
                   && mailbox.Sent?.Body.StartsWith("Mariam,\n\nYes - from March.", StringComparison.Ordinal) == true
                   && mailbox.Sent?.Body.Contains($"\n\n{signature}", StringComparison.Ordinal) == true,
            "addressed by name, in the owner's words, signed with the portfolio's name");
        Check.True(mailbox.Sent?.Body.Contains("> Do you take on short Unity contracts", StringComparison.Ordinal) == true,
            "and quoting what it answers, so the reader knows which message this is");

        await using (var db = harness.NewContext())
        {
            db.Feedbacks.Remove(await db.Feedbacks.FirstAsync(f => f.Id == note.Id));
            await db.SaveChangesAsync();
        }

        var afterErasure = new Recorder();
        await Deliver(harness, raised, afterErasure);
        Check.True(afterErasure.Sent is not null && !afterErasure.Sent.Value.Body.Contains("> ", StringComparison.Ordinal),
            "erased before delivery, the answer still goes - with nothing left to quote");

        var refused = false;
        try
        {
            await Deliver(harness, raised, new Recorder(fails: true));
        }
        catch (InvalidOperationException)
        {
            refused = true;
        }

        Check.True(refused, "a refused send is thrown, so the outbox retries it");
    }

    private static async Task<string> Signature(SqliteHarness harness, PortfolioId portfolioId)
    {
        await using var db = harness.NewContext();
        var portfolio = await db.Portfolios.AsNoTracking().FirstOrDefaultAsync(p => p.Id == portfolioId);
        return portfolio?.Profile.FullName ?? "Folio";
    }

    private static async Task Deliver(SqliteHarness harness, FeedbackAnswered raised, Recorder recorder)
    {
        await using var db = harness.NewContext();

        var handler = new FeedbackAnswerEmailHandler(
            db, new INotificationSender[] { recorder }, NullLogger<FeedbackAnswerEmailHandler>.Instance);

        await handler.Handle(new OutboxMessage
        {
            MessageId = Guid.NewGuid(),
            Type = nameof(FeedbackAnswered),
            Payload = JsonStore.WriteObject(raised),
        }, CancellationToken.None);
    }

    private sealed class Recorder : INotificationSender
    {
        private readonly bool _fails;

        public Recorder(bool fails = false) => _fails = fails;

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
