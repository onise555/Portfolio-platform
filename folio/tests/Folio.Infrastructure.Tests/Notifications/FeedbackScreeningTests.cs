using Folio.Application.Abstractions;
using Folio.Application.Feedbacks;
using Folio.Domain.Common;
using Folio.Domain.Feedbacks;
using Folio.Domain.Portfolios;
using Folio.Domain.Users;
using Folio.Infrastructure.Moderation;
using Folio.Infrastructure.Outbox;
using Folio.Infrastructure.Persistence;
using Folio.Infrastructure.Persistence.Repositories;
using Folio.TestKit;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Folio.Infrastructure.Tests;

/// <summary>
/// SPEC §3.5 at the outbox: with Moderation:Automatic on, a submission is screened as it lands;
/// off, or with no model, or with a model that cannot answer, it stays exactly where it was.
/// </summary>
public static class FeedbackScreeningTests
{
    public static async Task Run(SqliteHarness harness, FixedClock clock)
    {
        Check.Section("Moderation / every submission screened as it lands, when asked");

        var (portfolioId, spamId, fineId) = await Seed(harness, clock);

        var untouched = await ScreenOnce(harness, clock, spamId, new Moderator(), automatic: false);
        Check.True(untouched.Status == ModerationStatus.Pending && untouched.Screening is null,
            "with the switch off a submission is nobody's but the owner's");

        var noModel = await ScreenOnce(harness, clock, spamId, new Moderator { Available = false }, automatic: true);
        Check.True(noModel.Status == ModerationStatus.Pending && noModel.Screening is null,
            "and with no model, the same");

        var down = await ScreenOnce(harness, clock, spamId, new Moderator { Answers = false }, automatic: true);
        Check.True(down.Status == ModerationStatus.Pending && down.Screening is null,
            "a model that is down leaves it pending, with nothing thrown and nothing retried");

        var rejected = await ScreenOnce(harness, clock, spamId, new Moderator(), automatic: true);
        Check.True(rejected.Status == ModerationStatus.Rejected && rejected.Screening == ScreeningOutcome.Rejected
                   && rejected.RejectionReason == "Advertising, not feedback.",
            "switched on, spam is rejected before the owner sees it");

        var again = await ScreenOnce(harness, clock, spamId, new Moderator(), automatic: true);
        Check.True(again.ScreenedAt == rejected.ScreenedAt, "a redelivered message screens nothing twice");

        var published = await ScreenOnce(harness, clock, fineId, new Moderator(), automatic: true);
        Check.True(published.Status == ModerationStatus.Published && published.Screening == ScreeningOutcome.Published,
            "and a plain question is published outright");

        Check.Section("Moderation / the model's answer, read strictly");

        Check.True(ModelFeedbackModerator.Parse("{\"verdict\":\"reject\",\"reason\":\"Spam.\"}") is { Verdict: ScreeningVerdict.Reject, Reason: "Spam." },
            "a JSON verdict is read");
        Check.True(ModelFeedbackModerator.Parse("```json\n{\"verdict\": \"Escalate\", \"reason\": \"Names a third party.\"}\n```") is { Verdict: ScreeningVerdict.Escalate },
            "fenced and capitalised, still read");
        Check.True(ModelFeedbackModerator.Parse("{\"verdict\":\"delete\",\"reason\":\"x\"}") is null,
            "a verdict that is not one of the three is no verdict");
        Check.True(ModelFeedbackModerator.Parse("{\"verdict\":\"publish\"}") is null,
            "and one without a reason is no verdict, because the owner reads the reason");
        Check.True(ModelFeedbackModerator.Parse("Sure! This looks fine to me.") is null,
            "prose is not an answer");
    }

    private static async Task<Feedback> ScreenOnce(
        SqliteHarness harness, FixedClock clock, FeedbackId feedbackId, Moderator moderator, bool automatic)
    {
        await using (var db = harness.NewContext())
        {
            var feedback = new FeedbackRepository(db);
            var portfolios = new PortfolioRepository(db);
            var uow = new EfUnitOfWork(db);
            var handler = new FeedbackScreeningHandler(
                Options.Create(new ModerationOptions { Automatic = automatic }), moderator, feedback, portfolios,
                new ScreenFeedbackHandler(feedback, portfolios, moderator, uow, clock),
                NullLogger<FeedbackScreeningHandler>.Instance);

            var portfolioId = (await feedback.GetById(feedbackId, default))!.PortfolioId;
            await handler.Handle(new OutboxMessage
            {
                Type = nameof(FeedbackSubmitted),
                Payload = JsonStore.Write(new FeedbackSubmitted(feedbackId, portfolioId, clock.UtcNow)),
                OccurredAt = clock.UtcNow,
            }, default);
        }

        await using (var db = harness.NewContext())
            return (await new FeedbackRepository(db).GetById(feedbackId, default))!;
    }

    private static async Task<(PortfolioId, FeedbackId Spam, FeedbackId Fine)> Seed(SqliteHarness harness, FixedClock clock)
    {
        await using var db = harness.NewContext();

        var owner = User.Register(EmailAddress.Create("screen-owner@example.com").Value, "Owner", UserRole.Owner, clock).Value;
        var portfolio = Portfolio.Create(owner.Id, Slug.Create("screen-owner").Value,
            Profile.Create("Owner", "Developer").Value,
            ContactInfo.Create(EmailAddress.Create("screen-owner@example.com").Value).Value).Value;

        var spam = Feedback.Submit(portfolio.Id, FeedbackPolicy.Default, FeedbackTarget.ForPortfolio(),
            FeedbackKind.Question, Author.Create("Bot").Value, null,
            FeedbackBody.Create("Buy followers now, best prices.").Value, clock).Value;
        var fine = Feedback.Submit(portfolio.Id, FeedbackPolicy.Default, FeedbackTarget.ForPortfolio(),
            FeedbackKind.Question, Author.Create("Lee").Value, null,
            FeedbackBody.Create("Which renderer did the short use?").Value, clock).Value;

        db.Users.Add(owner);
        db.Portfolios.Add(portfolio);
        db.Feedbacks.AddRange(spam, fine);
        await db.SaveChangesAsync();

        return (portfolio.Id, spam.Id, fine.Id);
    }

    private sealed class Moderator : IFeedbackModerator
    {
        public bool Available { get; init; } = true;
        public bool Answers { get; init; } = true;

        public bool IsAvailable => Available;

        public Task<ModerationVerdict?> Screen(Feedback feedback, CancellationToken ct) =>
            Task.FromResult(!Answers ? null
                : feedback.Body.Value.Contains("buy", StringComparison.OrdinalIgnoreCase)
                    ? new ModerationVerdict(ScreeningVerdict.Reject, "Advertising, not feedback.")
                    : new ModerationVerdict(ScreeningVerdict.Publish, "An ordinary note from a visitor."));
    }
}
