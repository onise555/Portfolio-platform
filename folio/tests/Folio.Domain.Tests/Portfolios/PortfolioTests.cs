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
        portfolio.UpdateProfile(complete);

        var hidden = portfolio.Sections.Select(s => s with { IsVisible = false }).ToList();
        Check.Ok(portfolio.ReplaceSections(hidden), "sections can all be hidden while draft");
        Check.Fails(portfolio.Publish(clock), "portfolio.no_visible_sections", "publish with no visible sections rejected");

        var visible = portfolio.Sections.Select(s => s with { IsVisible = true }).ToList();
        portfolio.ReplaceSections(visible);
        Check.Ok(portfolio.Publish(clock), "publish succeeds when complete");
        Check.True(portfolio.DomainEvents.Any(e => e is PortfolioPublished), "publish raised PortfolioPublished");

        // Identity is the key now, not the kind: three Work sections are the point, two sections
        // answering to the same key are the mistake.
        var sameKind = portfolio.Sections.Select((s, i) =>
            s with { Kind = SectionKind.Work, Key = Slug.Create($"work-{i}").Value }).ToList();
        Check.Ok(portfolio.ReplaceSections(sameKind), "several sections may share one kind");

        var dup = portfolio.Sections.Select(s => s with { Key = Slug.Create("about").Value }).ToList();
        Check.Fails(portfolio.ReplaceSections(dup), "portfolio.sections_invalid", "duplicate section keys rejected");

        var gap = new List<PortfolioSection>
        {
            new(SectionKind.Work, Slug.Create("work").Value, 0, true, null, WorkFilter.All),
            new(SectionKind.Contact, Slug.Create("contact").Value, 2, true, null, WorkFilter.All)
        };
        Check.Fails(portfolio.ReplaceSections(gap), "portfolio.sections_invalid", "gapped section orders rejected");

        var ids = Enumerable.Range(0, 5).Select(_ => WorkItemId.New()).ToList();
        Check.Fails(portfolio.SetShowcase(ids), "portfolio.showcase_limit", "5-item showcase rejected");
        var one = WorkItemId.New();
        Check.Fails(portfolio.SetShowcase(new[] { one, one }), "portfolio.showcase_duplicate", "duplicate showcase rejected");
        Check.Ok(portfolio.SetShowcase(ids.Take(4).ToList()), "4-item showcase accepted");
    }
}
