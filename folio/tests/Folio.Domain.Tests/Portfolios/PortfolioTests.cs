using Folio.Domain.Common;
using Folio.Domain.Portfolios;
using Folio.Domain.Work;
using Folio.TestKit;

namespace Folio.Domain.Tests;

public static class PortfolioTests
{
    public static Portfolio BuildDraft(string slug = "onise") =>
        Portfolio.Create(
            UserId.New(), Slug.Create(slug).Value,
            Profile.Create("Onise", "Fullstack Developer").Value,
            ContactInfo.Create(EmailAddress.Create("onise@example.com").Value).Value).Value;

    public static void Run()
    {
        Check.Section("Portfolio");

        var clock = new FixedClock();
        var owner = UserId.New();
        var slug = Slug.Create("onise").Value;
        var contact = ContactInfo.Create(EmailAddress.Create("onise@example.com").Value).Value;

        var incomplete = Profile.Create("Onise").Value;
        var portfolio = Portfolio.Create(owner, slug, incomplete, contact).Value;

        Check.True(portfolio.Sections.Count == 5, "new portfolio gets default sections");
        Check.Fails(portfolio.Publish(clock), "portfolio.profile_incomplete", "publish without headline rejected");

        var complete = Profile.Create("Onise", "Fullstack .NET / Angular Developer").Value;
        portfolio.UpdateProfile(complete, clock);

        // SPEC 6.1's fourth eviction row needs an event to fire on. Before this the profile
        // changed silently, so a renamed person kept the old name on every cached surface.
        Check.True(portfolio.DomainEvents.Any(e => e is ProfileUpdated),
            "updating the profile raises ProfileUpdated, so the caches can be evicted");

        var hidden = portfolio.Sections.Select(s => s with { IsVisible = false }).ToList();
        Check.Ok(portfolio.ReplaceSections(hidden, clock), "sections can all be hidden while draft");
        Check.Fails(portfolio.Publish(clock), "portfolio.no_visible_sections", "publish with no visible sections rejected");

        var visible = portfolio.Sections.Select(s => s with { IsVisible = true }).ToList();
        portfolio.ReplaceSections(visible, clock);
        Check.Ok(portfolio.Publish(clock), "publish succeeds when complete");
        Check.True(portfolio.DomainEvents.Any(e => e is PortfolioPublished), "publish raised PortfolioPublished");

        // The withdrawal half. Taking a portfolio down has to reach the caches at least as
        // promptly as putting it up did, and until this event existed it did not reach them at all.
        Check.Ok(portfolio.Unpublish(clock), "a published portfolio unpublishes");
        Check.True(portfolio.DomainEvents.Any(e => e is PortfolioUnpublished),
            "unpublish raised PortfolioUnpublished, so cached public surfaces are told to drop it");
        Check.Fails(portfolio.Unpublish(clock), "portfolio.not_published", "double unpublish rejected");
        Check.Ok(portfolio.Publish(clock), "and it can be published again");

        // Identity is the key now, not the kind: three Work sections are the point, two sections
        // answering to the same key are the mistake.
        var sameKind = portfolio.Sections.Select((s, i) =>
            s with { Kind = SectionKind.Work, Key = Slug.Create($"work-{i}").Value }).ToList();
        Check.Ok(portfolio.ReplaceSections(sameKind, clock), "several sections may share one kind");

        var dup = portfolio.Sections.Select(s => s with { Key = Slug.Create("about").Value }).ToList();
        Check.Fails(portfolio.ReplaceSections(dup, clock), "portfolio.sections_invalid", "duplicate section keys rejected");

        var gap = new List<PortfolioSection>
        {
            new(SectionKind.Work, Slug.Create("work").Value, 0, true, null, WorkFilter.All),
            new(SectionKind.Contact, Slug.Create("contact").Value, 2, true, null, WorkFilter.All)
        };
        Check.Fails(portfolio.ReplaceSections(gap, clock), "portfolio.sections_invalid", "gapped section orders rejected");

        var ids = Enumerable.Range(0, 5).Select(_ => WorkItemId.New()).ToList();
        Check.Fails(portfolio.SetShowcase(ids, clock), "portfolio.showcase_limit", "5-item showcase rejected");
        var one = WorkItemId.New();
        Check.Fails(portfolio.SetShowcase(new[] { one, one }, clock), "portfolio.showcase_duplicate", "duplicate showcase rejected");
        Check.Ok(portfolio.SetShowcase(ids.Take(4).ToList(), clock), "4-item showcase accepted");

        // The CV shaped per lens. Nothing here can put a word on the CV that is not on the
        // site; it decides what is printed, in what order, and which pieces go first.
        Check.Fails(CvLensSettings.Create(new string('h', CvLensSettings.MaxHeadline + 1)),
            "cv.headline", "overlong CV headline rejected");
        Check.Fails(CvLensSettings.Create(sections: new[] { new CvSectionSetting(CvSection.Summary, true) }),
            "cv.sections", "a CV that drops a part rejected: a hidden part with no switch cannot be found again");
        var twice = Enum.GetValues<CvSection>().Select(s => new CvSectionSetting(s, true))
            .Append(new CvSectionSetting(CvSection.Summary, false)).ToList();
        Check.Fails(CvLensSettings.Create(sections: twice), "cv.sections", "a CV that lists a part twice rejected");
        Check.Fails(CvLensSettings.Create(projects: Enumerable.Range(0, CvLensSettings.MaxProjects + 1)
                .Select(_ => WorkItemId.New()).ToList()),
            "cv.projects", "nine pieces on a CV rejected");
        Check.Fails(CvLensSettings.Create(projects: new[] { one, one }),
            "cv.projects_duplicate", "the same piece twice on a CV rejected");

        var unshaped = portfolio.CvSettings.For(CvLens.Engineer);
        Check.True(unshaped.Headline is null && unshaped.Sections.Count == 8 && unshaped.Sections.All(s => s.Visible)
                && unshaped.Projects.Count == 0 && portfolio.CvSettings.Shaped.Count == 0,
            "an unshaped lens reads as the default: every part on, in print order, no pick");

        var engineer = CvLensSettings.Create("  Backend engineer  ", projects: new[] { one }).Value;
        Check.Ok(portfolio.UpdateCvSettings(CvLens.Engineer, engineer, clock), "a lens is shaped");
        Check.True(portfolio.CvSettings.For(CvLens.Engineer).Headline == "Backend engineer"
                && portfolio.CvSettings.For(CvLens.Recruiter).Headline is null
                && portfolio.CvSettings.Shaped.Count == 1,
            "the shape is kept for that lens alone, headline trimmed");
        Check.True(portfolio.DomainEvents.OfType<PortfolioContentChanged>().Any(e => e.Area == "CvSettings"),
            "shaping the CV raises PortfolioContentChanged, so the cached CV is dropped");
    }
}
