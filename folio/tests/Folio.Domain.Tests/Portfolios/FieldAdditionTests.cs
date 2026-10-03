using Folio.Domain.Common;
using Folio.Domain.Portfolios;
using Folio.Domain.Sharing;
using Folio.Domain.Work;
using Folio.TestKit;

namespace Folio.Domain.Tests;

/// <summary>
/// The five field additions the specification listed and the model did not have.
///
/// <para>Each one closes a gap that had a visible consequence rather than a tidiness argument: a
/// portfolio that could be published but could not state its own meta description, a skill that
/// read as backend because nothing recorded which practices proved it, a testimonial published
/// under a name with no record of consent, a share link that could not show unfinished work to
/// one person, and awards that had nowhere to go at all.</para>
/// </summary>
public static class FieldAdditionTests
{
    public static void Run()
    {
        Check.Section("Field additions");

        PortfolioSeo();
        SkillAttribution();
        ShareLinkReach();
        Awards();
    }

    private static void PortfolioSeo()
    {
        var clock = new FixedClock();
        var portfolio = Draft("seo-portfolio");

        Check.True(portfolio.Seo.MetaTitle is null && portfolio.Seo.MetaDescription is null,
            "a new portfolio starts with empty seo rather than null");

        var seo = SeoMetadata.Create("Onise Tsotskhalashvili", "Backend, games and film.").Value;
        Check.Ok(portfolio.UpdateSeo(seo, clock), "a portfolio can state its own meta title and description");
        Check.True(portfolio.Seo.MetaTitle == "Onise Tsotskhalashvili", "the meta title is kept");
    }

    private static void SkillAttribution()
    {
        var tech = TechnologyId.New();
        var engineering = DisciplineId.New();
        var games = DisciplineId.New();
        var work = WorkItemId.New();

        Check.Ok(SkillEmphasis.Create(tech, SkillTier.Primary), "a skill still needs nothing but a technology");

        // The point of the addition: the same language runs the API and the Unity game, and
        // without naming both the reader files the whole portfolio under whichever they read first.
        var attributed = SkillEmphasis.Create(tech, SkillTier.Primary,
            disciplines: new[] { engineering, games }, evidence: new[] { work });
        Check.Ok(attributed, "a skill can name the disciplines it was proved in");
        Check.True(attributed.Value.Disciplines.Count == 2 && attributed.Value.Evidence.Count == 1,
            "the attribution survives creation");

        Check.Fails(SkillEmphasis.Create(tech, SkillTier.Primary,
                disciplines: new[] { engineering, engineering }),
            "skill.disciplines_duplicate", "the same discipline claimed twice is rejected");
        Check.Fails(SkillEmphasis.Create(tech, SkillTier.Primary, evidence: new[] { work, work }),
            "skill.evidence_duplicate", "the same work cited twice is rejected");

        var five = Enumerable.Range(0, 5).Select(_ => DisciplineId.New()).ToList();
        Check.Ok(SkillEmphasis.Create(tech, SkillTier.Primary, disciplines: five),
            "five disciplines are accepted");
        Check.Fails(SkillEmphasis.Create(tech, SkillTier.Primary,
                disciplines: five.Append(DisciplineId.New()).ToList()),
            "skill.disciplines_limit", "a sixth discipline is rejected");

        var fiveWorks = Enumerable.Range(0, 5).Select(_ => WorkItemId.New()).ToList();
        Check.Ok(SkillEmphasis.Create(tech, SkillTier.Primary, evidence: fiveWorks),
            "five pieces of evidence are accepted");
        Check.Fails(SkillEmphasis.Create(tech, SkillTier.Primary,
                evidence: fiveWorks.Append(WorkItemId.New()).ToList()),
            "skill.evidence_limit", "a sixth piece of evidence is rejected");
    }

    private static void ShareLinkReach()
    {
        var clock = new FixedClock();
        var portfolioId = PortfolioId.New();
        var expires = clock.UtcNow.AddDays(7);
        var item = WorkItemId.New();

        var plain = ShareLink.Create(portfolioId, "For a recruiter", expires, clock).Value.Link;
        Check.True(!plain.IncludesDrafts && plain.ScopedTo is null,
            "a link reaches published work in the whole portfolio unless told otherwise");

        var issued = ShareLink.Create(portfolioId, "Early look", expires, clock,
            includesDrafts: true, scopedTo: item).Value;
        var preview = issued.Link;

        // The token is returned once, in plaintext, and is not on the aggregate at all: what the
        // row keeps is a hash, so a database leak cannot be replayed against a link.
        Check.True(issued.Plaintext.Length >= ShareToken.MinPlaintextLength,
            "creating a link hands back a usable token");
        Check.True(preview.Token.Hash.Length == ShareToken.HashLength
                   && preview.Token.Hash != issued.Plaintext,
            "what the link stores is a hash, not the token it handed out");
        Check.True(ShareToken.FromPlaintext(issued.Plaintext).Value.Hash == preview.Token.Hash,
            "presenting the token again hashes to the stored value, which is how a link is found");
        Check.Fails(ShareToken.FromPlaintext("short"), "sharelink.token",
            "something too short to be one of ours is refused before it reaches the database");
        Check.True(preview.IncludesDrafts && preview.ScopedTo == item,
            "a link can be scoped to one item and can include unfinished work");

        // Reach is fixed at creation on purpose: a link that quietly grew from one item to a whole
        // portfolio would already have been sent to somebody under the narrower promise. There is
        // deliberately no widening method, so this is asserted by what the type does not expose.
        Check.True(typeof(ShareLink).GetMethods().All(m =>
                m.Name is not ("SetIncludesDrafts" or "SetScopedTo" or "Widen")),
            "reach cannot be widened after the link has been handed out");
    }

    private static void Awards()
    {
        // On the work item, not the portfolio: a jam placement belongs to the game that won it.
        var item = WorkItem.Create(PortfolioId.New(), "Ability Forge", "A twin-stick prototype.",
            Slug.Create("ability-forge").Value,
            DateRange.Create(new DateOnly(2026, 1, 1), null).Value,
            new[] { DisciplineId.New() }).Value;

        Check.Fails(AwardEntry.Create("  ", "Ludum Dare", new DateOnly(2026, 1, 1)),
            "award.fields", "an award with no title is rejected");
        Check.Fails(AwardEntry.Create("Best Game", "  ", new DateOnly(2026, 1, 1)),
            "award.fields", "an award with no issuer is rejected: an unverifiable claim");
        Check.Fails(AwardEntry.Create("Best Game", "Ludum Dare", new DateOnly(2026, 1, 1),
                note: new string('n', 301)),
            "award.note_long", "an over-long note is rejected");

        var older = AwardEntry.Create("Honourable mention", "Ludum Dare 55", new DateOnly(2025, 4, 1)).Value;
        var newer = AwardEntry.Create("Best Game", "Ludum Dare 57", new DateOnly(2026, 4, 1)).Value;

        Check.Ok(item.ReplaceAwards(new[] { older, newer }), "awards are accepted");
        Check.True(item.Awards[0].Title == "Best Game",
            "awards are stored newest first, whatever order they arrived in");

        var twelve = Enumerable.Range(0, 12)
            .Select(i => AwardEntry.Create($"Award {i}", "Issuer", new DateOnly(2026, 1, 1)).Value)
            .ToList();
        Check.Ok(item.ReplaceAwards(twelve), "twelve awards are accepted");
        Check.Fails(item.ReplaceAwards(twelve.Append(newer).ToList()),
            "work.awards_limit", "a thirteenth award is rejected");
    }

    private static Portfolio Draft(string slug)
    {
        var profile = Profile.Create("Onise Tsotskhalashvili").Value;
        var contact = ContactInfo.Create(EmailAddress.Create("onise@example.com").Value).Value;
        return Portfolio.Create(UserId.New(), Slug.Create(slug).Value, profile, contact).Value;
    }
}
