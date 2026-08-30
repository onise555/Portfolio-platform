using Folio.Domain.Common;
using Folio.Domain.Work;
using Folio.Domain.Work.Facets;
using Folio.Infrastructure.Persistence.Projections;
using Folio.TestKit;
using Microsoft.EntityFrameworkCore;

namespace Folio.Infrastructure.Tests;

/// <summary>
/// The projection tables are written, reconciled and cascaded, and a facet can be filtered in SQL.
///
/// <para>That last one is the whole reason they exist. Under the TPH hierarchy the work list
/// filtered on a <c>Kind</c> column; facets live in JSON, so without these tables the same page
/// would read every row and filter in memory. A test that only checked the rows appear would not
/// notice if the filter had quietly stopped being translatable, so the filter itself is asserted
/// against the database rather than against a list.</para>
/// </summary>
public static class ProjectionTests
{
    public static async Task Run(SqliteHarness harness, FixedClock clock, PortfolioId portfolioId)
    {
        Check.Section("Projections / derived tables follow the JSON");

        var game = DisciplineId.New();
        var engineering = DisciplineId.New();
        var tech = TechnologyId.New();
        var tool = ToolId.New();
        var tag = TagId.New();

        WorkItemId id;

        await using (var db = harness.NewContext())
        {
            var item = SoftwareProject.Create(portfolioId, "Ability Forge",
                "A twin-stick prototype with a shared ability registry.",
                Slug.Create("ability-forge").Value,
                DateRange.Create(new DateOnly(2026, 1, 1), null).Value).Value;

            item.ReplaceFacets(new WorkFacet[]
            {
                CodeFacet.Create(new[] { tech }).Value,
                GameFacet.Create("Unity", new[] { Platform.Windows }, ReleaseStatus.Prototype).Value,
                FilmFacet.Create(FilmFormat.Trailer, ProductionRole.Editor,
                    tools: new[] { tool }).Value
            });
            item.ReplaceDisciplines(new[] { game, engineering });
            item.ReplaceTags(new[] { tag });

            db.WorkItems.Add(item);
            await db.SaveChangesAsync();
            id = item.Id;
        }

        await using (var db = harness.NewContext())
        {
            Check.True(await db.Set<WorkItemFacetRow>().CountAsync(r => r.WorkItemId == id) == 3,
                "one row per facet on insert");
            Check.True(await db.Set<WorkItemDisciplineRow>().CountAsync(r => r.WorkItemId == id) == 2,
                "one row per discipline on insert");
            Check.True(await db.Set<WorkItemTagRow>().CountAsync(r => r.WorkItemId == id) == 1,
                "one row per tag on insert");

            // These two are read out of a facet rather than off the item, which is the part a
            // stale projection would get wrong first.
            Check.True(await db.Set<WorkItemTechnologyRow>().AnyAsync(r => r.TechnologyId == tech),
                "a technology inside the code facet reaches its projection");
            Check.True(await db.Set<WorkItemToolRow>().AnyAsync(r => r.ToolId == tool),
                "a tool inside the film facet reaches its projection");
        }

        // The filter the tables exist for. Composed as a query so a change that made it
        // untranslatable would throw here rather than silently degrade to client evaluation.
        await using (var db = harness.NewContext())
        {
            var withGameFacet = await db.WorkItems
                .Where(w => db.Set<WorkItemFacetRow>()
                    .Any(r => r.WorkItemId == w.Id && r.Kind == FacetKind.Game))
                .Select(w => w.Title)
                .ToListAsync();

            Check.True(withGameFacet.Contains("Ability Forge"),
                "\"which work has a game facet\" answers in SQL, not in memory");

            var byDiscipline = await db.WorkItems
                .Where(w => db.Set<WorkItemDisciplineRow>()
                    .Any(r => r.WorkItemId == w.Id && r.DisciplineId == game))
                .CountAsync();

            Check.True(byDiscipline == 1, "filtering by discipline answers in SQL");
        }

        await using (var db = harness.NewContext())
        {
            var item = await db.WorkItems.FirstAsync(w => w.Id == id);

            item.RemoveFacet(FacetKind.Film);
            item.ReplaceDisciplines(new[] { game });
            await db.SaveChangesAsync();
        }

        await using (var db = harness.NewContext())
        {
            Check.True(await db.Set<WorkItemFacetRow>().CountAsync(r => r.WorkItemId == id) == 2,
                "removing a facet removes its row");
            Check.True(!await db.Set<WorkItemFacetRow>()
                    .AnyAsync(r => r.WorkItemId == id && r.Kind == FacetKind.Film),
                "the row removed is the one whose facet went");
            Check.True(await db.Set<WorkItemDisciplineRow>().CountAsync(r => r.WorkItemId == id) == 1,
                "dropping a discipline drops its row");

            // The tool lived only on the film facet, so it goes with it. A projection that only
            // ever inserted would leave this row behind and keep a deleted tool undeletable.
            Check.True(!await db.Set<WorkItemToolRow>().AnyAsync(r => r.WorkItemId == id),
                "a tool that is no longer referenced loses its row");
            Check.True(await db.Set<WorkItemTechnologyRow>().AnyAsync(r => r.WorkItemId == id),
                "a reference that did not change keeps its row");
        }

        // An edit that touches nothing projected must still leave the projections alone. This is
        // the case that caught a real bug: the disciplines were held in the domain but never
        // mapped to a column, so a reloaded item came back with none, and the next save of an
        // unrelated field would have quietly deleted every discipline row it had.
        await using (var db = harness.NewContext())
        {
            var item = await db.WorkItems.FirstAsync(w => w.Id == id);
            item.UpdateBasics("Ability Forge II", "Same work, better title.");
            await db.SaveChangesAsync();
        }

        await using (var db = harness.NewContext())
        {
            Check.True(await db.Set<WorkItemDisciplineRow>().CountAsync(r => r.WorkItemId == id) == 1,
                "editing a title does not drop the disciplines");
            Check.True(await db.Set<WorkItemFacetRow>().CountAsync(r => r.WorkItemId == id) == 2,
                "editing a title does not drop the facets");
            Check.True(await db.Set<WorkItemTagRow>().CountAsync(r => r.WorkItemId == id) == 1,
                "editing a title does not drop the tags");
        }

        await using (var db = harness.NewContext())
        {
            var item = await db.WorkItems.FirstAsync(w => w.Id == id);
            db.WorkItems.Remove(item);
            await db.SaveChangesAsync();
        }

        await using (var db = harness.NewContext())
        {
            var orphans =
                await db.Set<WorkItemFacetRow>().CountAsync(r => r.WorkItemId == id)
                + await db.Set<WorkItemDisciplineRow>().CountAsync(r => r.WorkItemId == id)
                + await db.Set<WorkItemTagRow>().CountAsync(r => r.WorkItemId == id)
                + await db.Set<WorkItemTechnologyRow>().CountAsync(r => r.WorkItemId == id)
                + await db.Set<WorkItemToolRow>().CountAsync(r => r.WorkItemId == id);

            Check.True(orphans == 0,
                $"deleting a work item cascades to every projection (found {orphans} orphaned rows)");
        }
    }
}
