using Folio.Domain.Users;
using Folio.Domain.Work;
using Folio.Domain.Work.Facets;
using Folio.TestKit;

namespace Folio.Domain.Tests;

/// <summary>
/// The test data builders, tested.
///
/// <para>A builder that quietly produced an invalid aggregate would fail every test that used it
/// in a way that pointed at the test rather than at the builder - so the promise it makes, that
/// what comes out is valid by default, is asserted here once.</para>
/// </summary>
public static class BuilderTests
{
    public static void Run()
    {
        Check.Section("Test builders / valid by default");

        var clock = new FixedClock();

        var work = Some.WorkItem().Build();
        Check.True(work.Title == "Subtitle translator", "a work item is built with a usable default");
        Check.True(work.State == PublicationState.Draft, "and starts as a draft");
        Check.True(work.Disciplines.Count == 1, "filed under a discipline, as the aggregate requires");

        var portfolio = Some.Portfolio().Build();
        Check.True(portfolio.Slug.Value == "onise-dev", "a portfolio is built");
        Check.True(portfolio.State == PublicationState.Draft, "and starts as a draft");

        var user = Some.User().Build();
        Check.True(user.Role == UserRole.Owner, "a user is built as the owner by default");

        Check.Section("Test builders / say only what changes");

        var titled = Some.WorkItem().Titled("Panels").At("panels").Build();
        Check.True(titled.Title == "Panels" && titled.Slug.Value == "panels",
            "the fields a test names are the fields that change");
        Check.True(titled.Summary == Some.WorkItem().Build().Summary,
            "and everything else keeps the default, so the test states only its subject");

        // The reason Published() exists: the aggregate refuses to publish without a cover and a
        // block, and a test that wants a published item should not have to know that.
        var published = Some.WorkItem().Published(clock).Build();
        Check.True(published.State == PublicationState.Published,
            "Published() satisfies the publish invariants rather than leaving them to the caller");
        Check.True(published.CoverImage is not null && published.Blocks.Count > 0,
            "by adding the cover and block the aggregate insists on");

        var live = Some.Portfolio().Published(clock).Build();
        Check.True(live.State == PublicationState.Published, "a portfolio publishes the same way");

        Check.Section("Test builders / facets");

        var film = Some.WorkItem().WithFilm(TimeSpan.FromMinutes(4)).Build();
        Check.True(film.Facet<FilmFacet>() is not null, "a film facet is attached");
        Check.True(film.Facet<FilmFacet>()!.Duration == TimeSpan.FromMinutes(4),
            "with the duration the test asked for");

        var code = Some.WorkItem().WithCode("https://github.com/onise/folio").Build();
        Check.True(code.Facet<CodeFacet>()?.Repository?.Value == "https://github.com/onise/folio",
            "a code facet carries the repository it was given");

        var both = Some.WorkItem().WithFilm().WithCode().Build();
        Check.True(both.Facet<FilmFacet>() is not null && both.Facet<CodeFacet>() is not null,
            "and an item can carry both, which is the whole point of facets");

        Check.True(Some.Markdown().Value.Length > 0, "the markdown helper produces a valid body");
    }
}
