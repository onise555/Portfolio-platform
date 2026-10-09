using Folio.Application.Common;
using Folio.Domain.Common;
using Folio.Domain.Media;
using Folio.Domain.Work;
using Folio.Domain.Work.Facets;
using Microsoft.EntityFrameworkCore;
using Folio.Infrastructure.Persistence.Repositories;
using Folio.TestKit;

namespace Folio.Infrastructure.Tests;

/// <summary>
/// The work list's cover carries its renditions, and the owner's row its SEO record - both read
/// in the list's own statement, through SQL, which is where a projection of a JSON column inside a
/// correlated subquery would fail if the provider could not translate it.
/// </summary>
public static class CoverVariantTests
{
    public static async Task Run(SqliteHarness harness, FixedClock clock, PortfolioId portfolioId)
    {
        Check.Section("Work list / a cover offers its renditions, and a row its SEO");

        var asset = MediaAsset.Create(UserId.New(), MediaKind.Image, "covers/variant-probe.png",
            "A probe cover", 2400, 1600).Value;
        Check.Ok(asset.ReplaceVariants(new[]
        {
            MediaVariant.Create(MediaVariantFormat.Avif, 640, "covers/variant-probe-640.avif", 20_000).Value,
            MediaVariant.Create(MediaVariantFormat.WebP, 1280, "covers/variant-probe-1280.webp", 60_000).Value,
        }), "the cover has two renditions");

        var item = Some.WorkItem().In(portfolioId).Titled("Variant probe").At("variant-probe").Build();
        item.SetCover(asset.Id);
        item.UpdateSeo(SeoMetadata.Create("A probe for search", "What a search result says about it.").Value);

        await using (var db = harness.NewContext())
        {
            db.MediaAssets.Add(asset);
            db.WorkItems.Add(item);
            await db.SaveChangesAsync();
        }

        await using (var db = harness.NewContext())
        {
            var page = await new WorkItemRepository(db).ListByPortfolio(
                portfolioId, WorkFilter.All, publishedOnly: false, PageRequest.Of(1, 100), default);
            var row = page.Items.Single(r => r.Id == item.Id.Value);

            Check.True(row.CoverImage?.Variants is { Count: 2 } variants
                       && variants.Any(v => v is { Format: "Avif", Width: 640, StorageKey: "covers/variant-probe-640.avif" }),
                $"the list row's cover carries both renditions ({row.CoverImage?.Variants?.Count})");

            Check.True(row.UpdatedAt is { } updated && updated > DateTimeOffset.UnixEpoch,
                $"the list row says when the piece last changed, for the owner's list ({row.UpdatedAt:O})");

            var card = Folio.Application.Contracts.WorkItemProjection.ToSummary(row);
            Check.True(card.CoverImage?.Variants?.Any(v => v.Url == "/media/covers/variant-probe-1280.webp" && v.Width == 1280) == true,
                "and the card turns them into served addresses a srcset can use");

            Check.True(row.Seo?.MetaTitle == "A probe for search",
                "the owner's row reads the SEO record in the same statement");
            Check.True(row.Lead is { Kind: "Image", Poster: null } lead && lead.Media.Variants.Count == 2,
                "and a piece with only a cover leads with it, renditions included");

            var uploaded = await new MediaAssetRepository(db).UploadedAt(new[] { asset.Id, MediaId.New() }, default);
            Check.True(uploaded.Count == 1 && uploaded[asset.Id] == harness.Clock.UtcNow,
                "the library reads when a file came in from the row's own stamp, and knows nothing of an id it does not hold");
        }

        Check.Section("Work list / by the last change, when the owner asks");

        var start = harness.Clock.UtcNow;
        var earlier = Some.WorkItem().In(portfolioId).Titled("Order probe, older").At("order-probe-older").Build();
        await using (var db = harness.NewContext())
        {
            db.WorkItems.Add(earlier);
            await db.SaveChangesAsync();
        }
        harness.Clock.Advance(TimeSpan.FromMinutes(1));
        var later = Some.WorkItem().In(portfolioId).Titled("Order probe, newer").At("order-probe-newer").Build();
        await using (var db = harness.NewContext())
        {
            db.WorkItems.Add(later);
            await db.SaveChangesAsync();
        }
        harness.Clock.Advance(TimeSpan.FromMinutes(1));
        await using (var db = harness.NewContext())
        {
            var tracked = await db.WorkItems.FirstAsync(w => w.Id == earlier.Id);
            Check.Ok(tracked.UpdateBasics("Order probe, older, edited", tracked.Summary), "the older probe is edited last");
            await db.SaveChangesAsync();
        }

        await using (var db = harness.NewContext())
        {
            var repo = new WorkItemRepository(db);
            var byUpdate = (await repo.ListByPortfolio(portfolioId, WorkFilter.All, publishedOnly: false, PageRequest.Of(1, 100), default,
                new Folio.Application.Abstractions.WorkListNarrowing(Order: Folio.Application.Abstractions.WorkListOrder.Updated)))
                .Items.Select(r => r.Id).ToList();
            Check.True(byUpdate.IndexOf(earlier.Id.Value) == 0 && byUpdate.IndexOf(earlier.Id.Value) < byUpdate.IndexOf(later.Id.Value),
                "by the last change, the piece edited last is first - made earlier or not");
            var byPublication = (await repo.ListByPortfolio(portfolioId, WorkFilter.All, publishedOnly: false, PageRequest.Of(1, 100), default))
                .Items.Select(r => r.Id).ToList();
            Check.True(byPublication.IndexOf(later.Id.Value) < byPublication.IndexOf(earlier.Id.Value),
                "and by default two drafts stay in the order they were made, newest first");
        }
        harness.Clock.UtcNow = start;

        Check.Section("Work list / a film leads with its clip; a case study keeps its captions and languages");

        var clip = MediaAsset.Create(UserId.New(), MediaKind.Video, "films/lead-probe.mp4", "The opening shot",
            durationMs: 600_000).Value;
        var still = MediaAsset.Create(UserId.New(), MediaKind.Image, "films/lead-probe.jpg", "A still").Value;
        var film = Some.WorkItem().In(portfolioId).Titled("Lead probe").At("lead-probe").Build();
        film.SetFacet(FilmFacet.Create(FilmFormat.ShortFilm, ProductionRole.Director, clip.Id, still.Id,
            duration: TimeSpan.FromMinutes(10)).Value);
        film.SetCover(asset.Id);
        film.ReplaceBlocks(new ContentBlock[]
        {
            CodeBlock.Create(0, "glsl", "void main() {}", caption: "The grain shader.").Value,
            EmbedBlock.Create(1, WebUrl.Create("https://example.com/talk").Value, EmbedProvider.Other, caption: "The talk").Value,
        });
        film.SetTranslation(Translation.Create("ka", "წამყვანი", "მოკლე ფილმი.").Value);
        film.SetBlockTranslation(BlockTranslation.Create("ka", new ContentBlock[]
        {
            CodeBlock.Create(0, "glsl", "void main() {}", caption: "მარცვლის შეიდერი.").Value,
        }).Value);

        await using (var db = harness.NewContext())
        {
            db.MediaAssets.AddRange(clip, still);
            db.WorkItems.Add(film);
            await db.SaveChangesAsync();
        }

        await using (var db = harness.NewContext())
        {
            var page = await new WorkItemRepository(db).ListByPortfolio(
                portfolioId, WorkFilter.All, publishedOnly: false, PageRequest.Of(1, 100), default);
            var lead = page.Items.Single(r => r.Id == film.Id.Value).Lead;
            Check.True(lead is { Kind: "Video" } && lead.Media.Url == "/media/films/lead-probe.mp4"
                       && lead.Media.DurationMs == 600_000 && lead.Poster?.Url == "/media/films/lead-probe.jpg",
                "a film leads with its clip and its poster, read for the whole page at once");

            var stored = await db.WorkItems.FirstAsync(w => w.Id == film.Id);
            Check.True(((CodeBlock)stored.Blocks[0]).Caption == "The grain shader."
                       && ((EmbedBlock)stored.Blocks[1]).Caption == "The talk",
                "captions on code and an embed survive the round trip");
            Check.True(((CodeBlock)stored.BlocksIn("ka")[0]).Caption == "მარცვლის შეიდერი."
                       && stored.BlocksIn("en").Count == 2,
                "and so does the Georgian case study, in a column of its own");
        }
    }
}
