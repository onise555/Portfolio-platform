using Folio.Application.Abstractions;
using Folio.Domain.Common;
using Folio.Domain.Notifications;
using Folio.Domain.Portfolios;
using Folio.Domain.Users;
using Folio.Infrastructure.Notifications;
using Folio.Infrastructure.Outbox;
using Folio.Infrastructure.Persistence;
using Folio.TestKit;
using Microsoft.Extensions.Logging.Abstractions;

namespace Folio.Infrastructure.Tests;

/// <summary>
/// Somebody asked for the CV, and the owner hears about it - with the address.
///
/// <para>SPEC 20 describes <c>send_cv</c> as two things: the visitor gets a signed expiring link,
/// and the owner gets a notification. Only the first was built. <c>NotificationKind.CvRequested</c>
/// sat in the enum with a signed-off allowance saying it could not be raised because the CV is a
/// public GET and notifying on every fetch would report crawlers - which is true of the GET and
/// not of the request, where a person types an address, passes an MX check and a rate limit.</para>
///
/// <para>What is asserted here is the part that makes the notification worth sending. "Somebody
/// asked for your CV" without the address tells the owner something happened and leaves them
/// unable to answer it, and that is the version this would have quietly become.</para>
/// </summary>
public static class CvRequestedNotificationTests
{
    public static async Task Run(SqliteHarness harness, FixedClock clock)
    {
        Check.Section("Notifications / somebody asked for the CV");

        var portfolioId = await Seed(harness, clock);

        var sent = await Deliver(harness, portfolioId, "recruiter@studio.example", "Nino", null);

        Check.True(sent is not null, "the owner is notified when somebody asks for the CV");

        Check.True(sent?.Body.Contains("recruiter@studio.example", StringComparison.Ordinal) == true,
            sent?.Body.Contains("recruiter@studio.example", StringComparison.Ordinal) == true
                ? "and the message carries the address they gave, which is the part that can be "
                  + "acted on"
                : $"the notification does not say who asked - ({sent?.Body})");

        Check.True(sent?.Body.Contains("Nino", StringComparison.Ordinal) == true,
            "and their name when they left one");

        // The name is optional on the request. A notification that reads "  (addr)" or drops the
        // address along with the missing name is the shape this catches.
        var anonymous = await Deliver(harness, portfolioId, "quiet@studio.example", null, null);

        Check.True(anonymous?.Body.Contains("quiet@studio.example", StringComparison.Ordinal) == true,
            "somebody who gave no name is still identified by their address");

        // What they wrote in the box, when they wrote anything. It is the difference between
        // "somebody asked" and "a studio hiring for gameplay asked".
        var withContext = await Deliver(
            harness, portfolioId, "lead@studio.example", "Dato", "Hiring for a gameplay role.");

        Check.True(withContext?.Body.Contains("Hiring for a gameplay role.", StringComparison.Ordinal) == true,
            "and what they said about why, when they said anything");

        Check.True(anonymous?.Body.Contains("They said", StringComparison.Ordinal) != true,
            "while a request with nothing written invents nothing");

        // Every notification handler honours the owner's routing, and this one is worth checking
        // rather than assuming: a handler that sent regardless would work perfectly in every test
        // and ignore the settings page in production.
        var unrouted = await Seed(harness, clock, route: false);
        var silence = await Deliver(harness, unrouted, "nobody@studio.example", null, null);

        Check.True(silence is null,
            silence is null
                ? "and an owner who has not routed this kind hears nothing"
                : "the notification went out to an owner who never routed it - the settings page "
                  + "is decoration");
    }

    private static async Task<PortfolioId> Seed(
        SqliteHarness harness, FixedClock clock, bool route = true)
    {
        await using var db = harness.NewContext();

        var slug = route ? "cv-owner" : "cv-owner-unrouted";

        var owner = User.Register(
            EmailAddress.Create($"{slug}@example.com").Value, "Owner", UserRole.Owner, clock).Value;

        Check.Ok(owner.SetPreferences("UTC", "en", null), "the owner's clock and language");

        var portfolio = Portfolio.Create(
            owner.Id, Slug.Create(slug).Value,
            Profile.Create("Owner", "Developer").Value,
            ContactInfo.Create(EmailAddress.Create($"{slug}@example.com").Value).Value).Value;

        var settings = NotificationSettings.Create(portfolio.Id).Value;

        if (route)
        {
            // Email, any urgency, no quiet hours - so routing cannot be the reason nothing arrives.
            Check.Ok(settings.Set(NotificationPreference.Create(
                    NotificationKind.CvRequested, new[] { Channel.Email }, null, Urgency.Low).Value),
                "and routes CV requests to email at any hour");
        }

        db.Users.Add(owner);
        db.Portfolios.Add(portfolio);
        db.NotificationSettings.Add(settings);
        await db.SaveChangesAsync();

        return portfolio.Id;
    }

    /// <summary>Drives the real handler the way the dispatcher would, and records what went out.</summary>
    private static async Task<(string Address, string Subject, string Body)?> Deliver(
        SqliteHarness harness, PortfolioId portfolioId, string email, string? name, string? context)
    {
        await using var db = harness.NewContext();
        var recorder = new Recorder();

        var handler = new CvRequestedNotificationHandler(
            db, new INotificationSender[] { recorder },
            NullLogger<CvRequestedNotificationHandler>.Instance);

        await handler.Handle(new OutboxMessage
        {
            MessageId = Guid.NewGuid(),
            Type = nameof(CvRequested),
            Payload = JsonStore.WriteObject(
                new CvRequested(portfolioId, email, name, context, DateTimeOffset.UtcNow)),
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
