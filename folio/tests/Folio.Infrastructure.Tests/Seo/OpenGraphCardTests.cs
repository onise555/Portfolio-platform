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

            await Deliver(harness, storage, message, clock);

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
            await Deliver(harness, storage, message, clock);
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
            if (second is not null) await Deliver(harness, storage, second, clock);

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
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); }
            catch (IOException) { /* a temp directory is not a finding */ }
        }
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

    private static async Task Deliver(
        SqliteHarness harness, LocalMediaStorage storage, OutboxMessage message, FixedClock clock)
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
