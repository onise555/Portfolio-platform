using Folio.Domain.Common;
using Folio.Domain.Composition;
using Folio.Domain.Portfolios;
using Folio.Domain.Work;
using Folio.Domain.Work.Facets;
using Folio.TestKit;
using Folio.TestKit.Fixtures;
using Microsoft.EntityFrameworkCore;

namespace Folio.Infrastructure.Tests;

public static class PortfolioPersistenceTests
{
    public static async Task<PortfolioId> Run(SqliteHarness harness, FixedClock clock)
    {
        Check.Section("Portfolio round-trip");

        PortfolioId portfolioId;

        await using (var db = harness.NewContext())
        {
            var profile = Profile.Create("Onise", "Fullstack .NET / Angular Developer",
                bio: "I build things end to end.", location: "Tbilisi, Georgia",
                availability: AvailabilityStatus.OpenToBoth, availabilityNote: "Open to offers").Value;

            var contact = ContactInfo.Create(
                EmailAddress.Create("onise@example.com").Value,
                new[]
                {
                    SocialLink.Create(SocialKind.GitHub, WebUrl.Create("https://github.com/onise").Value).Value,
                    SocialLink.Create(SocialKind.Upwork, WebUrl.Create("https://upwork.com/onise").Value).Value
                },
                PhoneNumber.Create("+995555123456").Value,
                WebUrl.Create("https://cal.com/onise").Value).Value;

            var portfolio = Portfolio.Create(UserId.New(), Slug.Create("onise").Value, profile, contact).Value;

            var styledSection = new PortfolioSection(SectionKind.Work,
                Slug.Create("engineering").Value, 0, true, "Selected Work",
                WorkFilter.Create(new[] { FacetKind.Code }).Value,
                Layout: LayoutSpec.Create(LayoutPrimitive.Grid, grid: GridSpec.Create(3, 24).Value).Value,
                Motion: MotionFixtures.SafeFade(),
                Style: StyleSpec.Create(SemanticTag.Article, fontStep: 2,
                    backgroundRole: ColorRole.Surface, paddingStep: 4, maxWidthPx: 720).Value);

            portfolio.ReplaceSections(new[]
            {
                styledSection,
                new PortfolioSection(SectionKind.About, Slug.Create("about").Value, 1, true, null, WorkFilter.All)
            }, clock);

            portfolio.ReplaceExperience(new[]
            {
                ExperienceEntry.Create("Freelance Fullstack Developer", "Upwork",
                    DateRange.Create(new DateOnly(2025, 1, 1), null).Value,
                    type: EmploymentType.Freelance,
                    highlights: new[] { "Chrome extension with 392 tests", "Cloudflare Worker backend" }).Value
            }, clock);
            portfolio.ReplaceLanguages(new[]
            {
                LanguageSkill.Create("Georgian", LanguageProficiency.Native).Value,
                LanguageSkill.Create("English", LanguageProficiency.Professional).Value
            }, clock);
            portfolio.ReplaceSkillEmphases(new[]
            {
                SkillEmphasis.Create(TechnologyId.New(), SkillTier.Primary, "3 projects", SkillLevel.Advanced,
                    evidence: new[] { WorkItemId.New() }).Value
            }, clock);
            portfolio.ReplaceAwards(new[]
            {
                AwardEntry.Create("Best Short", "Tbilisi Film Week", new DateOnly(2025, 5, 1)).Value
            }, clock);
            portfolio.UpdateCvSettings(CvLens.Engineer,
                CvLensSettings.Create("Backend engineer", projects: new[] { WorkItemId.New() },
                    attachPdfToFirstAnswer: true).Value, clock);
            // A face with its own bio, and the face's words in Georgian: both kept inside JSON
            // columns that existed before them, so this is also the read of an older row's shape.
            portfolio.ReplaceProfessions(new[]
            {
                Profession.Create(Slug.Create("backend").Value, "Backend engineer", "Systems that stay up",
                    new[] { DisciplineId.New() }, true, bio: "I build the parts nobody sees.").Value,
            }, clock);
            // A band on that face only, written once the face exists.
            portfolio.ReplaceSections(new[]
            {
                portfolio.Sections[0],
                portfolio.Sections[1] with { Faces = new[] { Slug.Create("backend").Value } }
            }, clock);
            portfolio.SetProfileTranslation(ProfileTranslation.Create("ka", "ბექენდ ინჟინერი", null, null, null,
                new Dictionary<string, FaceTranslation> { ["backend"] = new("სისტემები, რომლებიც არ ჩერდება", "ვაშენებ იმას, რაც არ ჩანს.") }).Value, clock);
            portfolio.Publish(clock);

            db.Portfolios.Add(portfolio);
            await db.SaveChangesAsync();
            portfolioId = portfolio.Id;
        }

        await using (var db = harness.NewContext())
        {
            var loaded = await db.Portfolios.FirstAsync(p => p.Id == portfolioId);

            Check.True(loaded.Profile.FullName == "Onise" && loaded.Profile.Location == "Tbilisi, Georgia",
                "profile survived the JSON round-trip");
            Check.True(loaded.Profile.Availability == AvailabilityStatus.OpenToBoth,
                "availability enum stored as string and restored");
            Check.True(loaded.Contact.Links.Count == 2 && loaded.Contact.Phone!.Value == "+995555123456",
                "contact links and phone restored");
            Check.True(loaded.Sections.Count == 2, "sections restored");
            Check.True(loaded.Sections.Single(s => s.Kind == SectionKind.About).Faces is [{ Value: "backend" }]
                       && loaded.Sections.Single(s => s.Kind == SectionKind.Work).Faces is null or { Count: 0 },
                "the faces a band is shown on are restored, and a band on every face stays on every face");

            var work = loaded.Sections.First(s => s.Kind == SectionKind.Work);
            Check.True(work.Layout!.Grid!.Columns == 3, "section LayoutSpec restored");
            Check.True(work.Motion!.Trigger == MotionTrigger.OnInView, "section MotionSpec restored");
            Check.True(work.Style!.Tag == SemanticTag.Article && work.Style.MaxWidthPx == 720,
                "section StyleSpec restored");
            Check.True(loaded.Experience[0].Highlights.Count == 2, "experience highlights restored");
            Check.True(loaded.Languages.Count == 2 && loaded.Skills[0].Level == SkillLevel.Advanced,
                "languages and skill level restored");
            Check.True(loaded.State == PublicationState.Published, "publication state restored");

            Check.True(loaded.Awards.Count == 1 && loaded.Awards[0].Issuer == "Tbilisi Film Week",
                "the owner's own awards restored");

            Check.True(loaded.Professions.Count == 1 && loaded.Professions[0].Bio == "I build the parts nobody sees.",
                "a face's own bio restored");
            var ka = loaded.ProfileTranslations.Single(t => t.Language == "ka");
            Check.True(ka.Faces.TryGetValue("backend", out var words) && words is { Headline: "სისტემები, რომლებიც არ ჩერდება", Bio: "ვაშენებ იმას, რაც არ ჩანს." },
                "and its words in Georgian restored with the translation");

            var engineer = loaded.CvSettings.For(CvLens.Engineer);
            Check.True(engineer.Headline == "Backend engineer" && engineer.Projects.Count == 1
                    && engineer.AttachPdfToFirstAnswer && engineer.Sections.Count == 8,
                "CV settings restored for the shaped lens");
            Check.True(loaded.CvSettings.For(CvLens.Recruiter).Headline is null
                    && loaded.CvSettings.Shaped.Count == 1,
                "and a lens never shaped still reads as the default, not as an empty row");
        }

        return portfolioId;
    }
}
