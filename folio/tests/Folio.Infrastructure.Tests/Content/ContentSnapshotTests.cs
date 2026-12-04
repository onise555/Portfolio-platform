using Folio.Domain.Common;
using Folio.Domain.Composition;
using Folio.Domain.Content;
using Folio.Domain.Presentation;
using Folio.Domain.Work;
using Folio.Domain.Work.Facets;
using Folio.Infrastructure.Content;
using Folio.Infrastructure.Outbox;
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
            item.Unpublish(clock);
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

        Check.Section("Revisions / a label lands only through the thing the revision copies");

        await using (var db = harness.NewContext())
        {
            var relabel = Relabeller(db);
            var owner = (await new PortfolioRepository(db).GetById(portfolioId, default))!.OwnerId.Value;

            // The route names a parent, and the parent is what is checked. The same owner holds the
            // portfolio and the item, so an ownership check alone would have let this through.
            Check.Fails(await relabel.Handle(new Application.Content.RelabelContentSnapshotCommand(
                    owner, Application.Content.SnapshotParent.Portfolio, portfolioId.Value, firstId, "Wrong door"), default),
                "snapshot.not_found", "a work item's revision is not found under its portfolio's route");
            Check.Fails(await relabel.Handle(new Application.Content.RelabelContentSnapshotCommand(
                    Guid.NewGuid(), Application.Content.SnapshotParent.WorkItem, id.Value, firstId, "Stranger"), default),
                "portfolio.forbidden", "nor named by somebody who does not own the item");
            Check.Ok(await relabel.Handle(new Application.Content.RelabelContentSnapshotCommand(
                    owner, Application.Content.SnapshotParent.WorkItem, id.Value, firstId, "  The version I sent  "), default),
                "it is named through its own item");
        }

        await using (var db = harness.NewContext())
        {
            var named = await db.ContentSnapshots.FirstAsync(s => s.Id == new SnapshotId(firstId));
            Check.True(named.Label == "The version I sent",
                $"and the label is the one written through that route, trimmed (got {named.Label})");
        }
    }

    private static Application.Content.RelabelContentSnapshotHandler Relabeller(
        Folio.Infrastructure.Persistence.FolioDbContext db) =>
        new(new ContentSnapshotRepository(db), new WorkItemRepository(db), new PortfolioRepository(db),
            new PresentationProfileRepository(db), new EfUnitOfWork(db));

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
    /// <summary>
    /// ARCHITECTURE 07 asks for a compressed payload, and nothing compressed anything.
    ///
    /// <para>Three things worth asserting, because each could be true without the others: the
    /// JSON survives the trip, the column is genuinely smaller than the JSON, and a row written
    /// before any of this existed still reads. The last matters most - a conversion that assumed
    /// its own format would have made every existing snapshot unreadable, which is the opposite
    /// of what a revision history is for.</para>
    /// </summary>
    /// <summary>
    /// A palette can be put back.
    ///
    /// <para>BUILD-PLAN L8. A work item's rollback undoes one page; a theme's undoes the look of
    /// every page at once, which is why the plan singles it out. It was the one snapshot target
    /// that did not exist: <c>PortfolioContent</c> deliberately excludes the theme, with a good
    /// reason for doing so, and nothing else covered it - so a palette edited badly could not be
    /// restored at all.</para>
    ///
    /// <para>Driven through the real writer and the real restorer rather than a fake of either.
    /// A test that stored a payload it had written itself would prove the two halves agree with
    /// the test, which is not the same as agreeing with each other.</para>
    /// </summary>
    public static async Task ThemeRollback(SqliteHarness harness, FixedClock clock, PortfolioId portfolioId)
    {
        Check.Section("Revisions / a bad palette can be put back");

        PresentationProfileId themeId;

        await using (var db = harness.NewContext())
        {
            var theme = PresentationProfile.Create(
                portfolioId, "Noir",
                ThemePalette.Create(
                    Color.FromHex("#FFFFFF").Value, Color.FromHex("#FFFFFF").Value,
                    Color.FromHex("#1A1A1A").Value, Color.FromHex("#949494").Value,
                    Color.FromHex("#949494").Value, Color.FromHex("#E2E2E2").Value).Value,
                null,
                FontFamily.Create("Space Grotesk", FontFallback.Sans).Value,
                FontFamily.Create("Inter", FontFallback.Sans).Value,
                TypeScale.Create(new[] { 13, 16, 20, 25, 31, 39 }).Value,
                SpacingScale.Create(new[] { 4, 8, 16, 24, 40, 64 }).Value,
                RadiusScale.Create(new[] { 0, 6, 12, 24 }).Value,
                MotionTokens.Create(
                    Duration.Create(150).Value, Duration.Create(300).Value, Duration.Create(500).Value,
                    Easing.Standard, MotionIntensity.Standard).Value).Value;

            db.Set<PresentationProfile>().Add(theme);
            await db.SaveChangesAsync();
            themeId = theme.Id;
        }

        // The first revision, written by the real handler off the real event.
        await WriteThemeSnapshot(harness, clock, themeId);

        // Now the bad edit: an accent nobody can read against the surface would have been caught,
        // so this is simply a different, wrong-looking palette.
        await using (var db = harness.NewContext())
        {
            var theme = await db.Set<PresentationProfile>().FirstAsync(t => t.Id == themeId);

            var night = ThemePalette.Create(
                Color.FromHex("#101010").Value, Color.FromHex("#181818").Value,
                Color.FromHex("#F5F5F5").Value, Color.FromHex("#8A8A8A").Value,
                Color.FromHex("#B4381F").Value, Color.FromHex("#2A2A2A").Value).Value;
            Check.Ok(theme.UpdateColours(night, night, ColorScheme.Dark, ButtonFill.Accent, clock),
                "the palette is changed to something else entirely, opening dark with an accent button");

            await db.SaveChangesAsync();
        }

        await using (var db = harness.NewContext())
        {
            var theme = await db.Set<PresentationProfile>().FirstAsync(t => t.Id == themeId);
            Check.True(theme.DefaultScheme == ColorScheme.Dark && theme.PrimaryFill == ButtonFill.Accent,
                "the scheme and the button are stored, read back from the database");
        }

        await WriteThemeSnapshot(harness, clock, themeId);

        await using (var db = harness.NewContext())
        {
            var history = await db.ContentSnapshots
                .Where(s => s.Profile == themeId)
                .OrderBy(s => s.Revision)
                .ToListAsync();

            Check.True(history.Count == 2,
                $"the theme has a history of its own ({history.Count} revisions)");
            Check.True(history[0].Revision == 1 && history[1].Revision == 2,
                "numbered from one, with no gap");

            var theme = await db.Set<PresentationProfile>().FirstAsync(t => t.Id == themeId);
            var restorer = new ThemeContentRestorer(clock);

            Check.Ok(restorer.Restore(theme, history[0].Payload), "the first revision restores");
            await db.SaveChangesAsync();
        }

        await using (var db = harness.NewContext())
        {
            var theme = await db.Set<PresentationProfile>().FirstAsync(t => t.Id == themeId);

            Check.True(theme.Light.Surface.R == 0xFF && theme.Light.Text.R == 0x1A,
                "and the original palette is back, read from the database rather than from memory");
            Check.True(theme.Name == "Noir", "with the name it had");
            Check.True(theme.DefaultScheme == ColorScheme.Light && theme.PrimaryFill == ButtonFill.Ink,
                "and it opens light with the ink button again, as that revision did");

            // A revision written before the theme had a scheme or a button carries neither; it
            // reads as what every theme was then.
            var older = System.Text.Json.Nodes.JsonNode.Parse(
                (await db.ContentSnapshots.Where(s => s.Profile == themeId).OrderBy(s => s.Revision).LastAsync()).Payload)!.AsObject();
            foreach (var name in new[] { "defaultScheme", "DefaultScheme", "primaryFill", "PrimaryFill" }) older.Remove(name);
            Check.Ok(new ThemeContentRestorer(clock).Restore(theme, older.ToJsonString()),
                "a revision from before the scheme and the button restores");
            Check.True(theme.DefaultScheme == ColorScheme.Light && theme.PrimaryFill == ButtonFill.Ink,
                "as a theme that opens light with the ink button");
        }

        Check.Section("Revisions / a theme's revision can be named");

        // The relabel handler checked a work item or a portfolio and answered not-found for
        // everything else, so the one history BUILD-PLAN L8 singled out was the one whose
        // revisions could not be kept past the retention window.
        await using (var db = harness.NewContext())
        {
            var relabel = Relabeller(db);
            var owner = (await new PortfolioRepository(db).GetById(portfolioId, default))!.OwnerId.Value;
            var first = await db.ContentSnapshots
                .Where(s => s.Profile == themeId).OrderBy(s => s.Revision).FirstAsync();
            var someWorkRevision = await db.ContentSnapshots.FirstAsync(s => s.WorkItem != null);

            Check.Fails(await relabel.Handle(new Application.Content.RelabelContentSnapshotCommand(
                    Guid.NewGuid(), Application.Content.SnapshotParent.Theme, themeId.Value, first.Id.Value, "Mine"), default),
                "theme.not_found", "somebody else's theme answers not-found, as its rollback does");
            Check.Fails(await relabel.Handle(new Application.Content.RelabelContentSnapshotCommand(
                    owner, Application.Content.SnapshotParent.Theme, Guid.NewGuid(), first.Id.Value, "Nowhere"), default),
                "theme.not_found", "and so does a theme that does not exist");
            Check.Fails(await relabel.Handle(new Application.Content.RelabelContentSnapshotCommand(
                    owner, Application.Content.SnapshotParent.Theme, themeId.Value, someWorkRevision.Id.Value, "Not a palette"), default),
                "snapshot.not_found", "a work item's revision is not found under the theme's route");
            Check.Fails(await relabel.Handle(new Application.Content.RelabelContentSnapshotCommand(
                    owner, Application.Content.SnapshotParent.Portfolio, portfolioId.Value, first.Id.Value, "Wrong door"), default),
                "snapshot.not_found", "nor is the theme's revision under the portfolio's");
            Check.Fails(await relabel.Handle(new Application.Content.RelabelContentSnapshotCommand(
                    owner, Application.Content.SnapshotParent.Theme, themeId.Value, first.Id.Value,
                    new string('l', ContentSnapshot.MaxLabelLength + 1)), default),
                "snapshot.label", "a label longer than the list can show is refused");
            Check.Ok(await relabel.Handle(new Application.Content.RelabelContentSnapshotCommand(
                    owner, Application.Content.SnapshotParent.Theme, themeId.Value, first.Id.Value, "Noir, as launched"), default),
                "the owner names the palette that worked");
        }

        await using (var db = harness.NewContext())
        {
            var first = await db.ContentSnapshots
                .Where(s => s.Profile == themeId).OrderBy(s => s.Revision).FirstAsync();
            Check.True(first.Label == "Noir, as launched", "and the name is kept, read back from the database");
        }
    }

    /// <summary>Runs the real writer against a real event, the way the dispatcher would.</summary>
    private static async Task WriteThemeSnapshot(
        SqliteHarness harness, FixedClock clock, PresentationProfileId themeId)
    {
        await using var db = harness.NewContext();

        var writer = new ThemeSnapshotWriter(
            new PresentationProfileRepository(db), new PortfolioRepository(db),
            new ContentSnapshotRepository(db), new EfUnitOfWork(db), clock,
            NullLogger<ThemeSnapshotWriter>.Instance);

        await writer.Handle(new OutboxMessage
        {
            MessageId = Guid.NewGuid(),
            Type = nameof(PresentationProfileChanged),
            Payload = Folio.Infrastructure.Persistence.JsonStore.WriteObject(
                new PresentationProfileChanged(themeId, new PortfolioId(Guid.Empty), clock.UtcNow)),
            OccurredAt = clock.UtcNow,
        }, default);
    }

    public static async Task PayloadIsCompressed(SqliteHarness harness, FixedClock clock)
    {
        Check.Section("Revisions / the payload is stored compressed");

        // Repetitive on purpose: a snapshot is a serialised aggregate, so its JSON is mostly
        // repeated key names - which is the shape gzip is good at, and the shape this stores.
        var json = "{\"blocks\":[" + string.Join(",", Enumerable.Range(0, 120).Select(i =>
            $"{{\"order\":{i},\"type\":\"RichText\",\"markdown\":\"The original words, again.\"}}")) + "]}";

        var snapshot = ContentSnapshot.ForWorkItem(
            WorkItemId.New(), 1, json, new UserId(Guid.NewGuid()), clock).Value;

        await using (var db = harness.NewContext())
        {
            db.Set<ContentSnapshot>().Add(snapshot);
            await db.SaveChangesAsync();
        }

        // Addressed by rowid rather than by Id: the provider decides how a Guid is spelled in
        // the column, and this assertion is about the payload, not about that.
        var stored = await harness.ScalarAsync(
            "SELECT Payload FROM ContentSnapshots ORDER BY rowid DESC LIMIT 1");

        Check.True(stored is not null, "the snapshot was written");
        Check.True(stored!.StartsWith("gz:", StringComparison.Ordinal),
            "and the column holds a compressed value rather than the JSON");
        Check.True(stored.Length < json.Length / 2,
            $"which is under half the size of the JSON ({stored.Length} vs {json.Length} chars)");

        await using (var db = harness.NewContext())
        {
            var read = await db.Set<ContentSnapshot>().FirstAsync(x => x.Id == snapshot.Id);

            Check.True(read.Payload == json,
                "and reading it back gives the JSON exactly");
            Check.True(read.PayloadHash == snapshot.PayloadHash,
                "so the hash that dedupes an identical publish still matches");
        }

        // What a row written before the conversion existed looks like: plain JSON, no marker.
        // Put there with SQL, because the model is the thing being tested.
        await harness.ScalarAsync(
            "UPDATE ContentSnapshots SET Payload = '{\"legacy\":true}' "
            + "WHERE rowid = (SELECT MAX(rowid) FROM ContentSnapshots)");

        await using (var db = harness.NewContext())
        {
            var legacy = await db.Set<ContentSnapshot>().FirstAsync(x => x.Id == snapshot.Id);

            Check.True(legacy.Payload == "{\"legacy\":true}",
                $"an uncompressed row still reads as the JSON it holds (got {legacy.Payload})");
        }
    }

    public static async Task Portfolio(SqliteHarness harness, FixedClock clock, PortfolioId portfolioId)
    {
        Check.Section("Revisions / the portfolio half");

        await using (var db = harness.NewContext())
        {
            var portfolio = await db.Portfolios.FirstAsync(p => p.Id == portfolioId);
            portfolio.UpdateSeo(Domain.Work.SeoMetadata.Create("First title", "First description").Value, clock);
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
            portfolio.UpdateSeo(Domain.Work.SeoMetadata.Create("Second title", "Rewritten").Value, clock);
            await db.SaveChangesAsync();
        }

        await using (var db = harness.NewContext())
        {
            var portfolios = new PortfolioRepository(db);
            var owner = (await portfolios.GetById(portfolioId, default))!.OwnerId.Value;
            var slugBefore = (await portfolios.GetById(portfolioId, default))!.Slug.Value;

            var rollback = new Application.Content.RollbackPortfolioHandler(
                new ContentSnapshotRepository(db), portfolios,
                new PortfolioContentRestorer(clock), new EfUnitOfWork(db));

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
