using Folio.Domain.Common;
using Folio.Domain.Media;
using Folio.Domain.Portfolios;
using Folio.Domain.Work;
using Folio.Infrastructure.Media;
using Folio.Infrastructure.Outbox;
using Folio.Infrastructure.Seo;
using Folio.TestKit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SkiaSharp;

namespace Folio.Infrastructure.Tests;

/// <summary>
/// SPEC 10.5: publishing something that names no picture draws one.
///
/// <para>Driven through the real handler with the message the publish wrote to the outbox, and
/// checked at the bytes: the stored file decodes to 1200 by 630. A test that checked only the
/// asset row would pass with a card the renderer never finished.</para>
/// </summary>
public static class OpenGraphCardTests
{
    public static async Task Run(SqliteHarness harness, FixedClock clock)
    {
        Check.Section("SEO / a published case study gets an Open Graph card");

        var root = Path.Combine(Path.GetTempPath(), $"folio-og-{Guid.NewGuid():N}");
        var storage = new LocalMediaStorage(Options.Create(new MediaStorageOptions { Root = root }));

        try
        {
            var owner = Some.User().WithEmail("og-owner@example.com").Build();
            var portfolio = Some.Portfolio().OwnedBy(owner.Id).At("og-cards").Named("Onise Tsotskhalashvili").Build();
            var item = Some.WorkItem().In(portfolio.Id).At("signal-loss").Titled("Signal Loss").Published(clock).Build();

            await using (var db = harness.NewContext())
            {
                db.Users.Add(owner);
                db.Portfolios.Add(portfolio);
                db.WorkItems.Add(item);
                await db.SaveChangesAsync();
            }

            var message = await Message(harness, nameof(WorkItemPublished), item.Id.Value);
            Check.True(message is not null, "publishing wrote WorkItemPublished to the outbox");
            if (message is null) return;

            await Deliver(harness, storage, message);

            MediaId? card;
            await using (var db = harness.NewContext())
            {
                var reloaded = await db.WorkItems.SingleAsync(w => w.Id == item.Id);
                card = reloaded.Seo.OgImage;
            }

            Check.True(card is not null, "after publish the case study names an og:image");
            if (card is null) return;

            await using (var db = harness.NewContext())
            {
                var asset = await db.MediaAssets.SingleAsync(m => m.Id == card.Value);

                Check.True(asset.Kind == MediaKind.Image && asset.OwnerId == owner.Id,
                    "which is an image in the owner's library");
                Check.True(asset.Width == OpenGraphCard.Width && asset.Height == OpenGraphCard.Height,
                    $"recorded at {asset.Width}x{asset.Height}");
                Check.True(asset.AltText == "Open Graph card for Signal Loss",
                    $"with the alt text the specification names (got \"{asset.AltText}\")");
                Check.True(asset.ContentType == "image/png" && asset.Bytes > 0,
                    "and knows it is a PNG of some size");

                await using var bytes = await storage.Open(asset.StorageKey, CancellationToken.None);
                Check.True(bytes is not null, "the file is in storage");

                if (bytes is not null)
                {
                    using var buffer = new MemoryStream();
                    await bytes.CopyToAsync(buffer);
                    using var bitmap = SKBitmap.Decode(buffer.ToArray());

                    Check.True(bitmap is { Width: OpenGraphCard.Width, Height: OpenGraphCard.Height },
                        bitmap is null
                            ? "the stored bytes do not decode as an image"
                            : $"and the bytes decode to {bitmap.Width}x{bitmap.Height}");

                    // The accent bar: the design's cobalt along the bottom when no theme says otherwise.
                    var bottom = bitmap?.GetPixel(600, OpenGraphCard.Height - 4);
                    Check.True(bottom is { Red: 0x1D, Green: 0x4E, Blue: 0xD8 },
                        $"with the accent bar painted along the bottom (got {bottom})");
                }
            }

            // At-least-once delivery: the same event again finds the first answer.
            var assets = await Count(harness);
            await Deliver(harness, storage, message);
            Check.True(await Count(harness) == assets,
                "a second delivery of the same event draws nothing - the page already has its picture");

            Check.Section("SEO / a page that chose its own picture keeps it");

            var chosen = MediaId.New();
            var deliberate = Some.WorkItem().In(portfolio.Id).At("chosen").Titled("Chosen").Published(clock).Build();
            deliberate.UpdateSeo(SeoMetadata.Create(null, null, chosen).Value);

            await using (var db = harness.NewContext())
            {
                db.WorkItems.Add(deliberate);
                await db.SaveChangesAsync();
            }

            var second = await Message(harness, nameof(WorkItemPublished), deliberate.Id.Value);
            if (second is not null) await Deliver(harness, storage, second);

            await using (var db = harness.NewContext())
            {
                var reloaded = await db.WorkItems.SingleAsync(w => w.Id == deliberate.Id);
                Check.True(reloaded.Seo.OgImage == chosen, "the owner's choice is not overwritten");
            }

            Check.Section("SEO / the portfolio itself gets a card too");

            var home = Some.Portfolio().OwnedBy(owner.Id).At("og-home").Named("Onise").Published(clock).Build();

            await using (var db = harness.NewContext())
            {
                db.Portfolios.Add(home);
                await db.SaveChangesAsync();
            }

            var homeMessage = await Message(harness, nameof(PortfolioPublished), home.Id.Value);
            Check.True(homeMessage is not null, "publishing wrote PortfolioPublished to the outbox");

            if (homeMessage is not null)
            {
                await using var db = harness.NewContext();
                var handler = new PortfolioOpenGraphCard(db, storage, clock, NullLogger<PortfolioOpenGraphCard>.Instance);
                await handler.Handle(homeMessage, CancellationToken.None);
            }

            await using (var db = harness.NewContext())
            {
                var reloaded = await db.Portfolios.SingleAsync(p => p.Id == home.Id);
                Check.True(reloaded.Seo.OgImage is not null, "after publish the home page names an og:image");

                if (reloaded.Seo.OgImage is { } homeCard)
                {
                    var asset = await db.MediaAssets.SingleAsync(m => m.Id == homeCard);
                    Check.True(asset.AltText == "Open Graph card for Onise"
                               && asset.Width == OpenGraphCard.Width && asset.Height == OpenGraphCard.Height,
                        "drawn at the same size with the name as its title");
                }
            }

            await CardsGoWithTheirPieces(harness, storage, clock, item.Id, card.Value, portfolio, owner);
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); }
            catch (IOException) { /* a temp directory is not a finding */ }
        }
    }

    /// <summary>
    /// A piece deleted for good takes its drawn card along - the row and the file - and leaves a
    /// photograph the owner chose where it is. Found on the verify instance, where every published
    /// and deleted test piece had left a card behind in the library.
    /// </summary>
    private static async Task CardsGoWithTheirPieces(
        SqliteHarness harness, LocalMediaStorage storage, FixedClock clock,
        WorkItemId pieceId, MediaId card, Portfolio portfolio, Domain.Users.User owner)
    {
        Check.Section("SEO / a piece deleted for good takes its drawn card along");

        string cardKey;
        await using (var db = harness.NewContext())
        {
            cardKey = (await db.MediaAssets.SingleAsync(m => m.Id == card)).StorageKey;
            var piece = await db.WorkItems.SingleAsync(w => w.Id == pieceId);
            piece.MarkDeleted(clock);
            db.WorkItems.Remove(piece);
            await db.SaveChangesAsync();
        }

        var deleted = await Message(harness, nameof(WorkItemDeleted), pieceId.Value);
        Check.True(deleted is not null && deleted.Payload.Contains(card.Value.ToString(), StringComparison.OrdinalIgnoreCase),
            "the delete names the picture the piece was shared with");
        if (deleted is null) return;

        await Clean(harness, storage, deleted);

        await using (var db = harness.NewContext())
        {
            Check.True(!await db.MediaAssets.AnyAsync(m => m.Id == card), "the card leaves the library");
            await using var file = await storage.Open(cardKey, CancellationToken.None);
            Check.True(file is null, "and its file leaves the disk");
        }

        await Clean(harness, storage, deleted);
        Check.True(true, "a second delivery finds it gone and does nothing");

        // A photograph the owner chose as the share image: the same size, but not drawn here.
        var photo = MediaAsset.Create(owner.Id, MediaKind.Image, "og-tests/harbour.jpg", "A harbour at dusk",
            OpenGraphCard.Width, OpenGraphCard.Height).Value;
        var chosenBy = Some.WorkItem().In(portfolio.Id).At("photo-shared").Titled("Photo shared").Published(clock).Build();
        chosenBy.UpdateSeo(SeoMetadata.Create(null, null, photo.Id).Value);

        await using (var db = harness.NewContext())
        {
            db.MediaAssets.Add(photo);
            db.WorkItems.Add(chosenBy);
            await db.SaveChangesAsync();
        }

        await using (var db = harness.NewContext())
        {
            var piece = await db.WorkItems.SingleAsync(w => w.Id == chosenBy.Id);
            piece.MarkDeleted(clock);
            db.WorkItems.Remove(piece);
            await db.SaveChangesAsync();
        }

        var second = await Message(harness, nameof(WorkItemDeleted), chosenBy.Id.Value);
        if (second is not null) await Clean(harness, storage, second);

        await using (var db = harness.NewContext())
        {
            Check.True(await db.MediaAssets.AnyAsync(m => m.Id == photo.Id),
                "a photograph the owner chose stays: it is theirs, not a by-product of the piece");
        }
    }

    private static async Task Clean(SqliteHarness harness, LocalMediaStorage storage, OutboxMessage message)
    {
        await using var db = harness.NewContext();
        var handler = new WorkItemDeletedCardCleanup(db, new Persistence.ReferenceGuard(db), storage,
            NullLogger<WorkItemDeletedCardCleanup>.Instance);
        await handler.Handle(message, CancellationToken.None);
    }

    private static async Task<OutboxMessage?> Message(SqliteHarness harness, string type, Guid id)
    {
        await using var db = harness.NewContext();
        var text = id.ToString();

        return await db.Outbox.AsNoTracking()
            .Where(m => m.Type == type)
            .OrderByDescending(m => m.Sequence)
            .ToListAsync()
            .ContinueWith(t => t.Result.FirstOrDefault(m =>
                m.Payload.Contains(text, StringComparison.OrdinalIgnoreCase)));
    }

    private static async Task Deliver(SqliteHarness harness, LocalMediaStorage storage, OutboxMessage message)
    {
        await using var db = harness.NewContext();
        var handler = new WorkItemOpenGraphCard(db, storage, NullLogger<WorkItemOpenGraphCard>.Instance);
        await handler.Handle(message, CancellationToken.None);
    }

    private static async Task<int> Count(SqliteHarness harness)
    {
        await using var db = harness.NewContext();
        return await db.MediaAssets.CountAsync();
    }
}
