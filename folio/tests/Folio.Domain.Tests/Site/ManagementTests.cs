using Folio.Domain.Common;
using Folio.Domain.Media;
using Folio.Domain.Pages;
using Folio.Domain.Site;
using Folio.Domain.Work;
using Folio.TestKit;

namespace Folio.Domain.Tests;

/// <summary>
/// The management layer: what the site is called, its standing pages, its redirects, its saved
/// composition, and the owner's filing of their own library.
///
/// <para>These five aggregates are the ones that decide what a visitor sees before any content
/// loads - the title in a tab, the robots policy, whether an old link still works. They are also
/// the ones nobody looks at twice, which is exactly why they are asserted here.</para>
/// </summary>
public static class ManagementTests
{
    public static void Run()
    {
        Check.Section("Site settings");

        var clock = new FixedClock();
        var pid = PortfolioId.New();

        Check.Fails(SiteSettings.Create(pid, "   "), "site.name", "blank site name rejected");
        Check.Fails(SiteSettings.Create(pid, new string('x', SiteSettings.MaxSiteName + 1)),
            "site.name", "over-long site name rejected");

        var settings = SiteSettings.Create(pid, "  Onise Tsotskhalashvili  ").Value;
        Check.True(settings.SiteName == "Onise Tsotskhalashvili", "site name is trimmed on create");
        Check.True(settings.IndexingEnabled, "indexing is on by default");
        Check.True(settings.Robots == RobotsPolicy.Allow, "robots defaults to Allow");
        Check.True(settings.TimeZone == "UTC", "time zone defaults to UTC");

        // The two meta limits are what search engines truncate at, so they are refused rather
        // than silently cut: a description that ends mid-word is worse than one that was fixed.
        Check.Fails(
            settings.UpdateDefaults(new string('t', SiteSettings.MaxMetaTitle + 1), null, null, null),
            "site.meta_title", "meta title over 70 chars rejected");
        Check.Fails(
            settings.UpdateDefaults(null, new string('d', SiteSettings.MaxMetaDescription + 1), null, null),
            "site.meta_description", "meta description over 160 chars rejected");

        var og = MediaId.New();
        Check.Ok(settings.UpdateDefaults("Portfolio", "Backend, games, film.", og, null),
            "defaults accepted at the limit");
        Check.True(settings.DefaultOgImage == og, "the og image is kept");

        // Omitting a field clears it. The alternative - treating null as "leave alone" - makes
        // removing an og image impossible to express.
        Check.Ok(settings.UpdateDefaults(null, null, null, null), "defaults can be cleared");
        Check.True(settings.DefaultOgImage is null && settings.DefaultMetaTitle is null,
            "clearing removes the og image and the meta title rather than keeping them");

        Check.Fails(settings.UpdateIndexing(RobotsPolicy.Allow, true, "not a host"),
            "site.canonical_host", "a hostname with a space rejected");
        Check.Fails(settings.UpdateIndexing(RobotsPolicy.Allow, true, new string('h', 254)),
            "site.canonical_host", "a hostname over 253 chars rejected");
        Check.Fails(settings.UpdateIndexing(RobotsPolicy.Allow, true, "https://folio.ge"),
            "site.canonical_host", "a scheme rejected");
        Check.Fails(settings.UpdateIndexing(RobotsPolicy.Allow, true, "folio.ge/work"),
            "site.canonical_host", "a path rejected");
        Check.Fails(settings.UpdateIndexing(RobotsPolicy.Allow, true, "-folio.ge"),
            "site.canonical_host", "a label starting with a hyphen rejected");
        Check.Fails(settings.UpdateIndexing(RobotsPolicy.Allow, true, "folio..ge"),
            "site.canonical_host", "an empty label rejected");
        Check.Fails(settings.UpdateIndexing(RobotsPolicy.Allow, true, "folio.ge:http"),
            "site.canonical_host", "a non-numeric port rejected");

        // The shapes that must keep working: a hyphen inside a label, a bare host, and a port,
        // which is what a canonical host looks like on a development machine.
        Check.Ok(settings.UpdateIndexing(RobotsPolicy.Allow, true, "my-folio.ge"),
            "a hyphen inside a label accepted");
        Check.Ok(settings.UpdateIndexing(RobotsPolicy.Allow, true, "localhost"),
            "a single-label host accepted");
        Check.Ok(settings.UpdateIndexing(RobotsPolicy.Allow, true, "localhost:5001"),
            "a host with a port accepted");
        Check.Ok(settings.UpdateIndexing(RobotsPolicy.Deny, true, null),
            "no canonical host at all accepted");

        // The kill switch is separate from the policy: a site can be indexable in principle and
        // switched off in fact, which is what a staging host needs.
        Check.Ok(settings.UpdateIndexing(RobotsPolicy.Allow, false, "folio.ge"), "indexing can be switched off");
        Check.True(!settings.IndexingEnabled && settings.Robots == RobotsPolicy.Allow,
            "indexing off does not change the robots policy it overrides");

        Check.Fails(settings.SetTimeZone("  "), "site.time_zone", "blank time zone rejected");
        Check.Ok(settings.SetTimeZone("Asia/Tbilisi"), "a time zone is accepted");
        Check.Fails(settings.Rename(""), "site.name", "blank rename rejected");

        Check.Section("Pages");

        var slug = Slug.Create("privacy").Value;
        Check.Fails(Page.Create(pid, PageKind.Privacy, slug, "  "), "page.title", "blank page title rejected");
        Check.Fails(Page.Create(pid, PageKind.Privacy, slug, "Privacy", order: -1),
            "page.order", "negative order rejected");

        var page = Page.Create(pid, PageKind.Privacy, slug, "Privacy").Value;
        Check.True(page.State == PublicationState.Draft, "a page starts as a draft");
        Check.True(page.ShowInFooter, "a page shows in the footer by default");
        Check.True(!page.ShowInHeader, "a page stays out of the header unless asked");

        // A privacy notice with no text is not a privacy notice, so publishing one is refused.
        Check.Fails(page.Publish(), "page.blocks_required", "publishing an empty page rejected");

        var body = Markdown.Create("We keep no analytics.").Value;
        var first = RichTextBlock.Create(0, body).Value;

        Check.Fails(page.ReplaceBlocks(new ContentBlock[] { first, first }),
            "page.blocks_invalid", "duplicate block ids rejected");
        Check.Fails(page.ReplaceBlocks(new ContentBlock[] { RichTextBlock.Create(1, body).Value }),
            "page.blocks_invalid", "block orders that do not start at zero rejected");

        Check.Ok(page.ReplaceBlocks(new ContentBlock[] { first }), "one block accepted");
        Check.Ok(page.Publish(), "a page with content publishes");
        Check.Fails(page.Publish(), "page.already_published", "double publish rejected");
        Check.Ok(page.Unpublish(), "a published page unpublishes");
        Check.Fails(page.Unpublish(), "page.not_published", "double unpublish rejected");

        Check.Fails(page.Rename("Privacy", -3, true), "page.order", "negative order on rename rejected");
        Check.Ok(page.Rename("  Privacy notice  ", 2, false), "rename accepted");

        Check.Section("Pages / in another language");
        var enBlock = RichTextBlock.Create(0, Markdown.Create("We keep no analytics.").Value).Value;
        var kaBlock = RichTextBlock.Create(0, Markdown.Create("ანალიტიკას არ ვინახავთ.").Value).Value;
        Check.Ok(page.ReplaceBlocks(new[] { enBlock }), "the page has its own content");
        Check.Fails(PageTranslation.Create("fr", "Confidentialité", new[] { kaBlock }), "translation.language",
            "a language the platform does not write in is refused");
        Check.Fails(PageTranslation.Create("ka", "კონფიდენციალურობა", Array.Empty<ContentBlock>()), "page.blocks_required",
            "a translated page needs content, as the page itself does to publish");
        var ka = PageTranslation.Create("ka", "  კონფიდენციალურობა  ", new[] { kaBlock }).Value;
        Check.Ok(page.SetTranslation(ka), "a translation is attached");
        Check.True(page.InLanguage("ka") is { Title: "კონფიდენციალურობა", Language: "ka" } && page.InLanguage("ka").Blocks.Count == 1,
            "asking for it gives the translated title and the translated blocks");
        Check.True(page.InLanguage("en") is { Title: "Privacy notice", Language: null } && page.InLanguage(null).Blocks[0] == enBlock,
            "asking for a language it has not got gives the page's own text, marked as its own");
        Check.Ok(page.SetTranslation(PageTranslation.Create("ka", "სხვა სათაური", new[] { kaBlock }).Value),
            "translating again replaces rather than adds");
        Check.True(page.Translations.Count == 1 && page.InLanguage("KA").Title == "სხვა სათაური",
            "one version per language, and the code is read case-insensitively");
        Check.Ok(page.RemoveTranslation("ka"), "a translation can be removed");
        Check.Fails(page.RemoveTranslation("ka"), "translation.not_found", "but only once");
        Check.True(page.Title == "Privacy notice" && page.Order == 2 && !page.ShowInFooter,
            "rename trims the title and carries order and footer flag");

        Check.Section("Redirects");

        Check.Fails(Redirect.Create(pid, "  ", "/work", 301, clock), "redirect.from", "blank source rejected");
        Check.Fails(Redirect.Create(pid, "/old", "  ", 301, clock), "redirect.to", "blank destination rejected");
        Check.Fails(Redirect.Create(pid, "/old", "/new", 307, clock), "redirect.status", "307 rejected");
        Check.Fails(Redirect.Create(pid, "/same", "/same", 301, clock), "redirect.loop", "self-redirect rejected");

        // The loop check runs after normalisation, so the two spellings of one path are still
        // recognised as the same path. This is the case that would otherwise slip through.
        Check.Fails(Redirect.Create(pid, "/Same/", "/same", 301, clock),
            "redirect.loop", "self-redirect through different spellings rejected");

        var redirect = Redirect.Create(pid, "  Old/Work/  ", "/work", 301, clock).Value;
        Check.True(redirect.FromPath == "/old/work", "source is lower-cased, slash-prefixed, un-suffixed");
        Check.True(redirect.ToPath == "/work", "destination is normalised the same way");
        Check.True(redirect.HitCount == 0, "a new redirect has never been followed");

        // Normalisation is public precisely so a lookup can spell a path the way the write did.
        Check.True(Redirect.NormalisePath("Old/Work/") == "/old/work",
            "the public normaliser produces what Create stored");
        Check.True(Redirect.NormalisePath("   ") is null, "a blank path normalises to nothing, not to /");
        Check.True(Redirect.NormalisePath(new string('p', Redirect.MaxPath + 2)) is null,
            "an over-long path normalises to nothing, so no lookup can match it");
        Check.True(Redirect.NormalisePath("/") == "/", "the root path survives normalisation");

        Check.Ok(redirect.RecordHit(), "a hit is recorded");
        Check.Ok(redirect.RecordHit(), "a second hit is recorded");
        Check.True(redirect.HitCount == 2, "hits accumulate rather than replace");

        Check.Fails(redirect.Retarget("/old/work", 301), "redirect.loop", "retargeting onto itself rejected");
        Check.Fails(redirect.Retarget("/work", 418), "redirect.status", "a teapot is not a redirect");
        Check.Ok(redirect.Retarget("  /Work/Archive  ", 302), "retarget accepted");
        Check.True(redirect.ToPath == "/work/archive" && redirect.StatusCode == 302,
            "retarget normalises the destination and changes the status");
        Check.True(redirect.FromPath == "/old/work",
            "retargeting leaves the source alone - changing it would be a different redirect");

        Check.Section("Spec presets");

        Check.Fails(SpecPreset.Create(pid, " ", SpecPresetKind.Layout, "{}", clock), "preset.name", "blank name rejected");
        Check.Fails(
            SpecPreset.Create(pid, "Wide", SpecPresetKind.Layout, new string('{', SpecPreset.MaxSpecLength + 1), clock),
            "preset.spec", "over-long spec rejected");

        var preset = SpecPreset.Create(pid, "  Wide grid  ", SpecPresetKind.Layout, "{\"columns\":12}", clock).Value;
        Check.True(preset.Name == "Wide grid", "preset name is trimmed");
        Check.True(preset.Kind == SpecPresetKind.Layout, "preset kind is kept");

        Check.Ok(preset.Update("Wider grid", "{\"columns\":16}"), "preset update accepted");
        Check.True(preset.Kind == SpecPresetKind.Layout,
            "an update cannot change the kind - a layout payload nothing on the other side reads");
        Check.Fails(preset.Update("", "{}"), "preset.name", "blank name on update rejected");

        Check.Section("Media collections");

        var owner = UserId.New();
        var work = WorkItemId.New();

        Check.Fails(MediaCollection.Create(owner, " ", MediaCollectionKind.Gallery),
            "collection.name", "blank collection name rejected");

        // A board is the storyboard of one work item, so it names it. The other kinds do not,
        // and accepting one would make the field mean two different things.
        Check.Fails(MediaCollection.Create(owner, "Boards", MediaCollectionKind.Board),
            "collection.board_work_item", "a board without a work item rejected");
        Check.Fails(MediaCollection.Create(owner, "Loose", MediaCollectionKind.Loose, work),
            "collection.work_item_unexpected", "a non-board with a work item rejected");

        var board = MediaCollection.Create(owner, "  Act one  ", MediaCollectionKind.Board, work).Value;
        Check.True(board.Name == "Act one" && board.WorkItem == work, "board is named and bound to its work item");

        var a = new MediaCollectionItem(MediaId.New(), 0);
        var b = new MediaCollectionItem(MediaId.New(), 1);

        Check.Fails(board.ReplaceItems(new[] { a, a }), "collection.items_duplicate", "the same image twice rejected");
        Check.Fails(board.ReplaceItems(new[] { a, new MediaCollectionItem(b.Media, 2) }),
            "collection.items_order", "a gap in the order rejected");

        Check.Ok(board.ReplaceItems(new[] { a, b }), "two ordered images accepted");
        Check.True(board.Items.Count == 2, "both images are kept");

        Check.Ok(board.ReplaceItems(Array.Empty<MediaCollectionItem>()), "a board can be emptied");
        Check.True(board.Items.Count == 0, "emptying removes the images from the folder");

        Check.Fails(board.Rename(""), "collection.name", "blank rename rejected");

        Check.Section("Translations");

        Check.Fails(Translation.Create("fr", "Titre", "Resume"),
            "translation.language", "an unsupported language is refused");
        Check.Fails(Translation.Create("ka", " ", "შეჯამება"),
            "translation.title", "a blank translated title is refused");
        Check.Fails(Translation.Create("ka", "სათაური", " "),
            "translation.summary", "and a blank translated summary");
        Check.Fails(
            Translation.Create("ka", new string('ა', Translation.MaxTitleLength + 1), "შეჯამება"),
            "translation.title", "an over-long translated title is refused");

        var georgian = Translation.Create("  KA  ", "  სუბტიტრების თარჯიმანი  ", "  ქართული სუბტიტრები იშვიათია.  ").Value;
        Check.True(georgian.Language == "ka", "the language code is normalised to lower case");
        Check.True(georgian.Title == "სუბტიტრების თარჯიმანი", "and the text is trimmed");

        var translated = WorkItem.Create(
            PortfolioId.New(), "Subtitle translator", "Georgian subtitles are rare.",
            Slug.Create("subtitle-translator").Value,
            DateRange.Create(new DateOnly(2025, 1, 1), null).Value,
            new[] { DisciplineId.New() }).Value;

        // Empty is the normal case: SPEC 19 makes the Georgian version optional per item.
        Check.True(translated.Translations.Count == 0, "an item starts with no translations");

        var (title, summary, language) = translated.InLanguage("ka");
        Check.True(title == "Subtitle translator" && language == "en",
            "asking for a language it does not have falls back to the primary");

        Check.Ok(translated.SetTranslation(georgian), "a Georgian version is added");
        Check.True(translated.Translations.Count == 1, "and stored");

        var localized = translated.InLanguage("ka");
        Check.True(localized.Title == "სუბტიტრების თარჯიმანი" && localized.Language == "ka",
            "asking for it returns it");

        // The pair is returned together so a half-translated item never shows a Georgian title
        // above an English summary.
        Check.True(localized.Summary == "ქართული სუბტიტრები იშვიათია.",
            "and the summary comes from the same language as the title");

        var better = Translation.Create("ka", "სუბტიტრების მთარგმნელი", "უკეთესი შეჯამება.").Value;
        Check.Ok(translated.SetTranslation(better), "translating again is allowed");
        Check.True(translated.Translations.Count == 1,
            "and replaces rather than appends, so the worse version cannot linger");
        Check.True(translated.InLanguage("ka").Title == "სუბტიტრების მთარგმნელი", "the newer one wins");

        Check.Fails(translated.SetTranslation(Translation.Create("en", "Other", "Other").Value),
            "translation.primary",
            "English cannot be a translation - it is written on the item itself");

        // The same rule from the other side. Every line above holds for an English item, which is
        // what this platform used to assume every item was: the primary language was the literal
        // "en" in three places, so a Georgian case study was told its own language was a
        // translation of itself, and refused the English one it actually needed.
        var inGeorgian = WorkItem.Create(
            PortfolioId.New(), "სუბტიტრების მთარგმნელი", "ქართული სუბტიტრები იშვიათია.",
            Slug.Create("qartuli").Value,
            DateRange.Create(new DateOnly(2025, 1, 1), null).Value,
            new[] { DisciplineId.New() }, "ka").Value;

        Check.True(inGeorgian.PrimaryLanguage == "ka", "an item can be written in Georgian");

        Check.Fails(inGeorgian.SetTranslation(Translation.Create("ka", "სხვა", "სხვა").Value),
            "translation.primary",
            "and then Georgian is the language it will not accept a translation into");

        Check.Ok(inGeorgian.SetTranslation(Translation.Create("en", "Subtitle translator",
                "Georgian subtitles are rare.").Value),
            "while English becomes an ordinary translation of it");

        Check.True(inGeorgian.InLanguage("de").Language == "ka",
            "the fallback names the language the item is really in, not the one it used to assume");

        // An unsupported code is not an error here: WorkItem.Create takes whatever the portfolio
        // holds, and a portfolio cannot hold an unsupported one. Falling back beats throwing on a
        // value the caller could not have chosen.
        var odd = WorkItem.Create(
            PortfolioId.New(), "Anything", "Anything at all.", Slug.Create("anything").Value,
            DateRange.Create(new DateOnly(2025, 1, 1), null).Value,
            new[] { DisciplineId.New() }, "klingon").Value;

        Check.True(odd.PrimaryLanguage == "en",
            $"a language nothing supports falls back to the default (got {odd.PrimaryLanguage})");

        Check.Fails(translated.RemoveTranslation("de"),
            "translation.not_found", "removing a language that is not there is refused");
        Check.Ok(translated.RemoveTranslation("KA"), "removing one is allowed, case-insensitively");
        Check.True(translated.Translations.Count == 0, "and it is gone");
        Check.True(translated.InLanguage("ka").Language == "en", "so the item falls back again");
    }
}
