using Folio.Domain.Common;
using Folio.Domain.Media;
using Folio.Domain.Pages;
using Folio.Domain.Site;
using Folio.Domain.Work;
using Folio.TestKit;
using Microsoft.EntityFrameworkCore;

namespace Folio.Infrastructure.Tests;

/// <summary>
/// The management layer against a real schema. Every assertion here reads through a second
/// context, so nothing can pass by finding the object still in memory - the mistake that made
/// the projection tests green while WorkItem.Disciplines was not mapped at all.
/// </summary>
public static class ManagementPersistenceTests
{
    public static async Task Run(SqliteHarness harness, FixedClock clock, PortfolioId portfolioId)
    {
        Check.Section("Site settings persistence");

        await using (var db = harness.NewContext())
        {
            var settings = SiteSettings.Create(portfolioId, "Onise Tsotskhalashvili").Value;
            settings.UpdateDefaults("Portfolio", "Backend, games, film.", null, null);
            settings.UpdateIndexing(RobotsPolicy.Deny, false, "folio.ge");
            settings.SetTimeZone("Asia/Tbilisi");

            db.SiteSettings.Add(settings);
            await db.SaveChangesAsync();
        }

        await using (var db = harness.NewContext())
        {
            var read = await db.SiteSettings.AsNoTracking()
                .FirstAsync(s => s.PortfolioId == portfolioId);

            Check.True(read.SiteName == "Onise Tsotskhalashvili", "the site name round-trips");
            Check.True(read.DefaultMetaDescription == "Backend, games, film.",
                "the meta description round-trips");
            Check.True(read.Robots == RobotsPolicy.Deny, "the robots policy round-trips as an enum");

            // The kill switch is the field most likely to be lost to a default, and losing it
            // silently means a site that was meant to be private gets indexed.
            Check.True(!read.IndexingEnabled, "indexing disabled survives the round trip");
            Check.True(read.CanonicalHost == "folio.ge" && read.TimeZone == "Asia/Tbilisi",
                "the canonical host and time zone round-trip");
        }

        Check.Section("Pages persistence");

        PageId pageId;

        await using (var db = harness.NewContext())
        {
            var page = Page.Create(
                portfolioId, PageKind.Privacy, Slug.Create("privacy").Value, "Privacy").Value;

            var body = Markdown.Create("We keep no analytics, and no cookies beyond the session.").Value;
            page.ReplaceBlocks(new ContentBlock[] { RichTextBlock.Create(0, body).Value });
            page.Publish();

            db.Pages.Add(page);
            await db.SaveChangesAsync();
            pageId = page.Id;
        }

        await using (var db = harness.NewContext())
        {
            var read = await db.Pages.AsNoTracking().FirstAsync(p => p.Id == pageId);

            Check.True(read.Slug.Value == "privacy", "the page slug round-trips through its converter");
            Check.True(read.Kind == PageKind.Privacy, "the page kind round-trips");
            Check.True(read.State == PublicationState.Published, "the published state round-trips");

            // Blocks are stored as JSON and rehydrated through the domain factory, so this is
            // the assertion that the stored shape is one the factory can still read back.
            Check.True(read.Blocks.Count == 1, "the block survived the round trip");
            Check.True(read.Blocks[0] is RichTextBlock rich
                       && rich.Body.Value.StartsWith("We keep no analytics", StringComparison.Ordinal),
                "the block came back as a RichTextBlock with its text intact");
        }

        // Editing one field must not drop the others. The JSON column is written wholesale, so
        // a rename that forgot to carry the blocks would empty a published page.
        await using (var db = harness.NewContext())
        {
            var page = await db.Pages.FirstAsync(p => p.Id == pageId);
            page.Rename("Privacy notice", 3, false);
            await db.SaveChangesAsync();
        }

        await using (var db = harness.NewContext())
        {
            var read = await db.Pages.AsNoTracking().FirstAsync(p => p.Id == pageId);

            Check.True(read.Title == "Privacy notice" && read.Order == 3 && !read.ShowInFooter,
                "the rename was stored");
            Check.True(read.Blocks.Count == 1, "renaming a page did not drop its content");
        }

        // Everything above and below is read through a second context, which is only meaningful
        // if a second context is genuinely a second context. Asserted rather than assumed: a
        // shared identity map would make every round-trip claim in this file vacuous.
        await using (var writing = harness.NewContext())
        await using (var reading = harness.NewContext())
        {
            var tracked = await writing.Pages.FirstAsync(p => p.Id == pageId);
            tracked.Rename("Not saved", 9, true);

            var elsewhere = await reading.Pages.AsNoTracking().FirstAsync(p => p.Id == pageId);

            Check.True(elsewhere.Title == "Privacy notice",
                "an unsaved change in one context is invisible in another, so these reads are real reads");
        }

        Check.Section("Redirect persistence");

        RedirectId redirectId;

        await using (var db = harness.NewContext())
        {
            var redirect = Redirect.Create(portfolioId, "/Old-Work/", "/work", 301, clock).Value;
            redirect.RecordHit();
            redirect.RecordHit();

            db.Redirects.Add(redirect);
            await db.SaveChangesAsync();
            redirectId = redirect.Id;
        }

        await using (var db = harness.NewContext())
        {
            var read = await db.Redirects.AsNoTracking().FirstAsync(r => r.Id == redirectId);

            Check.True(read.FromPath == "/old-work", "the normalised source path is what was stored");
            Check.True(read.StatusCode == 301, "the status code round-trips");
            Check.True(read.HitCount == 2, "the hit count round-trips rather than resetting");
        }

        // What the resolve query does, done against the real store: the count has to survive a
        // read-modify-write, not just an insert.
        await using (var db = harness.NewContext())
        {
            var redirect = await db.Redirects.FirstAsync(
                r => r.PortfolioId == portfolioId && r.FromPath == "/old-work");
            redirect.RecordHit();
            await db.SaveChangesAsync();
        }

        await using (var db = harness.NewContext())
        {
            var read = await db.Redirects.AsNoTracking().FirstAsync(r => r.Id == redirectId);
            Check.True(read.HitCount == 3, "a hit recorded on a loaded row is written back");
        }

        Check.Section("Spec preset persistence");

        await using (var db = harness.NewContext())
        {
            var preset = SpecPreset.Create(
                portfolioId, "Wide grid", SpecPresetKind.Layout, "{\"columns\":12}", clock).Value;

            db.SpecPresets.Add(preset);
            await db.SaveChangesAsync();
        }

        await using (var db = harness.NewContext())
        {
            var read = await db.SpecPresets.AsNoTracking()
                .FirstAsync(p => p.PortfolioId == portfolioId);

            Check.True(read.Name == "Wide grid" && read.Kind == SpecPresetKind.Layout,
                "the preset name and kind round-trip");
            Check.True(read.Spec == "{\"columns\":12}",
                "the spec is stored verbatim - it is a payload, not something to reinterpret");
        }

        Check.Section("Media collection persistence");

        MediaCollectionId collectionId;
        var mediaA = MediaId.New();
        var mediaB = MediaId.New();

        await using (var db = harness.NewContext())
        {
            var collection = MediaCollection.Create(
                UserId.New(), "Act one", MediaCollectionKind.Board, WorkItemId.New()).Value;

            collection.ReplaceItems(new[]
            {
                new MediaCollectionItem(mediaA, 0),
                new MediaCollectionItem(mediaB, 1)
            });

            db.MediaCollections.Add(collection);
            await db.SaveChangesAsync();
            collectionId = collection.Id;
        }

        await using (var db = harness.NewContext())
        {
            var read = await db.MediaCollections.AsNoTracking().FirstAsync(c => c.Id == collectionId);

            Check.True(read.Kind == MediaCollectionKind.Board && read.WorkItem is not null,
                "a board round-trips with the work item it belongs to");
            Check.True(read.Items.Count == 2, "both items survived the round trip");

            // Order is the whole point of a board: panels out of sequence are a different scene.
            Check.True(read.Items.OrderBy(i => i.Order).First().Media == mediaA,
                "the stored order is the order that was filed");
        }

        await using (var db = harness.NewContext())
        {
            var collection = await db.MediaCollections.FirstAsync(c => c.Id == collectionId);
            collection.Rename("Act one, revised");
            await db.SaveChangesAsync();
        }

        await using (var db = harness.NewContext())
        {
            var read = await db.MediaCollections.AsNoTracking().FirstAsync(c => c.Id == collectionId);
            Check.True(read.Name == "Act one, revised", "the rename was stored");
            Check.True(read.Items.Count == 2, "renaming a collection did not drop what was filed in it");
        }
    }
}
