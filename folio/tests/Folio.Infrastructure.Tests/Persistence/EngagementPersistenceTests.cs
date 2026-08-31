using Folio.Domain.Common;
using Folio.Domain.Feedbacks;
using Folio.Domain.Media;
using Folio.Domain.Presentation;
using Folio.Domain.Sharing;
using Folio.TestKit;
using Folio.TestKit.Fixtures;
using Microsoft.EntityFrameworkCore;

namespace Folio.Infrastructure.Tests;

public static class EngagementPersistenceTests
{
    public static async Task Run(SqliteHarness harness, FixedClock clock, PortfolioId portfolioId, WorkItemId projectId)
    {
        Check.Section("Feedback, share links, theme");

        await using (var db = harness.NewContext())
        {
            var portfolio = await db.Portfolios.FirstAsync(p => p.Id == portfolioId);

            var feedback = Feedback.Submit(portfolioId, portfolio.FeedbackPolicy,
                FeedbackTarget.ForWorkItem(projectId), FeedbackKind.Testimonial,
                Author.Create("Chris", EmailAddress.Create("chris@example.com").Value, null, "Client").Value,
                Rating.Create(5).Value,
                FeedbackBody.Create("Fast, reliable delivery across episodes.").Value, clock,
                consentsToPublication: true).Value;
            feedback.Approve(clock);
            feedback.ReplyTo("Thank you, Chris!", clock);
            db.Feedbacks.Add(feedback);

            var link = ShareLink.Create(portfolioId, "TBC Bank — Backend role",
                clock.UtcNow.AddDays(7), clock, new[] { projectId },
                "These projects match your vacancy.", AudienceLens.Recruiter).Value.Link;
            link.RecordView(clock);
            db.ShareLinks.Add(link);

            var white = Color.FromHex("#FFFFFF").Value;
            var theme = PresentationProfile.Create(portfolioId, "Noir",
                ThemePalette.Create(white, white, Color.FromHex("#1A1A1A").Value,
                    Color.FromHex("#949494").Value, Color.FromHex("#949494").Value,
                    Color.FromHex("#E2E2E2").Value).Value,
                null,
                FontFamily.Create("Space Grotesk", FontFallback.Sans).Value,
                FontFamily.Create("Inter", FontFallback.Sans).Value,
                TypeScale.Create(new[] { 13, 16, 20, 25, 31, 39 }).Value,
                SpacingScale.Create(new[] { 4, 8, 16, 24, 40, 64 }).Value,
                RadiusScale.Create(new[] { 0, 6, 12, 24 }).Value,
                MotionTokens.Create(MotionFixtures.Ms(150), MotionFixtures.Ms(300), MotionFixtures.Ms(500),
                    Domain.Composition.Easing.Standard, MotionIntensity.Standard).Value).Value;
            db.PresentationProfiles.Add(theme);

            db.MediaAssets.Add(MediaAsset.Create(UserId.New(), MediaKind.Image, "covers/subtitle.png",
                "Subtitle Translator cover", 1200, 630).Value);

            await db.SaveChangesAsync();

            portfolio.SetTheme(theme.Id, clock);
            await db.SaveChangesAsync();
        }

        await using (var db = harness.NewContext())
        {
            var feedback = await db.Feedbacks.FirstAsync();
            Check.True(feedback.ConsentedAt is not null,
                "the moment the author consented survives a round trip");
            Check.True(feedback.Status == ModerationStatus.Published && feedback.Reply!.Text == "Thank you, Chris!",
                "feedback status and owner reply restored");
            Check.True(feedback.Author.Email!.Value == "chris@example.com" && feedback.Rating!.Value.Value == 5,
                "author and rating restored");
            Check.True(feedback.Target.Kind == TargetKind.WorkItem && feedback.Target.WorkItemId == projectId,
                "feedback target restored");

            var link = await db.ShareLinks.FirstAsync();
            Check.True(link.Token.Hash.Length >= 40 && link.Lens == AudienceLens.Recruiter,
                "share token and lens restored");
            Check.True(link.Highlighted.Count == 1 && link.ViewCount == 1, "highlighted items and views restored");

            var theme = await db.PresentationProfiles.FirstAsync();
            Check.True(theme.TypeScale.SizesPx.Count == 6 && theme.Motion.Medium.Milliseconds == 300,
                "theme scales and motion tokens restored");
            Check.True(theme.Light.Text.R == 0x1A, "palette colors restored from hex");

            var portfolio = await db.Portfolios.FirstAsync(p => p.Id == portfolioId);
            Check.True(portfolio.ThemeId == theme.Id, "portfolio theme link restored");

            var asset = await db.MediaAssets.FirstAsync();
            Check.True(asset.AltText == "Subtitle Translator cover" && asset.Width == 1200,
                "media asset restored");
        }
    }
}
