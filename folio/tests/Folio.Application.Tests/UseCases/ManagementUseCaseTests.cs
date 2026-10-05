using Folio.Application.Contracts;
using Folio.Application.Media;
using Folio.Application.Site;
using Folio.Application.Work;
using Folio.Domain.Common;
using Folio.Domain.Site;
using Folio.Domain.Work.Facets;
using Folio.TestKit;

namespace Folio.Application.Tests;

/// <summary>
/// The management layer through its handlers: ownership, the shapes the API accepts, and the
/// two behaviours that only exist at this level - settings created on first write, and a
/// redirect resolution that counts.
/// </summary>
public static class ManagementUseCaseTests
{
    public static async Task Run(TestWorld w, Guid owner, Guid portfolio, string portfolioSlug)
    {
        var ct = CancellationToken.None;
        var stranger = Guid.NewGuid();

        Check.Section("Site settings / use cases");

        var get = new GetSiteSettingsHandler(w.Settings, w.Portfolios);
        var save = new UpdateSiteSettingsHandler(w.Settings, w.Portfolios, w.Uow);

        // No row yet, and the answer is the defaults rather than a 404: asking what the site is
        // called before anyone has said should give the honest answer.
        var before = await get.Handle(new GetSiteSettingsQuery(owner, portfolio), ct);
        Check.True(before.IsSuccess, "settings are readable before anything has been saved");
        Check.True(before.Value.IndexingEnabled && before.Value.Robots == nameof(RobotsPolicy.Allow),
            "the default answer is indexable and Allow");
        Check.True(w.Settings.Items.Count == 0, "reading did not create a row");

        Check.Fails(await get.Handle(new GetSiteSettingsQuery(stranger, portfolio), ct),
            "portfolio.forbidden", "a stranger cannot read another portfolio's settings");

        Check.Fails(
            await save.Handle(new UpdateSiteSettingsCommand(
                owner, portfolio, "Folio", null, null, null, null, "Sideways", true, null, "UTC"), ct),
            "site.robots", "an unknown robots policy is refused, not silently defaulted");

        Check.Fails(
            await save.Handle(new UpdateSiteSettingsCommand(
                owner, portfolio, "  ", null, null, null, null, "Allow", true, null, "UTC"), ct),
            "site.name", "a blank site name is refused at the use case too");
        Check.True(w.Settings.Items.Count == 0, "a refused save left no half-written row behind");

        Check.Ok(await save.Handle(new UpdateSiteSettingsCommand(
                owner, portfolio, "Onise Tsotskhalashvili", "Backend, games, film", "Portfolio of Onise",
                null, null, "Allow", false, "folio.ge", "Asia/Tbilisi"), ct),
            "first save creates the row");
        Check.True(w.Settings.Items.Count == 1, "exactly one settings row exists per portfolio");

        var after = (await get.Handle(new GetSiteSettingsQuery(owner, portfolio), ct)).Value;
        Check.True(after.SiteName == "Onise Tsotskhalashvili" && after.TimeZone == "Asia/Tbilisi",
            "what was saved is what is read back");
        Check.True(!after.IndexingEnabled, "the indexing kill switch survives the round trip");

        Check.Ok(await save.Handle(new UpdateSiteSettingsCommand(
                owner, portfolio, "Folio", null, null, null, null, "Deny", true, null, "UTC"), ct),
            "a second save updates rather than duplicates");
        Check.True(w.Settings.Items.Count == 1, "the second save did not add a row");

        Check.Fails(
            await save.Handle(new UpdateSiteSettingsCommand(
                stranger, portfolio, "Hijack", null, null, null, null, "Allow", true, null, "UTC"), ct),
            "portfolio.forbidden", "a stranger cannot write another portfolio's settings");

        Check.Section("Pages / use cases");

        var createPage = new CreatePageHandler(w.Pages, w.Portfolios, w.Uow);
        var updatePage = new UpdatePageHandler(w.Pages, w.Portfolios, w.SiteRedirects, w.Uow, w.Clock);
        var blocks = new ReplacePageBlocksHandler(w.Pages, w.Portfolios, w.Uow);
        var publish = new PublishPageHandler(w.Pages, w.Portfolios, w.Uow);
        var unpublish = new UnpublishPageHandler(w.Pages, w.Portfolios, w.Uow);
        var deletePage = new DeletePageHandler(w.Pages, w.Portfolios, w.Uow);
        var listPages = new ListPagesHandler(w.Pages, w.Portfolios);
        var getPage = new GetPageHandler(w.Pages, w.Portfolios, w.Media);

        Check.Fails(
            await createPage.Handle(new CreatePageCommand(owner, portfolio, "Manifesto", "x", "X", true, 0), ct),
            "page.kind", "an unknown page kind is refused");

        var privacy = await createPage.Handle(
            new CreatePageCommand(owner, portfolio, "Privacy", "privacy", "Privacy", true, 0), ct);
        Check.True(privacy.IsSuccess, "a page is created");

        Check.Fails(
            await createPage.Handle(new CreatePageCommand(owner, portfolio, "Uses", "privacy", "Uses", true, 1), ct),
            "page.slug_taken", "a second page cannot take the same slug");

        Check.Fails(
            await createPage.Handle(new CreatePageCommand(stranger, portfolio, "Now", "now", "Now", true, 2), ct),
            "portfolio.forbidden", "a stranger cannot add a page to another portfolio");

        // A draft is invisible to a visitor, so the public query answers not-found rather than
        // admitting the page exists and is merely unfinished.
        Check.Fails(await getPage.Handle(new GetPageQuery(portfolioSlug, "privacy"), ct),
            "page.not_found", "a draft page does not exist to a visitor");

        var published = await listPages.Handle(new ListPagesQuery(portfolioSlug), ct);
        Check.True(published.IsSuccess && published.Value.Count == 0, "the public list shows no drafts");

        Check.Fails(await publish.Handle(new PublishPageCommand(owner, privacy.Value), ct),
            "page.blocks_required", "an empty page cannot be published");

        var text = new BlockDto("RichText", "We keep no analytics.");

        Check.Ok(await blocks.Handle(new ReplacePageBlocksCommand(owner, privacy.Value, new[] { text }), ct),
            "blocks are accepted");
        Check.Ok(await publish.Handle(new PublishPageCommand(owner, privacy.Value), ct),
            "a page with content publishes");

        var visible = await getPage.Handle(new GetPageQuery(portfolioSlug, "privacy"), ct);
        Check.True(visible.IsSuccess && visible.Value.Blocks.Count == 1,
            "a published page is readable by a visitor, with its content");

        // SPEC 19: the page in Georgian, title and blocks together.
        var translatePage = new SetPageTranslationHandler(w.Pages, w.Portfolios, w.Uow);
        var georgian = new[] { new BlockDto("RichText", "ანალიტიკას არ ვინახავთ.") };
        Check.Fails(await translatePage.Handle(new SetPageTranslationCommand(owner, privacy.Value, "en", "Privacy", georgian), ct),
            "translation.primary", "the portfolio's own language is not a translation of a page either");
        Check.Ok(await translatePage.Handle(new SetPageTranslationCommand(owner, privacy.Value, "ka", "კონფიდენციალურობა", georgian), ct),
            "a Georgian version of the page is attached");
        var inGeorgian = await getPage.Handle(new GetPageQuery(portfolioSlug, "privacy", "ka"), ct);
        Check.True(inGeorgian.IsSuccess && inGeorgian.Value.Title == "კონფიდენციალურობა"
                   && inGeorgian.Value.Language == "ka" && inGeorgian.Value.Blocks[0].Markdown == "ანალიტიკას არ ვინახავთ.",
            "asked for in Georgian, the page answers with the translated title and blocks");
        Check.True(visible.Value.Language == "en" && (await getPage.Handle(new GetPageQuery(portfolioSlug, "privacy", "fr"), ct)).Value.Language == "en",
            "unasked, or asked for a language it has not got, the page is in the portfolio's own");
        Check.True((await listPages.Handle(new ListPagesQuery(portfolioSlug, "ka"), ct)).Value.Single().Title == "კონფიდენციალურობა",
            "the page list answers in the same language");
        Check.Fails(await translatePage.Handle(new SetPageTranslationCommand(stranger, privacy.Value, "ka", "x", georgian), ct),
            "portfolio.forbidden", "a stranger cannot translate another owner's page");
        Check.Ok(await new RemovePageTranslationHandler(w.Pages, w.Portfolios, w.Uow)
            .Handle(new RemovePageTranslationCommand(owner, privacy.Value, "ka"), ct), "the translation can be removed");

        Check.Fails(await blocks.Handle(new ReplacePageBlocksCommand(stranger, privacy.Value, new[] { text }), ct),
            "portfolio.forbidden", "a stranger cannot rewrite another owner's page");

        Check.Ok(await updatePage.Handle(new UpdatePageCommand(
                owner, privacy.Value, "Privacy notice", "privacy-notice", 1, false, "Privacy", null,
                ShowInHeader: true), ct),
            "a page can be renamed and re-slugged");
        var renamed = await w.Pages.GetById(new PageId(privacy.Value), ct);
        Check.True(renamed is { ShowInHeader: true, ShowInFooter: false },
            "the header and footer flags are independent and both round-trip through the update");
        Check.Fails(await getPage.Handle(new GetPageQuery(portfolioSlug, "privacy"), ct),
            "page.not_found", "the old slug stops resolving as a page once it is changed");
        var kept = w.SiteRedirects.Items.Values.SingleOrDefault(r => r.FromPath == "/privacy");
        Check.True(kept is { ToPath: "/privacy-notice", StatusCode: 301 },
            "renaming a published page leaves a 301 from its old address to its new one");
        if (kept is not null) w.SiteRedirects.Remove(kept);

        Check.Ok(await unpublish.Handle(new UnpublishPageCommand(owner, privacy.Value), ct), "a page unpublishes");
        Check.Fails(await deletePage.Handle(new DeletePageCommand(stranger, privacy.Value), ct),
            "portfolio.forbidden", "a stranger cannot delete another owner's page");
        Check.Ok(await deletePage.Handle(new DeletePageCommand(owner, privacy.Value), ct), "the owner deletes it");
        Check.True(w.Pages.Items.Count == 0, "the page is gone");

        Check.Section("Redirects / use cases");

        var createRedirect = new CreateRedirectHandler(w.SiteRedirects, w.Portfolios, w.Uow, w.Clock);
        var updateRedirect = new UpdateRedirectHandler(w.SiteRedirects, w.Portfolios, w.Uow);
        var deleteRedirect = new DeleteRedirectHandler(w.SiteRedirects, w.Portfolios, w.Uow);
        var listRedirects = new ListRedirectsHandler(w.SiteRedirects, w.Portfolios);
        var resolve = new ResolveRedirectHandler(w.SiteRedirects, w.Portfolios, w.Uow);

        Check.Fails(
            await createRedirect.Handle(new CreateRedirectCommand(owner, portfolio, "/a", "/a", 301), ct),
            "redirect.loop", "a self-redirect is refused at the use case");

        var moved = await createRedirect.Handle(
            new CreateRedirectCommand(owner, portfolio, "/Old-Work/", "/work", 301), ct);
        Check.True(moved.IsSuccess, "a redirect is created");

        Check.Fails(
            await createRedirect.Handle(new CreateRedirectCommand(stranger, portfolio, "/b", "/c", 301), ct),
            "portfolio.forbidden", "a stranger cannot add a redirect");

        // The whole point of the resolve route: it answers where to go, and counts while doing it.
        var hit = await resolve.Handle(new ResolveRedirectQuery(portfolioSlug, "old-work"), ct);
        Check.True(hit.IsSuccess, "a path resolves even when the visitor spelled it differently");
        Check.True(hit.Value.ToPath == "/work", "it answers with the destination");
        Check.True(hit.Value.HitCount == 1, "resolving counted the hit");

        var again = await resolve.Handle(new ResolveRedirectQuery(portfolioSlug, "/OLD-WORK/"), ct);
        Check.True(again.Value.HitCount == 2, "a second visit counts again");

        Check.Fails(await resolve.Handle(new ResolveRedirectQuery(portfolioSlug, "/never-existed"), ct),
            "redirect.not_found", "an unmapped path resolves to nothing");
        Check.Fails(await resolve.Handle(new ResolveRedirectQuery("no-such-portfolio", "/old-work"), ct),
            "portfolio.not_found", "an unknown portfolio resolves to nothing");
        Check.Fails(await resolve.Handle(new ResolveRedirectQuery(portfolioSlug, "   "), ct),
            "redirect.not_found", "a blank path is not treated as the root");

        var listed = await listRedirects.Handle(new ListRedirectsQuery(owner, portfolio), ct);
        // Other redirects are there by now - renaming a throughline or a published page writes
        // one - so the check finds this one rather than counting the table.
        Check.True(listed.IsSuccess && listed.Value.SingleOrDefault(r => r.Id == moved.Value) is { HitCount: 2 },
            "the owner's list shows the redirect and what it has counted");

        Check.Fails(await updateRedirect.Handle(new UpdateRedirectCommand(owner, moved.Value, "/work", 307), ct),
            "redirect.status", "307 is refused on update");
        Check.Ok(await updateRedirect.Handle(new UpdateRedirectCommand(owner, moved.Value, "/archive", 302), ct),
            "a redirect is retargeted");
        Check.Fails(await deleteRedirect.Handle(new DeleteRedirectCommand(stranger, moved.Value), ct),
            "portfolio.forbidden", "a stranger cannot delete a redirect");
        Check.Ok(await deleteRedirect.Handle(new DeleteRedirectCommand(owner, moved.Value), ct),
            "the owner deletes it");
        Check.True(!w.SiteRedirects.Items.ContainsKey(new RedirectId(moved.Value)), "the redirect is gone");

        Check.Section("Spec presets / use cases");

        var createPreset = new CreateSpecPresetHandler(w.Presets, w.Portfolios, w.Uow, w.Clock);
        var updatePreset = new UpdateSpecPresetHandler(w.Presets, w.Portfolios, w.Uow);
        var deletePreset = new DeleteSpecPresetHandler(w.Presets, w.Portfolios, w.Uow);
        var listPresets = new ListSpecPresetsHandler(w.Presets, w.Portfolios);

        Check.Fails(
            await createPreset.Handle(new CreateSpecPresetCommand(owner, portfolio, "Wide", "Sideways", "{}"), ct),
            "preset.kind", "an unknown preset kind is refused");

        var wide = await createPreset.Handle(
            new CreateSpecPresetCommand(owner, portfolio, "Wide grid", "Layout", "{\"columns\":12}"), ct);
        Check.True(wide.IsSuccess, "a preset is created");

        Check.Fails(
            await createPreset.Handle(new CreateSpecPresetCommand(stranger, portfolio, "X", "Layout", "{}"), ct),
            "portfolio.forbidden", "a stranger cannot add a preset");

        Check.Ok(await updatePreset.Handle(
                new UpdateSpecPresetCommand(owner, wide.Value, "Wider grid", "{\"columns\":16}"), ct),
            "a preset is updated");

        var presets = await listPresets.Handle(new ListSpecPresetsQuery(owner, portfolio), ct);
        Check.True(presets.IsSuccess && presets.Value.Count == 1 && presets.Value[0].Kind == "Layout",
            "the update did not change the kind");

        Check.Fails(await deletePreset.Handle(new DeleteSpecPresetCommand(stranger, wide.Value), ct),
            "portfolio.forbidden", "a stranger cannot delete a preset");
        Check.Ok(await deletePreset.Handle(new DeleteSpecPresetCommand(owner, wide.Value), ct),
            "the owner deletes it");

        Check.Section("Media collections / use cases");

        var createCollection = new CreateMediaCollectionHandler(w.Collections, w.Users, w.Uow);
        var rename = new RenameMediaCollectionHandler(w.Collections, w.Users, w.Uow);
        var items = new ReplaceCollectionItemsHandler(w.Collections, w.Users, w.Uow);
        var deleteCollection = new DeleteMediaCollectionHandler(w.Collections, w.Users, w.Uow);
        var listCollections = new ListMediaCollectionsHandler(w.Collections, w.Users);

        Check.Fails(
            await createCollection.Handle(new CreateMediaCollectionCommand(owner, "X", "Scrapbook", null), ct),
            "collection.kind", "an unknown collection kind is refused");
        Check.Fails(
            await createCollection.Handle(new CreateMediaCollectionCommand(owner, "Boards", "Board", null), ct),
            "collection.board_work_item", "a board without a work item is refused");

        var gallery = await createCollection.Handle(
            new CreateMediaCollectionCommand(owner, "Panels", "Gallery", null), ct);
        Check.True(gallery.IsSuccess, "a gallery is created");

        var first = Guid.NewGuid();
        var second = Guid.NewGuid();

        Check.Ok(await items.Handle(new ReplaceCollectionItemsCommand(owner, gallery.Value, new[] { first, second }), ct),
            "images are filed in order");

        var mine = await listCollections.Handle(new ListMediaCollectionsQuery(owner), ct);
        Check.True(mine.IsSuccess && mine.Value.Count == 1 && mine.Value[0].MediaIds.Count == 2,
            "the owner sees their collection and what is in it");
        Check.True(mine.Value[0].MediaIds[0] == first,
            "order comes from position, so the list reads back the way it was sent");

        // Not-found rather than forbidden for someone else's: confirming an id exists is a leak.
        Check.Fails(await rename.Handle(new RenameMediaCollectionCommand(stranger, gallery.Value, "Mine now"), ct),
            "user.forbidden", "a stranger cannot rename another owner's collection");

        Check.Fails(await items.Handle(
                new ReplaceCollectionItemsCommand(owner, gallery.Value, new[] { first, first }), ct),
            "collection.items_duplicate", "the same image cannot be filed twice");

        Check.Ok(await deleteCollection.Handle(new DeleteMediaCollectionCommand(owner, gallery.Value), ct),
            "the owner deletes the folder");
        Check.True(w.Collections.Items.Count == 0, "the folder is gone");

        Check.Section("Cursor paging / stable while the list changes underneath");

        var pagingPortfolio = Some.Portfolio().At("paging-probe").Published(w.Clock).Build();
        w.Portfolios.Items[pagingPortfolio.Id] = pagingPortfolio;

        // Five items, each published a minute apart so the order is unambiguous.
        for (var i = 0; i < 5; i++)
        {
            w.Clock.Advance(TimeSpan.FromMinutes(1));

            var item = Some.WorkItem().In(pagingPortfolio.Id)
                .Titled($"Paged {i}").At($"paged-{i}").Published(w.Clock).Build();

            w.Work.Items[item.Id] = item;
        }

        var byCursor = new ListPublishedWorkByCursorHandler(w.Portfolios, w.Work);

        var firstPage = await byCursor.Handle(
            new ListPublishedWorkByCursorQuery("paging-probe", null, null, null, null, 2), ct);

        Check.True(firstPage.IsSuccess && firstPage.Value.Items.Count == 2, "the firstPage page holds two items");
        Check.True(firstPage.Value.NextCursor is not null, "and names where it ended");

        // The failure offset paging has and this does not: something is published between the
        // two reads. With page=2 the reader would see an item they already saw.
        w.Clock.Advance(TimeSpan.FromMinutes(1));
        var interloper = Some.WorkItem().In(pagingPortfolio.Id)
            .Titled("Published mid-read").At("paged-interloper").Published(w.Clock).Build();
        w.Work.Items[interloper.Id] = interloper;

        var secondPage = await byCursor.Handle(
            new ListPublishedWorkByCursorQuery(
                "paging-probe", null, null, null, firstPage.Value.NextCursor, 2), ct);

        Check.True(secondPage.IsSuccess, "the secondPage page is returned");

        var seenSlugs = firstPage.Value.Items.Concat(secondPage.Value.Items).Select(i => i.Slug).ToList();
        Check.True(seenSlugs.Distinct().Count() == seenSlugs.Count,
            $"no item appears twice across the two pagesWalked, even though one was published between "
            + $"them ({string.Join(", ", seenSlugs)})");

        Check.True(!secondPage.Value.Items.Any(i => i.Slug == "paged-interloper"),
            "and the newly published item does not appear on a page the reader is already past");

        // Walking to the end must terminate, and the last page says so by returning no walkCursor.
        var walkCursor = firstPage.Value.NextCursor;
        var pagesWalked = 1;

        while (walkCursor is not null && pagesWalked < 20)
        {
            var next = await byCursor.Handle(
                new ListPublishedWorkByCursorQuery("paging-probe", null, null, null, walkCursor, 2), ct);

            walkCursor = next.Value.NextCursor;
            pagesWalked++;
        }

        Check.True(walkCursor is null, "walking the list terminates, with a null walkCursor on the last page");

        // A stale bookmark is not an error. Starting over is the honest answer.
        var staleBookmark = await byCursor.Handle(
            new ListPublishedWorkByCursorQuery("paging-probe", null, null, null, "not-a-walkCursor", 2), ct);

        Check.True(staleBookmark.IsSuccess && staleBookmark.Value.Items.Count == 2,
            "an unreadable walkCursor starts from the beginning rather than failing");

        Check.Section("Related work / a different discipline is rewarded, not penalised");

        // The scenario the rule exists for: a backend case study whose most similar neighbours
        // are all backend. An ordinary algorithm returns three more backend projects.
        var backend = DisciplineId.New();
        var games = DisciplineId.New();
        var sharedTag = TagId.New();

        // Its own portfolio. The world is shared across suites, and a candidate set contaminated
        // by another test's leftovers would make this assert something other than what it says.
        var relatedPortfolio = Some.Portfolio().At("related-probe").Published(w.Clock).Build();
        w.Portfolios.Items[relatedPortfolio.Id] = relatedPortfolio;

        var source = Some.WorkItem().In(relatedPortfolio.Id).Titled("Subtitle translator")
            .At("related-source").Under(backend).Published(w.Clock).Build();

        var sameOne = Some.WorkItem().In(relatedPortfolio.Id).Titled("Another API")
            .At("related-backend-1").Under(backend).Published(w.Clock).Build();

        var sameTwo = Some.WorkItem().In(relatedPortfolio.Id).Titled("A third API")
            .At("related-backend-2").Under(backend).Published(w.Clock).Build();

        var other = Some.WorkItem().In(relatedPortfolio.Id).Titled("Ability Forge")
            .At("related-game").Under(games).Published(w.Clock).Build();

        // The same-discipline items must genuinely OUTSCORE the cross-discipline one, or the
        // scoring alone would pick the game and the constraint would never be exercised. Two
        // shared technologies is 6 points plus a tag is 7, against the cross-discipline bonus
        // of 4 - so only the constraint can save the game from being left out.
        var csharp = TechnologyId.New();
        var postgres = TechnologyId.New();

        foreach (var item in new[] { source, sameOne, sameTwo })
        {
            item.ReplaceTags([sharedTag]);
            item.SetFacet(CodeFacet.Create([csharp, postgres]).Value);
        }

        foreach (var item in new[] { source, sameOne, sameTwo, other })
            w.Work.Items[item.Id] = item;

        var related = new RelatedWorkHandler(w.Portfolios, w.Work);
        var results = await related.Handle(
            new RelatedWorkQuery("related-probe", "related-source", 2), ct);

        Check.True(results.IsSuccess, "related work is returned");
        Check.True(results.Value.Count == 2, $"honouring the requested limit (got {results.Value.Count})");

        // The constraint, which is the whole task: published work exists in another discipline,
        // so at least one result is from one - however well the same-discipline items scored.
        // Asserted after establishing that the others score higher: without the constraint this
        // list would be two backend projects.
        Check.True(results.Value.Any(r => r.IsCrossDiscipline),
            "at least one result comes from another discipline, even though two same-discipline "
            + "items score higher - the rule is a constraint, not a preference");
        Check.True(results.Value.Any(r => r.Slug == "related-game"),
            "and it is the game, which is the item that makes the portfolio's argument");

        // The reason travels with the result: "not a grid of everything - two, explained by why
        // they are here."
        Check.True(results.Value.All(r => !string.IsNullOrWhiteSpace(r.Reason)),
            "each result says why it is there");
        Check.True(results.Value.First(r => r.IsCrossDiscipline).Reason.Contains("different discipline",
                StringComparison.Ordinal),
            "and the cross-discipline one says so explicitly");

        Check.True(results.Value.All(r => r.Slug != "related-source"),
            "the source is never among its own related work");

        // With nothing else in another discipline, the constraint has nothing to enforce and the
        // ordinary scoring stands rather than the query failing.
        var onlySame = await related.Handle(new RelatedWorkQuery("related-probe", "related-game", 5), ct);
        Check.True(onlySame.IsSuccess, "an item whose neighbours are all elsewhere still answers");

        Check.Fails(await related.Handle(new RelatedWorkQuery("related-probe", "no-such-item", 3), ct),
            "work.not_found", "an unknown item answers not-found");

        Check.Section("Pipeline behaviors");

        // The chain is Logging -> Validating -> Transactional -> handler, applied to every
        // command by registration rather than by declaration, so a new use case cannot forget it.

        var transactions = w.Uow.TransactionsOpened;
        var settingsHandler = new UpdateSiteSettingsHandler(w.Settings, w.Portfolios, w.Uow);

        // The validating behavior refuses an all-zero identifier before the handler runs. Without
        // it every handler answers "not found", which sends whoever is debugging it looking for a
        // deleted row that never existed.
        var validating = new Folio.Application.Behaviors.ValidatingCommandHandler<UpdateSiteSettingsCommand, bool>(
            new Folio.Application.Behaviors.TransactionalCommandHandler<UpdateSiteSettingsCommand, bool>(
                settingsHandler, w.Uow));

        Check.Fails(
            await validating.Handle(new UpdateSiteSettingsCommand(
                Guid.Empty, portfolio, "Folio", null, null, null, null, "Allow", true, null, "UTC"), ct),
            "validation.empty_id", "an empty identifier is refused as a malformed message");

        Check.True(w.Uow.TransactionsOpened == transactions,
            "and no transaction was opened for it - a malformed command never reaches the database");

        // The rule it must NOT break: a blank site name still fails as the domain's own error,
        // not as a generic validation code. Duplicating domain invariants in a decorator is how
        // the domain's error messages stop being the ones anybody sees.
        Check.Fails(
            await validating.Handle(new UpdateSiteSettingsCommand(
                owner, portfolio, "  ", null, null, null, null, "Allow", true, null, "UTC"), ct),
            "site.name", "a domain invariant still fails with the domain's own code");

        var opened = w.Uow.TransactionsOpened;
        Check.Ok(await validating.Handle(new UpdateSiteSettingsCommand(
                owner, portfolio, "Folio", null, null, null, null, "Allow", true, null, "UTC"), ct),
            "a well-formed command succeeds");

        Check.True(w.Uow.TransactionsOpened == opened + 1,
            "and ran inside exactly one transaction");
        Check.True(w.Uow.Committed > 0, "which was committed");

        // Joining rather than nesting: a nested transaction that commits while the outer one
        // later rolls back is the worst of both.
        await w.Uow.BeginTransaction(ct);
        var joined = w.Uow.TransactionsOpened;

        await validating.Handle(new UpdateSiteSettingsCommand(
            owner, portfolio, "Folio", null, null, null, null, "Allow", true, null, "UTC"), ct);

        Check.True(w.Uow.TransactionsOpened == joined,
            "a command inside an existing transaction joins it rather than opening a second");

        await w.Uow.CommitTransaction(ct);
    }
}
