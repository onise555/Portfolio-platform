using Folio.Application.Common;
using Folio.Domain.Common;
using Folio.Domain.Media;
using Folio.Domain.Work;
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

            var card = Folio.Application.Contracts.WorkItemProjection.ToSummary(row);
            Check.True(card.CoverImage?.Variants?.Any(v => v.Url == "/media/covers/variant-probe-1280.webp" && v.Width == 1280) == true,
                "and the card turns them into served addresses a srcset can use");

            Check.True(row.Seo?.MetaTitle == "A probe for search",
                "the owner's row reads the SEO record in the same statement");
        }
    }
}
