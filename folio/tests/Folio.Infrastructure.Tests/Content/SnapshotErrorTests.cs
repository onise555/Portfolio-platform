using Folio.Application.Content;
using Folio.Infrastructure.Content;
using Folio.Infrastructure.Persistence.Repositories;
using Folio.TestKit;

namespace Folio.Infrastructure.Tests;

/// <summary>A revision that is not there, and one that can no longer be read (BUILD-PLAN C45).</summary>
public static class SnapshotErrorTests
{
    public static async Task Run(SqliteHarness harness, FixedClock clock)
    {
        Check.Section("Revisions / what cannot be restored");

        await using var db = harness.NewContext();
        var relabel = new RelabelContentSnapshotHandler(
            new ContentSnapshotRepository(db), new WorkItemRepository(db), new PortfolioRepository(db),
            new PresentationProfileRepository(db), new EfUnitOfWork(db));
        Check.Fails(await relabel.Handle(new RelabelContentSnapshotCommand(
                Guid.NewGuid(), SnapshotParent.WorkItem, Guid.NewGuid(), Guid.NewGuid(), "Keep"), default),
            "snapshot.not_found", "a revision by an unknown id");

        Check.Fails(new WorkItemContentRestorer().Restore(Some.WorkItem().Build(), "{\"blocks\":"),
            "snapshot.unreadable", "a work item payload that no longer parses cannot be restored");
        Check.Fails(new PortfolioContentRestorer(clock).Restore(Some.Portfolio().Build(), "null"),
            "snapshot.unreadable", "nor can a portfolio payload that reads as nothing");
    }
}
