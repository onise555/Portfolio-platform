using System.Text.Json;
using Folio.Application.Abstractions;
using Folio.Domain.Assistant;
using Folio.Domain.Common;
using Folio.Domain.Feedbacks;
using Folio.Domain.Notifications;
using Folio.Domain.Portfolios;
using Folio.Domain.Site;
using Folio.Domain.Users;
using Folio.Infrastructure.Notifications;
using Folio.Infrastructure.Outbox;
using Folio.Infrastructure.Persistence;
using Folio.TestKit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Folio.Infrastructure.Tests;

/// <summary>
/// The three notification kinds nothing could raise, and what each says now that something can.
///
/// <para>Five of SPEC 5's seven kinds were once switches that did nothing. Two were closed
/// earlier; these are the last three. ChatHandoff is raised by a conversation when a visitor
/// asks for a person, BuildFailed by the ops webhook when the pipeline says so, and
/// HighIntentVisitor by the visitor module when a score crosses its threshold - that last one is
/// a seam, and this is the handler's side of it: given the payload, it writes SPEC 4.2's
/// sentence. The words are the test, because the words are what reach the phone.</para>
/// </summary>
public static class RaisedKindsTests
{
    public static async Task Run(SqliteHarness harness, FixedClock clock)
    {
        var portfolioId = await Seed(harness, clock);

        // The high-intent sentence itself is proved in HighIntentVisitorNotificationTests, next to
        // the aggregate that raises it.

        Check.Section("Notifications / a build that failed, and which one");

        var broke = new BuildFailed(portfolioId, "verify", "https://github.com/onise/folio/actions/runs/42", clock.UtcNow);

        var build = await Deliver(harness,
            (db, s) => new BuildFailedNotificationHandler(db, s, NullLogger<BuildFailedNotificationHandler>.Instance),
            nameof(BuildFailed), broke, clock.UtcNow);

        Check.True(build?.Subject == "A build failed"
                   && build?.Body.Contains("\"verify\" workflow", StringComparison.Ordinal) == true
                   && build?.Body.Contains("actions/runs/42", StringComparison.Ordinal) == true,
            $"the notice names the workflow and links the run ({build?.Body})");

        // The quiet-hours rule was written around this kind. Every preference above has a window
        // from 23:00 to 08:00 and the message below is dated 03:00: a build failure goes
        // through it, and a visitor with high intent waits for the morning.
        var night = new DateTimeOffset(2026, 10, 3, 3, 0, 0, TimeSpan.Zero);

        var woken = await Deliver(harness,
            (db, s) => new BuildFailedNotificationHandler(db, s, NullLogger<BuildFailedNotificationHandler>.Instance),
            nameof(BuildFailed), broke, night);

        Check.True(woken is not null, "a build failure is delivered at three in the morning");


        Check.Section("Notifications / a visitor asked the assistant for a person");

        FeedbackId feedbackId;

        await using (var db = harness.NewContext())
        {
            var note = Feedback.HandOff(
                portfolioId, FeedbackPolicy.Default,
                Author.Create("Nino", EmailAddress.Create("nino@studio.example").Value, null, "Asked through the assistant").Value,
                FeedbackBody.Create("Could you call me about a Unity contract? +49 30 1234567").Value,
                clock).Value;

            db.Feedbacks.Add(note);
            await db.SaveChangesAsync();
            feedbackId = note.Id;
        }

        var handoff = await Deliver(harness,
            (db, s) => new ChatHandoffNotificationHandler(db, s, NullLogger<ChatHandoffNotificationHandler>.Instance),
            nameof(ConversationHandedOff),
            new ConversationHandedOff(ConversationId.New(), portfolioId, feedbackId, clock.UtcNow), clock.UtcNow);

        Check.True(handoff?.Subject == "Somebody wants to reach you"
                   && handoff?.Body.Contains("Nino asked the assistant", StringComparison.Ordinal) == true
                   && handoff?.Body.Contains("Unity contract", StringComparison.Ordinal) == true,
            $"the notice says who and what, so it can be answered from the phone ({handoff?.Body})");

        var gone = await Deliver(harness,
            (db, s) => new ChatHandoffNotificationHandler(db, s, NullLogger<ChatHandoffNotificationHandler>.Instance),
            nameof(ConversationHandedOff),
            new ConversationHandedOff(ConversationId.New(), portfolioId, FeedbackId.New(), clock.UtcNow), clock.UtcNow);

        Check.True(gone?.Body.Contains("moderation queue", StringComparison.Ordinal) == true,
            "and a note that is gone by delivery time still gets a line rather than a throw");

        Check.Section("Notifications / quiet hours hold a notice for the morning");

        // A hand-off is Normal urgency, so the 23:00-08:00 window covers it at three in the
        // morning - and it is held for 08:00, not dropped as quiet hours used to drop it.
        DateTimeOffset? heldUntil = null;
        try
        {
            await Deliver(harness,
                (db, s) => new ChatHandoffNotificationHandler(db, s, NullLogger<ChatHandoffNotificationHandler>.Instance),
                nameof(ConversationHandedOff),
                new ConversationHandedOff(ConversationId.New(), portfolioId, feedbackId, night), night);
        }
        catch (OutboxDeferredException deferred)
        {
            heldUntil = deferred.Until;
        }

        Check.True(heldUntil == new DateTimeOffset(2026, 10, 3, 8, 0, 0, TimeSpan.Zero),
            $"a hand-off at 03:00 is deferred to the end of the window, 08:00 ({heldUntil:u})");

        // And when it comes back at 08:00 it goes: the pass is judged at the time it was held for.
        var morning = await Deliver(harness,
            (db, s) => new ChatHandoffNotificationHandler(db, s, NullLogger<ChatHandoffNotificationHandler>.Instance),
            nameof(ConversationHandedOff),
            new ConversationHandedOff(ConversationId.New(), portfolioId, feedbackId, night), night, heldUntil);
        Check.True(morning?.Subject == "Somebody wants to reach you",
            "and delivered when it comes round again at eight");

        Check.Section("Ops / the webhook gate signs the body");

        var closed = new OpsOptions();
        Check.True(OpsWebhookGate.Check(closed, "sha256=anything", "{}") == OpsWebhookAdmission.NotConfigured,
            "with no secret configured the route is not open");

        var open = new OpsOptions { WebhookSecret = "s3cret" };
        var body = "{\"workflow\":\"verify\",\"runUrl\":\"https://ci.example/1\"}";
        var good = OpsWebhookGate.Sign("s3cret", body);

        Check.True(OpsWebhookGate.Check(open, null, body) == OpsWebhookAdmission.Refused, "a missing signature is refused");
        Check.True(OpsWebhookGate.Check(open, "sha256=" + good, body + " ") == OpsWebhookAdmission.Refused,
            "a signature over a different body is refused");
        Check.True(OpsWebhookGate.Check(open, "sha256=" + good, body) == OpsWebhookAdmission.Accepted,
            "the right one is let in, the way GitHub writes it");
        Check.True(OpsWebhookGate.Check(open, good.ToUpperInvariant(), body) == OpsWebhookAdmission.Accepted,
            "and without the prefix, in either case");

        Check.Section("Ops / a failed run reaches the outbox, a green one does not");

        using var green = JsonDocument.Parse(
            "{\"action\":\"completed\",\"workflow_run\":{\"name\":\"verify\",\"conclusion\":\"success\",\"html_url\":\"https://github.com/x/y/actions/runs/1\"}}");
        using var red = JsonDocument.Parse(
            "{\"action\":\"completed\",\"workflow_run\":{\"name\":\"verify\",\"conclusion\":\"failure\",\"html_url\":\"https://github.com/x/y/actions/runs/2\"}}");
        using var own = JsonDocument.Parse("{\"workflow\":\"deploy\",\"runUrl\":\"https://ci.example/7\"}");
        using var junk = JsonDocument.Parse("{\"hello\":\"world\"}");

        await using (var db = harness.NewContext())
        {
            var reporter = new BuildFailureReporter(db, clock, NullLogger<BuildFailureReporter>.Instance);
            var before = await db.Outbox.CountAsync(m => m.Type == nameof(BuildFailed));

            Check.True(await reporter.Report(green.RootElement, default) == BuildFailureOutcome.Ignored,
                "a run that passed is ignored");
            Check.True(await db.Outbox.CountAsync(m => m.Type == nameof(BuildFailed)) == before,
                "and writes nothing");

            Check.True(await reporter.Report(red.RootElement, default) == BuildFailureOutcome.Raised,
                "a run that failed is raised");

            var portfolios = await db.Portfolios.CountAsync();
            var raised = await db.Outbox.Where(m => m.Type == nameof(BuildFailed)).ToListAsync();

            Check.True(raised.Count - before == portfolios,
                $"once per portfolio ({raised.Count - before} for {portfolios})");
            Check.True(raised.Any(m => m.Payload.Contains("actions/runs/2", StringComparison.Ordinal)),
                "with the run's own URL in the payload");

            Check.True(await reporter.Report(own.RootElement, default) == BuildFailureOutcome.Raised,
                "a pipeline that is not GitHub says it in its own two words");
            Check.True(await reporter.Report(junk.RootElement, default) == BuildFailureOutcome.Malformed,
                "and a body that is neither is reported as such");
        }
    }

    /// <summary>An owner who routes all three kinds to email, with a night that is quiet.</summary>
    private static async Task<PortfolioId> Seed(SqliteHarness harness, FixedClock clock)
    {
        await using var db = harness.NewContext();

        var owner = User.Register(
            EmailAddress.Create("kinds-owner@example.com").Value, "Owner", UserRole.Owner, clock).Value;

        var portfolio = Portfolio.Create(
            owner.Id, Slug.Create("kinds-owner").Value,
            Profile.Create("Owner", "Developer").Value,
            ContactInfo.Create(EmailAddress.Create("kinds-owner@example.com").Value).Value).Value;

        var settings = NotificationSettings.Create(portfolio.Id).Value;
        var night = QuietHours.Create(new TimeOnly(23, 0), new TimeOnly(8, 0)).Value;

        foreach (var kind in new[] { NotificationKind.HighIntentVisitor, NotificationKind.BuildFailed, NotificationKind.ChatHandoff })
            Check.Ok(settings.Set(NotificationPreference.Create(kind, new[] { Channel.Email }, night, Urgency.Low).Value),
                $"the owner routes {kind} to email, quiet at night");

        db.Users.Add(owner);
        db.Portfolios.Add(portfolio);
        db.NotificationSettings.Add(settings);
        await db.SaveChangesAsync();

        return portfolio.Id;
    }

    /// <summary>Drives a real handler the way the dispatcher would, and records what went out.</summary>
    private static async Task<(string Address, string Subject, string Body)?> Deliver(
        SqliteHarness harness,
        Func<FolioDbContext, INotificationSender[], NotificationHandler> make,
        string type, object payload, DateTimeOffset at, DateTimeOffset? scheduledFor = null)
    {
        await using var db = harness.NewContext();

        var recorder = new Recorder();
        var handler = make(db, new INotificationSender[] { recorder });

        await handler.Handle(new OutboxMessage
        {
            MessageId = Guid.NewGuid(),
            Type = type,
            Payload = JsonStore.WriteObject(payload),
            OccurredAt = at,
            NextAttemptAt = scheduledFor,
        }, CancellationToken.None);

        return recorder.Sent;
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
