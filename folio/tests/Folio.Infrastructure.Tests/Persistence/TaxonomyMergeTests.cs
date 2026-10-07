using Folio.Application.Abstractions;
using Folio.Application.Taxonomy;
using Folio.Domain.Common;
using Folio.Domain.Portfolios;
using Folio.Domain.Sharing;
using Folio.Domain.Taxonomy;
using Folio.Domain.Users;
using Folio.Domain.Work;
using Folio.Domain.Work.Facets;
using Folio.Infrastructure.Persistence;
using Folio.Infrastructure.Persistence.Repositories;
using Folio.TestKit;
using Microsoft.EntityFrameworkCore;

namespace Folio.Infrastructure.Tests;

/// <summary>
/// A merge, through the real use case against a real database: every holder points at the
/// survivor afterwards, the projection tables agree, the bin is included, and the reference guard
/// counts nothing left on the source - which is what lets it be deleted in the same transaction.
/// </summary>
public static class TaxonomyMergeTests
{
    public static async Task Run(SqliteHarness harness, FixedClock clock)
    {
        Check.Section("Taxonomy merge / every holder repointed, then the duplicate deleted");

        var admin = User.Register(EmailAddress.Create("merge-admin@example.com").Value, "Merger",
            UserRole.Administrator, clock).Value;

        var unity = Technology.Create("Unity Merge", "unity-merge", TechCategory.Framework).Value;
        var unity3d = Technology.Create("Unity3D Merge", "unity3d-merge", TechCategory.Framework).Value;
        var games = Discipline.Create("Games Merge", Slug.Create("games-merge").Value, 90).Value;
        var gamedev = Discipline.Create("Gamedev Merge", Slug.Create("gamedev-merge").Value, 91).Value;
        var keep = Tag.Create("Keep merge", "keep-merge").Value;
        var dupe = Tag.Create("Dupe merge", "dupe-merge").Value;

        var portfolio = Portfolio.Create(admin.Id, Slug.Create("merge-fixture").Value,
            Profile.Create("Merge Fixture").Value,
            ContactInfo.Create(EmailAddress.Create("merge@example.com").Value).Value).Value;
        portfolio.ReplaceSkillEmphases(new[]
        {
            SkillEmphasis.Create(unity3d.Id, SkillTier.Primary, disciplines: new[] { gamedev.Id }).Value,
        }, clock);

        var live = Some.WorkItem().In(portfolio.Id).At("merge-live").Under(gamedev.Id, games.Id).Build();
        live.SetFacet(CodeFacet.Create(new[] { unity3d.Id }).Value);
        live.ReplaceTags(new[] { dupe.Id, keep.Id });

        var binned = Some.WorkItem().In(portfolio.Id).At("merge-binned").Under(gamedev.Id).Build();
        binned.ReplaceTags(new[] { dupe.Id });
        binned.Bin(clock);

        var link = ShareLink.Create(portfolio.Id, "Merge link", clock.UtcNow.AddDays(5), clock,
            focus: gamedev.Id, filter: WorkFilter.Create(tags: new[] { dupe.Id }).Value).Value.Link;

        await using (var db = harness.NewContext())
        {
            db.Users.Add(admin);
            db.Technologies.AddRange(unity, unity3d);
            db.Disciplines.AddRange(games, gamedev);
            db.Tags.AddRange(keep, dupe);
            db.Portfolios.Add(portfolio);
            db.WorkItems.AddRange(live, binned);
            db.ShareLinks.Add(link);
            await db.SaveChangesAsync();
        }

        async Task<Folio.Domain.Common.Result<Folio.Application.Contracts.TaxonomyMergeDto>> Merge(
            ReferencedResource resource, Guid from, Guid into)
        {
            await using var db = harness.NewContext();
            var handler = new MergeTaxonomyHandler(
                new UserRepository(db), new TechnologyRepository(db), new ToolRepository(db),
                new TagRepository(db), new DisciplineRepository(db), new TaxonomyMerger(db, clock), new EfUnitOfWork(db));
            return await handler.Handle(new MergeTaxonomyCommand(admin.Id.Value, resource, from, into), default);
        }

        var tech = await Merge(ReferencedResource.Technology, unity3d.Id.Value, unity.Id.Value);
        Check.True(tech.IsSuccess && tech.Value.Repointed == 2,
            $"a technology merge repoints the piece's stack and the portfolio's skill ({(tech.IsSuccess ? tech.Value.Repointed : -1)})");

        var tags = await Merge(ReferencedResource.Tag, dupe.Id.Value, keep.Id.Value);
        Check.True(tags.IsSuccess && tags.Value.Repointed == 3,
            $"a tag merge reaches the live piece, the one in the bin and the share link's filter ({(tags.IsSuccess ? tags.Value.Repointed : -1)})");

        var practices = await Merge(ReferencedResource.Discipline, gamedev.Id.Value, games.Id.Value);
        Check.True(practices.IsSuccess,
            $"a practice merge goes through ({(practices.IsFailure ? practices.Error.Code : "ok")})");

        await using (var db = harness.NewContext())
        {
            var guard = new ReferenceGuard(db);
            Check.True(await guard.CountUsages(ReferencedResource.Technology, unity3d.Id.Value, default) == 0
                       && await guard.CountUsages(ReferencedResource.Tag, dupe.Id.Value, default) == 0
                       && await guard.CountUsages(ReferencedResource.Discipline, gamedev.Id.Value, default) == 0,
                "the guard counts nothing left on any source");
            Check.True(!await db.Technologies.AnyAsync(t => t.Id == unity3d.Id) && !await db.Tags.AnyAsync(t => t.Id == dupe.Id)
                       && !await db.Disciplines.AnyAsync(d => d.Id == gamedev.Id),
                "and every source is deleted");

            var piece = await db.WorkItems.FirstAsync(w => w.Id == live.Id);
            Check.True(piece.Facet<CodeFacet>()!.TechStack.Single() == unity.Id
                       && piece.Tags.Single() == keep.Id
                       && piece.Disciplines.SequenceEqual(new[] { games.Id }),
                "the live piece names the survivors, the duplicate tag and practice collapsed to one");

            var inBin = await db.WorkItems.IgnoreQueryFilters().FirstAsync(w => w.Id == binned.Id);
            Check.True(inBin.Tags.Single() == keep.Id && inBin.Disciplines.Single() == games.Id,
                "so does the piece in the bin, which would otherwise come back naming nothing");

            var owner = await db.Portfolios.FirstAsync(p => p.Id == portfolio.Id);
            Check.True(owner.Skills.Single() is { } skill && skill.Technology == unity.Id && skill.Disciplines.Single() == games.Id,
                "the skill names the surviving technology and practice");

            var shared = await db.ShareLinks.FirstAsync(l => l.Id == link.Id);
            Check.True(shared.Focus == games.Id && shared.Filter.Tags.Single() == keep.Id,
                "and the share link's focus and filter do too");

            var counted = await new ReferenceGuard(db).CountUsages(ReferencedResource.Tag, keep.Id.Value, default);
            Check.True(counted >= 2, $"the survivor is now counted where the duplicate was ({counted})");
        }
    }
}
