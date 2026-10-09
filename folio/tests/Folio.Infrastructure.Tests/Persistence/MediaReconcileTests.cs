using Folio.Domain.Common;
using Folio.Domain.Media;
using Folio.Domain.Work;
using Folio.Domain.Work.Facets;
using Folio.Infrastructure.Persistence;
using Folio.Infrastructure.Persistence.Projections;
using Folio.TestKit;
using Microsoft.EntityFrameworkCore;

namespace Folio.Infrastructure.Tests;

/// <summary>
/// A media row written before a rule existed is brought back in step at start: a board's picture
/// whose row is missing is counted again once the projection is reconciled, and a second pass
/// finds nothing to do.
/// </summary>
public static class MediaReconcileTests
{
    public static async Task Run(SqliteHarness harness, PortfolioId portfolioId)
    {
        Check.Section("Projections / the media rows are reconciled at start");

        var picture = MediaAsset.Create(UserId.New(), MediaKind.Image, "boards/reconcile-probe.png", "A board picture", 1200, 800).Value;
        var item = Some.WorkItem().In(portfolioId).Titled("Reconcile probe").At("reconcile-probe").Build();
        Check.Ok(item.ReplaceFacets(new WorkFacet[]
        {
            BoardsFacet.Create(new[]
            {
                Board.Create(Guid.NewGuid(), "Characters", 0, new[] { BoardItem.Create(0, picture.Id, "The keeper").Value }).Value
            }).Value
        }), "a piece with one board and one picture on it");

        await using (var db = harness.NewContext())
        {
            db.MediaAssets.Add(picture);
            db.WorkItems.Add(item);
            await db.SaveChangesAsync();
        }

        await using (var db = harness.NewContext())
        {
            // The row a projection rule of an older day would not have written.
            var rows = await db.MediaReferences.Where(r => r.MediaId == picture.Id).ToListAsync();
            Check.True(rows.Count == 1, "saving the piece wrote the picture's row");
            db.MediaReferences.RemoveRange(rows);
            await db.SaveChangesAsync();
        }

        await using (var db = harness.NewContext())
        {
            var guard = new ReferenceGuard(db);
            Check.True((await guard.CountMediaUsages(new[] { picture.Id.Value }, default))[picture.Id.Value] == 0,
                "without its row the library would call the picture unused");

            var changed = await ProjectionSyncInterceptor.ReconcileMedia(db, default);
            Check.True(changed >= 1, $"the reconciliation writes it back ({changed} row(s))");
        }

        await using (var db = harness.NewContext())
        {
            var guard = new ReferenceGuard(db);
            Check.True((await guard.CountMediaUsages(new[] { picture.Id.Value }, default))[picture.Id.Value] == 1,
                "and the library counts the board again");
            Check.True(await ProjectionSyncInterceptor.ReconcileMedia(db, default) == 0,
                "a second pass finds nothing out of step");
        }
    }
}
