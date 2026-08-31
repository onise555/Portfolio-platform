using Folio.Application.Abstractions;
using Folio.Domain.Common;
using Folio.Domain.Work;
using Folio.Domain.Work.Facets;
using Folio.Infrastructure.Content;
using Folio.Infrastructure.Outbox;
using Folio.Infrastructure.Persistence;
using Folio.Infrastructure.Persistence.Repositories;
using Folio.TestKit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Folio.Infrastructure.Tests;

/// <summary>
/// The undo, from publish to restore.
///
/// <para>Snapshots are written by an outbox handler, so this drives the handler directly with the
/// message the publish produced. That is the same path the dispatcher takes, and it is the only
/// way to test the two things that matter: that a redelivered message writes nothing, and that a
/// restored payload still has to satisfy every invariant the model has today.</para>
/// </summary>
public static class ContentSnapshotTests
{
    public static async Task Run(SqliteHarness harness, FixedClock clock, PortfolioId portfolioId)
    {
        Check.Section("Revisions / publish, keep, restore");

        WorkItemId id;

        await using (var db = harness.NewContext())
        {
            var item = WorkItem.Create(portfolioId, "Revision Subject",
                "The first version of the text.",
                Slug.Create("revision-subject").Value,
                DateRange.Create(new DateOnly(2026, 1, 1), null).Value,
                new[] { DisciplineId.New() }).Value;

            item.SetCover(MediaId.New());
            item.ReplaceBlocks(new ContentBlock[]
            {
                RichTextBlock.Create(0, Markdown.Create("## First\nThe original words.").Value).Value
            });
            item.SetFacet(CodeFacet.Create(new[] { TechnologyId.New() }).Value);
            item.Publish(clock);

            db.WorkItems.Add(item);
            await db.SaveChangesAsync();
            id = item.Id;
        }

        var message = await Published(harness, id);
        Check.True(message is not null, "publishing put a WorkItemPublished message in the outbox");

        await Deliver(harness, clock, message!);
        Check.True(await Count(harness, id) == 1, "delivering it wrote one revision");

        // At-least-once delivery is the contract, so the same message arriving twice must not
        // double the history. The hash is what makes that true without comparing payloads.
        await Deliver(harness, clock, message!);
        Check.True(await Count(harness, id) == 1, "the same message delivered again writes nothing");

        await using (var db = harness.NewContext())
        {
            var item = await db.WorkItems.FirstAsync(w => w.Id == id);
            item.UpdateBasics("Revision Subject", "The second version of the text.");
            item.ReplaceBlocks(new ContentBlock[]
            {
                RichTextBlock.Create(0, Markdown.Create("## Second\nRewritten.").Value).Value
            });
            item.Unpublish();
            item.Publish(clock);
            await db.SaveChangesAsync();
        }

        await Deliver(harness, clock, (await Published(harness, id))!);
        Check.True(await Count(harness, id) == 2, "a publish that changed something writes a second revision");

        Guid firstId;
        await using (var db = harness.NewContext())
        {
            var first = await db.ContentSnapshots
                .Where(s => s.WorkItem == id).OrderBy(s => s.Revision).FirstAsync();
            firstId = first.Id.Value;

            Check.True(first.Revision == 1 && first.PayloadHash.Length == 64,
                "revisions are numbered from one and carry a digest");
            Check.True(first.Payload.Contains("The original words.", StringComparison.Ordinal),
                "the payload holds the content as it was, not as it is");
        }

        // The restore itself: the words come back, and the things that are identity do not move.
        await using (var db = harness.NewContext())
        {
            var snapshots = new ContentSnapshotRepository(db);
            var work = new WorkItemRepository(db);
            var portfolios = new PortfolioRepository(db);
            var rollback = new Application.Content.RollbackWorkItemHandler(
                snapshots, work, portfolios, new WorkItemContentRestorer(), new EfUnitOfWork(db));

            var owner = (await portfolios.GetById(portfolioId, default))!.OwnerId.Value;

            Check.Ok(await rollback.Handle(
                    new Application.Content.RollbackWorkItemCommand(owner, id.Value, firstId), default),
                "the owner restored the first revision");
        }

        await using (var db = harness.NewContext())
        {
            var item = await db.WorkItems.FirstAsync(w => w.Id == id);

            Check.True(item.Summary == "The first version of the text.",
                "the restored text is the old text");
            Check.True(((RichTextBlock)item.Blocks[0]).Body.Value.Contains("The original words."),
                "and so are the blocks");
            Check.True(item.Slug.Value == "revision-subject" && item.State == PublicationState.Published,
                "while the slug and the publication state are left alone: an undo is not a retraction");
        }
    }

    private static async Task<OutboxMessage?> Published(SqliteHarness harness, WorkItemId id)
    {
        await using var db = harness.NewContext();

        return await db.Outbox
            .Where(m => m.Type == nameof(WorkItemPublished) && m.Payload.Contains(id.Value.ToString()))
            .OrderByDescending(m => m.Sequence)
            .FirstOrDefaultAsync();
    }

    private static async Task Deliver(SqliteHarness harness, FixedClock clock, OutboxMessage message)
    {
        await using var db = harness.NewContext();

        var writer = new WorkItemSnapshotWriter(
            new WorkItemRepository(db), new PortfolioRepository(db),
            new ContentSnapshotRepository(db), new EfUnitOfWork(db), clock,
            NullLogger<WorkItemSnapshotWriter>.Instance);

        await writer.Handle(message, default);
    }

    /// <summary>
    /// The portfolio half. Same machinery, narrower promise: the content of the page comes back
    /// and its address, its visibility and its theme are left where they are.
    /// </summary>
    public static async Task Portfolio(SqliteHarness harness, FixedClock clock, PortfolioId portfolioId)
    {
        Check.Section("Revisions / the portfolio half");

        await using (var db = harness.NewContext())
        {
            var portfolio = await db.Portfolios.FirstAsync(p => p.Id == portfolioId);
            portfolio.UpdateSeo(Domain.Work.SeoMetadata.Create("First title", "First description").Value);
            await db.SaveChangesAsync();
        }

        var first = await PortfolioMessage(harness, portfolioId);
        Check.True(first is not null, "publishing the portfolio left a message in the outbox");

        await DeliverPortfolio(harness, clock, first!);
        var afterFirst = await PortfolioCount(harness, portfolioId);
        Check.True(afterFirst == 1, "delivering it wrote one revision");

        await DeliverPortfolio(harness, clock, first!);
        Check.True(await PortfolioCount(harness, portfolioId) == afterFirst,
            "the same message delivered again writes nothing");

        Guid snapshotId;
        await using (var db = harness.NewContext())
        {
            snapshotId = (await db.ContentSnapshots
                .Where(s => s.Portfolio == portfolioId).OrderBy(s => s.Revision).FirstAsync()).Id.Value;
        }

        await using (var db = harness.NewContext())
        {
            var portfolio = await db.Portfolios.FirstAsync(p => p.Id == portfolioId);
            portfolio.UpdateSeo(Domain.Work.SeoMetadata.Create("Second title", "Rewritten").Value);
            await db.SaveChangesAsync();
        }

        await using (var db = harness.NewContext())
        {
            var portfolios = new PortfolioRepository(db);
            var owner = (await portfolios.GetById(portfolioId, default))!.OwnerId.Value;
            var slugBefore = (await portfolios.GetById(portfolioId, default))!.Slug.Value;

            var rollback = new Application.Content.RollbackPortfolioHandler(
                new ContentSnapshotRepository(db), portfolios,
                new PortfolioContentRestorer(), new EfUnitOfWork(db));

            Check.Ok(await rollback.Handle(
                    new Application.Content.RollbackPortfolioCommand(owner, portfolioId.Value, snapshotId), default),
                "the owner restored the first revision");

            var after = await portfolios.GetById(portfolioId, default);
            Check.True(after!.Seo.MetaTitle == "First title", "the restored title is the old title");
            Check.True(after.Slug.Value == slugBefore,
                "and the address is untouched: moving a published URL is a redirect's job, not an undo's");
        }
    }

    private static async Task<OutboxMessage?> PortfolioMessage(SqliteHarness harness, PortfolioId id)
    {
        await using var db = harness.NewContext();

        return await db.Outbox
            .Where(m => m.Type == nameof(Domain.Portfolios.PortfolioPublished)
                        && m.Payload.Contains(id.Value.ToString()))
            .OrderByDescending(m => m.Sequence)
            .FirstOrDefaultAsync();
    }

    private static async Task DeliverPortfolio(SqliteHarness harness, FixedClock clock, OutboxMessage message)
    {
        await using var db = harness.NewContext();

        var writer = new PortfolioSnapshotWriter(
            new PortfolioRepository(db), new ContentSnapshotRepository(db), new EfUnitOfWork(db),
            clock, NullLogger<PortfolioSnapshotWriter>.Instance);

        await writer.Handle(message, default);
    }

    private static async Task<int> PortfolioCount(SqliteHarness harness, PortfolioId id)
    {
        await using var db = harness.NewContext();
        return await db.ContentSnapshots.CountAsync(s => s.Portfolio == id);
    }

    private static async Task<int> Count(SqliteHarness harness, WorkItemId id)
    {
        await using var db = harness.NewContext();
        return await db.ContentSnapshots.CountAsync(s => s.WorkItem == id);
    }
}
