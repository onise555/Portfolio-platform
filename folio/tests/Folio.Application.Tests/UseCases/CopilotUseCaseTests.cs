using Folio.Application.Abstractions;
using Folio.Application.Contracts;
using Folio.Application.Copilot;
using Folio.Application.Feedbacks;
using Folio.Application.Sharing;
using Folio.Domain.Common;
using Folio.Domain.Feedbacks;
using Folio.Domain.Taxonomy;
using Folio.Domain.Visits;
using Folio.TestKit;

namespace Folio.Application.Tests;

/// <summary>SPEC 16.3 and 12.3: the week in numbers, what is worth attention, a reply to edit, and the interview's link.</summary>
public static class CopilotUseCaseTests
{
    public static async Task Run(TestWorld w, Guid owner, Guid portfolioId)
    {
        Check.Section("Copilot / the week in one sentence");

        var pid = new PortfolioId(portfolioId);
        var monday = new DateOnly(2026, 7, 20);
        Check.True(Digests.WeekStartOf(new DateOnly(2026, 7, 26)) == monday && Digests.WeekStartOf(monday) == monday,
            "a week starts on the Monday on or before the day");

        var thisWeek = new[] { VisitFixtures.Rollup(pid, monday, 200), VisitFixtures.Rollup(pid, monday.AddDays(2), 140, "news.ycombinator.com", "/work/ledger", cvDownloads: 3) };
        var lastWeek = new[] { VisitFixtures.Rollup(pid, monday.AddDays(-7), 243) };
        var digest = Digests.Build(monday, thisWeek, lastWeek, pendingFeedback: 2);
        Check.True(digest.Visits == 340 && digest.VisitsBefore == 243 && digest.ChangePercent == 40,
            $"340 visits against 243 is +40% ({digest.Visits} / {digest.VisitsBefore} / {digest.ChangePercent})");
        Check.True(digest.TopReferrer == "www.linkedin.com" && digest.TopPage == "/work/subtitle-translator" && digest.CvDownloads == 3,
            $"the top source and page are summed across the week ({digest.TopReferrer} / {digest.TopPage})");
        Check.True(digest.Sentence == "340 visits, +40% on the week before; top source www.linkedin.com; top page /work/subtitle-translator; 3 CV downloads; 2 feedback items waiting.",
            $"and SPEC 16.3's sentence is the one it gives ({digest.Sentence})");
        Check.True(Digests.Georgian(digest).StartsWith("340 ვიზიტი, +40% წინა კვირასთან", StringComparison.Ordinal), "in Georgian too");

        var quiet = Digests.Build(monday, Array.Empty<VisitDailyRollup>(), Array.Empty<VisitDailyRollup>(), 0);
        Check.True(quiet.ChangePercent is null && quiet.Sentence == "0 visits.", $"a week with nothing says so without a percentage ({quiet.Sentence})");
        var first = Digests.Build(monday, thisWeek, Array.Empty<VisitDailyRollup>(), 0);
        Check.True(first.ChangePercent is null && first.Sentence.StartsWith("340 visits, none the week before", StringComparison.Ordinal),
            "and a first week has nothing to compare against rather than infinity");

        Check.Section("Copilot / a jump, a page that does not convert, a queue");

        var window = Enumerable.Range(0, 14).Select(i =>
            VisitFixtures.Rollup(pid, monday.AddDays(-13 + i), i == 8 ? 60 : 5, i == 8 ? "news.ycombinator.com" : "www.linkedin.com")).ToList();
        var insights = Insights.From(window, pendingFeedback: 1, days: 14);
        var anomaly = insights.FirstOrDefault(i => i.Kind == "anomaly");
        Check.True(anomaly is not null && anomaly.Text.Contains("60 visits", StringComparison.Ordinal) && anomaly.Text.Contains("news.ycombinator.com", StringComparison.Ordinal)
                   && anomaly.Path!.StartsWith("/admin/visits?day=", StringComparison.Ordinal),
            $"a day twelve times the others is a jump, named with its source ({anomaly?.Text})");
        Check.True(insights.Count(i => i.Kind == "anomaly") == 1, "and the ordinary days are not");
        var conversion = insights.FirstOrDefault(i => i.Kind == "conversion");
        Check.True(conversion is not null && conversion.Text.Contains("/work/subtitle-translator", StringComparison.Ordinal) && conversion.Text.Contains("nobody downloaded the CV", StringComparison.Ordinal),
            $"the busiest page in a fortnight with no CV download is the insight ({conversion?.Text})");
        Check.True(insights.Any(i => i.Kind == "queue" && i.Text == "1 feedback item is waiting in the queue." && i.Path == "/admin/feedback"),
            "and the queue is counted");
        Check.True(Insights.From(Array.Empty<VisitDailyRollup>(), 0, 14) is [{ Kind: "quiet" }], "no visits at all is its own insight");
        var converting = Insights.From(new[] { VisitFixtures.Rollup(pid, monday, 50, cvDownloads: 2) }, 0, 14);
        Check.True(converting.All(i => i.Kind != "conversion" && i.Kind != "anomaly"), "a page that converts, on an ordinary day, raises nothing");

        var insightsHandler = new GetInsightsHandler(w.Portfolios, w.Rollups, w.Feedback, w.Clock);
        Check.Fails(await insightsHandler.Handle(new GetInsightsQuery(Guid.NewGuid(), portfolioId), default),
            "portfolio.forbidden", "a stranger cannot read the owner's week");
        w.Rollups.Items.AddRange(window);
        var read = await insightsHandler.Handle(new GetInsightsQuery(owner, portfolioId), default);
        Check.True(read.IsSuccess && read.Value.Digest.WeekStart == Digests.WeekStartOf(DateOnly.FromDateTime(w.Clock.UtcNow.UtcDateTime))
                   && read.Value.Insights.Count >= 1,
            "the owner reads this week's digest and the window's insights");
        w.Rollups.Items.RemoveAll(r => window.Contains(r));

        Check.Section("Copilot / a reply to edit, never posted");

        var feedback = Feedback.Submit(pid, FeedbackPolicy.Default, FeedbackTarget.ForPortfolio(), FeedbackKind.Testimonial,
            Author.Create("Nino", EmailAddress.Create("nino@example.com").Value).Value, Rating.Create(5).Value,
            FeedbackBody.Create("Delivered the pipeline on time, and explained every decision.").Value, w.Clock).Value;
        w.Feedback.Items[feedback.Id] = feedback;
        var question = Feedback.Submit(pid, FeedbackPolicy.Default, FeedbackTarget.ForPortfolio(), FeedbackKind.Question,
            Author.Create("Anon").Value, null, FeedbackBody.Create("Which renderer did the short use?").Value, w.Clock).Value;
        w.Feedback.Items[question.Id] = question;

        var ownerName = w.Portfolios.Items[pid].Profile.FullName;
        var template = ReplyDrafts.Template(feedback, ownerName);
        Check.True(template.StartsWith("Hello Nino,", StringComparison.Ordinal) && template.Contains("kind words", StringComparison.Ordinal) && template.EndsWith(ownerName, StringComparison.Ordinal),
            $"a five-star testimonial gets thanks for the kind words, signed ({template.Split('\n')[0]})");
        var asked = ReplyDrafts.Template(question, ownerName);
        Check.True(asked.StartsWith("Hello,", StringComparison.Ordinal) && asked.Contains("[Answer the question here.]", StringComparison.Ordinal),
            "an anonymous question gets a placeholder for the answer, not an invented one");

        var drafter = new ScriptedDrafter();
        var draft = new DraftFeedbackReplyHandler(w.Feedback, w.Portfolios, drafter);
        Check.Fails(await draft.Handle(new DraftFeedbackReplyQuery(Guid.NewGuid(), feedback.Id.Value), default),
            "portfolio.forbidden", "a stranger cannot draft the owner's replies");
        var byTemplate = await draft.Handle(new DraftFeedbackReplyQuery(owner, feedback.Id.Value), default);
        Check.True(byTemplate.IsSuccess && byTemplate.Value.DraftedBy == "template" && byTemplate.Value.Text == template,
            "without a model the template drafts");
        drafter.Answer = "Thank you, Nino. The pipeline was the interesting part.";
        var byModel = await draft.Handle(new DraftFeedbackReplyQuery(owner, feedback.Id.Value), default);
        Check.True(byModel.IsSuccess && byModel.Value.DraftedBy == "model" && byModel.Value.Text == drafter.Answer,
            "with one, the model does");
        Check.True(w.Feedback.Items[feedback.Id].Reply is null, "and nothing was posted either way");

        Check.Section("Copilot / the vacancy against the work, and the link for the interview");

        var terms = InterviewMatcher.Terms("Senior Unity Developer\nWe are looking for a Unity developer with C# and shader experience for a mobile studio.");
        Check.True(terms.Contains("unity") && terms.Contains("c#") && terms.Contains("shader") && !terms.Contains("looking") && !terms.Contains("experience") && !terms.Contains("for"),
            $"the vacancy's words, minus the ones every vacancy has ({string.Join(", ", terms)})");

        var unity = Technology.Create("Unity", "unity", TechCategory.Framework).Value;
        w.Technologies.Items[unity.Id] = unity;
        var game = Some.WorkItem().In(pid).Titled("Lantern Run").At("lantern-run")
            .Summarised("A mobile runner with hand-written shaders.").WithCode().Published(w.Clock).Build();
        var film = Some.WorkItem().In(pid).Titled("Signal Loss").At("signal-loss")
            .Summarised("A short film about a lighthouse.").WithFilm().Published(w.Clock).Build();
        var unityDraft = Some.WorkItem().In(pid).Titled("Unity Toolkit").At("unity-toolkit")
            .Summarised("Editor tools, unpublished.").WithCode().Build();
        w.Work.Items[game.Id] = game;
        w.Work.Items[film.Id] = film;
        w.Work.Items[unityDraft.Id] = unityDraft;

        var matched = InterviewMatcher.Match(terms, new[] { game, film },
            item => item.Id == game.Id ? new[] { "Unity", "C#" } : Array.Empty<string>());
        Check.True(matched.Count == 1 && matched[0].Slug == "lantern-run" && matched[0].Terms.Contains("unity") && matched[0].Terms.Contains("shader") && matched[0].Score >= 5,
            $"the runner matches on its stack and its summary, the film on nothing ({matched.Count}, {matched.FirstOrDefault()?.Score})");

        var links = new CannedHandler<CreateShareLinkCommand, ShareLinkCreatedDto>(c =>
            Result<ShareLinkCreatedDto>.Ok(new ShareLinkCreatedDto(Guid.NewGuid(), "tok", "/s/tok")));
        var prep = new PrepareInterviewHandler(w.Portfolios, w.Work, w.Technologies, links, w.Clock);
        Check.Fails(await prep.Handle(new PrepareInterviewCommand(Guid.NewGuid(), portfolioId, "Unity developer"), default),
            "portfolio.forbidden", "a stranger cannot prepare the owner's interview");
        Check.Fails(await prep.Handle(new PrepareInterviewCommand(owner, portfolioId, "for the and"), default),
            "copilot.job_text_required", "a vacancy with no words of its own is refused");
        Check.Fails(await prep.Handle(new PrepareInterviewCommand(owner, portfolioId, "Senior Haskell compiler engineer"), default),
            "copilot.no_match", "and one nothing published answers says so rather than linking everything");

        var preview = await prep.Handle(new PrepareInterviewCommand(owner, portfolioId,
            "Senior Unity Developer\nUnity, C#, shaders, mobile.", Create: false), default);
        Check.True(preview.IsSuccess && preview.Value.ShareLinkId is null && preview.Value.Matches.Any(m => m.Slug == "lantern-run")
                   && preview.Value.Matches.All(m => m.Slug != "unity-toolkit") && links.Received.Count == 0,
            "a preview lists the published matches and mints nothing");

        var prepared = await prep.Handle(new PrepareInterviewCommand(owner, portfolioId,
            "Senior Unity Developer\nUnity, C#, shaders, mobile.", Days: 14), default);
        Check.True(prepared.IsSuccess && prepared.Value.Url == "/s/tok" && prepared.Value.Label == "Senior Unity Developer",
            "creating makes the link, labelled by the vacancy's first line");
        var command = links.Received.Single();
        Check.True(command.HighlightedWorkItems.SequenceEqual(prepared.Value.Matches.Select(m => m.Id)) && command.Lens == "Recruiter"
                   && command.ExpiresAt == w.Clock.UtcNow.AddDays(14) && command.IntroMessage!.Contains("Senior Unity Developer", StringComparison.Ordinal),
            "with the matches first, the recruiter's lens, the expiry asked for and a note that says what it is for");

        w.Work.Items.Remove(game.Id);
        w.Work.Items.Remove(film.Id);
        w.Work.Items.Remove(unityDraft.Id);
        w.Feedback.Items.Remove(feedback.Id);
        w.Feedback.Items.Remove(question.Id);
    }

    private sealed class ScriptedDrafter : IReplyDrafter
    {
        public string? Answer { get; set; }
        public bool IsAvailable => Answer is not null;
        public Task<string?> Draft(Feedback feedback, string ownerName, CancellationToken ct) => Task.FromResult(Answer);
    }
}
