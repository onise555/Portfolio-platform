using Folio.Application.Contracts;
using Folio.Application.Cv;
using Folio.Application.Portfolios;
using Folio.Application.Presentation;
using Folio.Application.Search;
using Folio.Application.Seo;
using Folio.Application.Work;
using Folio.Domain.Common;
using Folio.Domain.Taxonomy;
using Folio.Domain.Work;
using Folio.Domain.Work.Facets;
using Folio.TestKit;

namespace Folio.Application.Tests;

/// <summary>Themes, composition, and everything a visitor or an agent reads.</summary>
public static class PresentationUseCaseTests
{
    internal static ThemePayload Payload(string text = "#1A1A1A") => new(
        new PaletteDto("#FFFFFF", "#FFFFFF", text, "#949494", "#949494", "#E2E2E2"),
        null,
        new FontDto("Space Grotesk", "Sans"),
        new FontDto("Inter", "Sans"),
        new[] { 13, 16, 20, 25, 31, 39 },
        new[] { 4, 8, 16, 24, 40, 64 },
        new[] { 0, 6, 12, 24 },
        new MotionTokensDto(150, 300, 500, "Standard", "Standard"));

    public static async Task Run(TestWorld w, Guid owner, Guid portfolioId, Guid workItemId)
    {
        Check.Section("Themes");

        var create = new CreateThemeHandler(w.Portfolios, w.Themes, w.Uow);
        Check.Fails(await create.Handle(new CreateThemeCommand(Guid.NewGuid(), portfolioId, "Noir", Payload()), default),
            "portfolio.forbidden", "a stranger cannot add a theme");

        // #AAAAAA on white is 2.32:1 — the palette is rejected before it can ship.
        Check.Fails(await create.Handle(
                new CreateThemeCommand(owner, portfolioId, "Faint", Payload("#AAAAAA")), default),
            "palette.text_contrast", "a low-contrast palette is refused at the API boundary");

        var theme = await create.Handle(new CreateThemeCommand(owner, portfolioId, "Noir", Payload()), default);
        Check.Ok(theme, "theme created");

        var readTheme = new GetThemeHandler(w.Themes, w.Portfolios);
        var fetched = await readTheme.Handle(new GetThemeQuery(owner, theme.Value), default);
        Check.True(fetched.Value.TypeScale.Count == 6 && fetched.Value.Motion.MediumMs == 300,
            "theme tokens round-trip");

        // Two faults met here, pointing opposite ways. The query took no actor, so any signed-in
        // account could read any theme; and the route required a login, while the tokens are what
        // a visitor needs to draw a published page. One rule closes both, and both halves of it
        // are worth proving.

        // A draft's theme, and a stranger who is signed in and still told nothing.
        var draft = await new CreatePortfolioHandler(w.Portfolios, w.Uow).Handle(
            new CreatePortfolioCommand(owner, "unlit", "Unlit", "Designer", "unlit@example.com"), default);
        var hidden = await create.Handle(new CreateThemeCommand(owner, draft.Value, "Hidden", Payload()), default);

        Check.Fails(await readTheme.Handle(new GetThemeQuery(Guid.NewGuid(), hidden.Value), default),
            "theme.not_found", "a draft's theme is not readable by a signed-in stranger");
        Check.Fails(await readTheme.Handle(new GetThemeQuery(null, hidden.Value), default),
            "theme.not_found", "nor by nobody at all");
        Check.Ok(await readTheme.Handle(new GetThemeQuery(owner, hidden.Value), default),
            "while its owner reads it");

        // Published, and now the tokens are as public as the page they draw.
        Check.Ok(await new PublishPortfolioHandler(w.Portfolios, w.Uow, w.Versions, w.Preconditions, w.Clock)
                .Handle(new PublishPortfolioCommand(owner, draft.Value), default),
            "the portfolio is published");
        Check.Ok(await readTheme.Handle(new GetThemeQuery(null, hidden.Value), default),
            "and an anonymous visitor can now read the theme, which is the point of having one");

        var themes = await new ListThemesHandler(w.Portfolios, w.Themes)
            .Handle(new ListThemesQuery(owner, portfolioId), default);
        Check.True(themes.Value.Count == 1, "themes are listed per portfolio");

        var update = new UpdateThemeHandler(w.Portfolios, w.Themes, w.Uow, w.Clock);
        Check.Ok(await update.Handle(new UpdateThemeCommand(owner, theme.Value, "Noir v2", Payload()), default),
            "theme updated");
        Check.True(fetched.Value.DefaultScheme == "Light" && fetched.Value.PrimaryFill == "Ink",
            "a theme sent without a scheme or a button opens light with the ink button");

        // The palette a reader first sees and the button, by name, and refused by name.
        var night = new PaletteDto("#0B0B0C", "#141516", "#F2F2EE", "#B4B8AE", "#C6F432", "#2C2E30");
        Check.Fails(await update.Handle(new UpdateThemeCommand(owner, theme.Value, "Noir v2",
                Payload() with { DefaultScheme = "Dusk" }), default),
            "theme.scheme", "a scheme that is not Light, Dark or System is refused by name");
        Check.Fails(await update.Handle(new UpdateThemeCommand(owner, theme.Value, "Noir v2",
                Payload() with { PrimaryFill = "Gold" }), default),
            "theme.button", "a button that is not Ink or Accent is refused by name");
        Check.Fails(await update.Handle(new UpdateThemeCommand(owner, theme.Value, "Noir v2",
                Payload() with { DefaultScheme = "Dark" }), default),
            "theme.scheme_palette", "opening dark with no dark colours is refused");
        Check.Ok(await update.Handle(new UpdateThemeCommand(owner, theme.Value, "Noir v2",
                Payload() with { Dark = night, DefaultScheme = "dark", PrimaryFill = "Accent" }), default),
            "a theme that opens dark with an accent button is saved");
        var dusk = await readTheme.Handle(new GetThemeQuery(owner, theme.Value), default);
        Check.True(dusk.Value.DefaultScheme == "Dark" && dusk.Value.PrimaryFill == "Accent",
            "and reads back as it was written");
        Check.Ok(await update.Handle(new UpdateThemeCommand(owner, theme.Value, "Noir v2", Payload()), default),
            "and back to the day in one save: the night and the scheme leave together");

        var setTheme = new SetPortfolioThemeHandler(w.Portfolios, w.Themes, w.Uow, w.Clock);
        Check.Ok(await setTheme.Handle(new SetPortfolioThemeCommand(owner, portfolioId, theme.Value), default),
            "theme attached to the portfolio");
        Check.Fails(await setTheme.Handle(new SetPortfolioThemeCommand(owner, portfolioId, Guid.NewGuid()), default),
            "theme.not_found", "attaching a missing theme rejected");

        var delete = new DeleteThemeHandler(w.Portfolios, w.Themes, w.Uow, w.Clock);
        Check.Ok(await delete.Handle(new DeleteThemeCommand(owner, theme.Value), default), "theme deleted");
        var portfolio = await w.Portfolios.GetBySlug("onise-dev", default);
        Check.True(portfolio is not null && portfolio.ThemeId is null,
            "deleting the active theme detaches it instead of leaving a dangling reference");

        Check.Section("Composition");

        var sections = new ReplacePortfolioSectionsHandler(w.Portfolios, w.Uow, w.Versions, w.Preconditions, w.Clock);

        var hover = new MotionSpecDto("OnHover",
            new[] { new MotionTrackDto("Opacity", new[] { new KeyframeDto(0m, 0m), new KeyframeDto(1m, 1m) }, 240) });
        Check.Fails(await sections.Handle(new ReplacePortfolioSectionsCommand(owner, portfolioId, new[]
        {
            new SectionDto("Work", "work", 0, true, null, null, Motion: hover)
        }), default), "portfolio.section_motion", "hover motion on a section rejected through the API");

        var heavy = new MotionSpecDto("OnInView",
            new[] { new MotionTrackDto("TranslateY", new[] { new KeyframeDto(0m, 20m), new KeyframeDto(1m, 0m) }, 320) });
        Check.Fails(await sections.Handle(new ReplacePortfolioSectionsCommand(owner, portfolioId, new[]
        {
            new SectionDto("Work", "work", 0, true, null, null, Motion: heavy)
        }), default), "motion.fallback_required",
            "motion-heavy composition is refused unless it declares a reduced-motion fallback");

        var safe = new MotionSpecDto("OnInView",
            new[] { new MotionTrackDto("Opacity", new[] { new KeyframeDto(0m, 0m), new KeyframeDto(1m, 1m) }, 240) });
        var accessible = heavy with { ReducedMotionFallback = safe };

        Check.Ok(await sections.Handle(new ReplacePortfolioSectionsCommand(owner, portfolioId, new[]
        {
            new SectionDto("Work", "engineering", 0, true, "Selected Work",
                new WorkFilterDto(new[] { "Code" }),
                Layout: new LayoutSpecDto("Grid", Grid: new GridSpecDto(3, 24)),
                Motion: accessible,
                Style: new StyleSpecDto("Article", FontStep: 2, BackgroundRole: "Surface",
                    PaddingStep: 4, MaxWidthPx: 720)),
            new SectionDto("About", "about", 1, true, null)
        }), default), "a fully composed section is accepted");

        var admin = await new GetPortfolioByIdHandler(w.Portfolios, w.Technologies)
            .Handle(new GetPortfolioByIdQuery(owner, portfolioId), default);
        var work = admin.Value.Content.Sections.First(s => s.Kind == "Work");
        Check.True(work.Layout!.Grid!.Columns == 3 && work.Motion!.Trigger == "OnInView"
                   && work.Style!.Tag == "Article",
            "the editor can load back exactly what it saved");

        // Reordering with a minimal payload must not discard the design.
        Check.Ok(await sections.Handle(new ReplacePortfolioSectionsCommand(owner, portfolioId, new[]
        {
            new SectionDto("About", "about", 0, true, null),
            new SectionDto("Work", "engineering", 1, true, "Selected Work",
                new WorkFilterDto(new[] { "Code" }))
        }), default), "sections reordered with a bare payload");

        admin = await new GetPortfolioByIdHandler(w.Portfolios, w.Technologies)
            .Handle(new GetPortfolioByIdQuery(owner, portfolioId), default);
        work = admin.Value.Content.Sections.First(s => s.Kind == "Work");
        Check.True(work.Order == 1 && work.Layout?.Grid?.Columns == 3,
            "a reorder preserves composition it did not mention");

        Check.Section("Work composition");

        var append = new AppendWorkItemBlockHandler(w.Work, w.Portfolios, w.Uow);
        var count = await append.Handle(new AppendWorkItemBlockCommand(owner, workItemId,
            new BlockDto("richText", Markdown: "## Outcome\nShipped to 19 devices.")), default);
        Check.Ok(count, "block appended without resending the document");
        Check.True(count.Value == 3, "append returns the new block count");

        var detail = await new GetWorkItemByIdHandler(w.Work, w.Portfolios, w.Media)
            .Handle(new GetWorkItemByIdQuery(owner, workItemId), default);
        Check.True(detail.Value.Blocks.Count == 3, "the item now holds three blocks");

        var item = await w.Work.GetById(new Folio.Domain.Common.WorkItemId(workItemId), default);
        var middle = item!.Blocks[1].Id.Value;

        var remove = new RemoveWorkItemBlockHandler(w.Work, w.Portfolios, w.Uow);
        Check.Fails(await remove.Handle(new RemoveWorkItemBlockCommand(owner, workItemId, Guid.NewGuid()), default),
            "work.block_not_found", "removing a block that is not there is refused");

        var left = await remove.Handle(new RemoveWorkItemBlockCommand(owner, workItemId, middle), default);
        Check.Ok(left, "one block removed without resending the document");
        Check.True(left.Value == 2, "and the count comes back");

        var after = await w.Work.GetById(new Folio.Domain.Common.WorkItemId(workItemId), default);
        Check.True(after!.Blocks.Select(b => b.Order).SequenceEqual(new[] { 0, 1 }),
            "the remaining blocks are renumbered contiguously");
        Check.True(after.Blocks[1] is Folio.Domain.Work.RichTextBlock,
            "and each keeps its concrete type through the renumbering");

        var layout = new SetWorkItemLayoutHandler(w.Work, w.Portfolios, w.Uow);
        Check.Fails(await layout.Handle(new SetWorkItemLayoutCommand(owner, workItemId,
                new LayoutSpecDto("Grid")), default),
            "layout.spec_missing", "a grid without a grid spec is rejected");
        Check.Ok(await layout.Handle(new SetWorkItemLayoutCommand(owner, workItemId,
                new LayoutSpecDto("Stack")), default), "custom layout set");
        Check.Ok(await layout.Handle(new SetWorkItemLayoutCommand(owner, workItemId, null), default),
            "null clears the override");

        Check.Section("CV, SEO and search");

        var cv = new GetCvHandler(w.Portfolios, w.Work, w.Technologies, w.Disciplines);
        Check.Fails(await cv.Handle(new GetCvQuery("onise-dev", "Astronaut"), default),
            "cv.lens", "unknown lens rejected");

        var recruiter = await cv.Handle(new GetCvQuery("onise-dev", "Recruiter"), default);
        Check.Ok(recruiter, "recruiter CV produced");
        Check.True(recruiter.Value.Projects.All(p => p.Link is null),
            "the recruiter lens omits repository links");

        var engineer = await cv.Handle(new GetCvQuery("onise-dev", "Engineer"), default);
        Check.True(engineer.Value.Projects.Any(p => p.Link is not null),
            "the engineer lens keeps repository links");
        Check.True(engineer.Value.Skills.Count >= recruiter.Value.Skills.Count,
            "the recruiter lens shows primary skills only");

        // FIELD-REFERENCE places DesignFacet.Client on the case-study head and in the CV. Both
        // DesignFacet and FilmFacet have carried a client since they were written, and no CV ever
        // read one - so a designer's CV listed commissioned work without saying who commissioned
        // it, which is the column a reader looks for first.
        var commissioned = WorkItem.Create(
            new PortfolioId(portfolioId), "Identity for a festival", "A mark, a grid, and a rule.",
            Slug.Create("festival-identity").Value,
            DateRange.Create(new DateOnly(2026, 4, 1), new DateOnly(2026, 5, 1)).Value,
            new[] { DisciplineId.New() }).Value;

        commissioned.SetCover(MediaId.New());
        commissioned.ReplaceBlocks(new ContentBlock[]
        {
            RichTextBlock.Create(0, Markdown.Create("## The mark\nIt had to work at 16 pixels.").Value).Value
        });

        var design = DesignFacet.Create(
            DisciplineId.New(), new ClientRef("Tbilisi Film Festival"),
            Array.Empty<ToolId>(), new[] { "Logo", "Poster" });
        Check.Ok(design, "a design facet with a client is accepted");

        commissioned.SetFacet(design.Value);
        Check.Ok(commissioned.Publish(w.Clock), "and the piece publishes");

        w.Work.Items[commissioned.Id] = commissioned;

        var withClient = await cv.Handle(new GetCvQuery("onise-dev", "Client"), default);
        Check.Ok(withClient, "a CV is produced for the client lens");

        var entry = withClient.Value.Projects.FirstOrDefault(p => p.Title == "Identity for a festival");
        Check.True(entry is not null, "and it lists the commissioned piece");
        Check.True(entry!.Client == "Tbilisi Film Festival",
            $"naming who it was for (got {entry.Client ?? "nothing"})");

        // FIELD-REFERENCE puts disciplines in the list, in the filter and in the CV. The first two
        // were built; a CV that deliberately mixes three practices could not say which was which,
        // and separating them is the whole argument this portfolio makes.
        var practice = Discipline.Create("Graphic design", Slug.Create("graphic-design").Value, 2).Value;
        w.Disciplines.Items[practice.Id] = practice;

        var labelled = WorkItem.Create(
            new PortfolioId(portfolioId), "A poster series", "Six of them.",
            Slug.Create("poster-series").Value,
            DateRange.Create(new DateOnly(2026, 6, 1), null).Value,
            new[] { practice.Id }).Value;

        labelled.SetCover(MediaId.New());
        labelled.ReplaceBlocks(new ContentBlock[]
        {
            RichTextBlock.Create(0, Markdown.Create("## Posters. Six of them.").Value).Value
        });
        labelled.SetFacet(DesignFacet.Create(practice.Id).Value);
        labelled.Publish(w.Clock);
        w.Work.Items[labelled.Id] = labelled;

        var named = await cv.Handle(new GetCvQuery("onise-dev", "Client"), default);
        var poster = named.Value.Projects.First(p => p.Title == "A poster series");

        Check.True(poster.Disciplines is { Count: 1 } && poster.Disciplines[0] == "Graphic design",
            $"and the CV says which practice a piece is filed under (got {string.Join(", ", poster.Disciplines ?? Array.Empty<string>())})");

        // Work with no client says nothing rather than inventing one.
        Check.True(withClient.Value.Projects.Any(p => p.Client is null),
            "while work that had no client carries none");

        // ARCHITECTURE 02 states the rule for this surface in four words - weighted, never
        // single-discipline - and 02.5b gives the reason: a discipline hidden by omission is a
        // lie. The Recruiter lens takes four projects ordered by whether they carry code, so an
        // owner with five backend projects had a CV with no film on it at all, silently, for
        // exactly the reader most likely to conclude the film work was decorative.
        //
        // On its own portfolio, because the one above already carries several disciplines whose
        // ids were never registered as disciplines - their names cannot resolve, so a count of
        // named practices there would measure name lookup rather than the cut.

        var mixed = await new CreatePortfolioHandler(w.Portfolios, w.Uow).Handle(
            new CreatePortfolioCommand(owner, "mixed", "Mixed", "Two practices", "mixed@example.com"),
            default);

        Check.Ok(await new PublishPortfolioHandler(w.Portfolios, w.Uow, w.Versions, w.Preconditions, w.Clock)
            .Handle(new PublishPortfolioCommand(owner, mixed.Value), default), "a second portfolio publishes");

        var code = Discipline.Create("Backend", Slug.Create("backend").Value, 3).Value;
        var moving = Discipline.Create("Film", Slug.Create("film-practice").Value, 4).Value;
        w.Disciplines.Items[code.Id] = code;
        w.Disciplines.Items[moving.Id] = moving;

        // Five code-bearing projects, so a straight Take(4) of the Recruiter ordering fills every
        // slot with backend before the film is ever reached.
        for (var i = 0; i < 5; i++)
            Publish(w, mixed.Value, $"Service {i}", $"service-{i}", code.Id,
                CodeFacet.Create(new[] { TechnologyId.New() }).Value);

        Publish(w, mixed.Value, "A short", "a-short-film", moving.Id,
            FilmFacet.Create(FilmFormat.ShortFilm, ProductionRole.Director).Value);

        var shortlist = await cv.Handle(new GetCvQuery("mixed", "Recruiter"), default);

        Check.True(shortlist.Value.Projects.Count == 4,
            $"the recruiter CV is still four projects ({shortlist.Value.Projects.Count})");

        Check.True(shortlist.Value.Projects.Any(p => p.Title == "A short"),
            "and the film survives a cut five backend projects would otherwise have filled");

        Check.True(shortlist.Value.Projects.Count(p => p.Title.StartsWith("Service", StringComparison.Ordinal)) == 3,
            "while the lens keeps the rest of the room it asked for");

        // Focus leans the order and empties nothing.
        var focused = await cv.Handle(new GetCvQuery("mixed", "Recruiter", moving.Id.Value), default);

        Check.True(focused.Value.Projects[0].Title == "A short",
            $"focus puts its discipline first (got {focused.Value.Projects[0].Title})");

        Check.True(focused.Value.Projects.Any(p => p.Title.StartsWith("Service", StringComparison.Ordinal)),
            "and the other practice is still there - focus changes the order, not the membership");

        var sitemap = await new GetSiteMapHandler(w.Timestamps)
            .Handle(new GetSiteMapQuery("onise-dev"), default);
        Check.True(sitemap.Value.Entries.Count >= 2 && sitemap.Value.Entries[0].Path == "/"
                   && sitemap.Value.Entries.Any(e => e.Path.StartsWith("/work/", StringComparison.Ordinal)),
            "sitemap lists the portfolio and its published work, by the site's own addresses");
        Check.True(sitemap.Value.Entries.All(e => !e.Path.StartsWith("/p/", StringComparison.Ordinal)),
            "and none of them in the /p/ shape the site never served");

        // SCHEMA warned about this and the fields were added without the sitemap being rewired to
        // them: a page edited after publication kept its original lastmod, so a crawler was told
        // nothing had changed and the edit waited for a recrawl that had no reason to come.
        var itemEntry = sitemap.Value.Entries.First(e => e.Path.StartsWith("/work/", StringComparison.Ordinal));
        var publishedAt = itemEntry.LastModified;

        var edited = w.Clock.UtcNow.AddDays(30);
        foreach (var touched in w.Work.Items.Values) w.Timestamps.Items[touched.Id] = edited;

        var afterEdit = await new GetSiteMapHandler(w.Timestamps)
            .Handle(new GetSiteMapQuery("onise-dev"), default);

        var movedEntry = afterEdit.Value.Entries.First(e => e.Path == itemEntry.Path);

        Check.True(movedEntry.LastModified == edited,
            $"an edit moves lastmod forward (was {publishedAt:d}, now {movedEntry.LastModified:d})");

        // And never backwards. An item touched only before it went live must not advertise a date
        // earlier than its own publication.
        foreach (var touched in w.Work.Items.Values)
            w.Timestamps.Items[touched.Id] = w.Clock.UtcNow.AddYears(-5);

        var beforePublish = await new GetSiteMapHandler(w.Timestamps)
            .Handle(new GetSiteMapQuery("onise-dev"), default);

        Check.True(beforePublish.Value.Entries.First(e => e.Path == itemEntry.Path).LastModified == publishedAt,
            "while a timestamp older than publication is ignored - publication is the floor");
        Check.Fails(await new GetSiteMapHandler(w.Timestamps)
                .Handle(new GetSiteMapQuery("does-not-exist"), default),
            "portfolio.not_found", "sitemap for an unknown portfolio answers not_found");

        // hreflang told a crawler every page was English, because the alternates were built from
        // the literal "en". An hreflang naming the wrong language is worse than none: it invites
        // the wrong audience and suppresses the page for the right one. The item below is written
        // in Georgian and translated into English, which is the exact case that was wrong.
        var georgianItem = w.Work.Items.Values.First(x => x.State == PublicationState.Published);
        var georgian = WorkItem.Create(
            georgianItem.PortfolioId, "ქართული ნამუშევარი", "ქართულად დაწერილი აღწერა.",
            Slug.Create("qartuli-namusevari").Value,
            DateRange.Create(new DateOnly(2026, 3, 1), null).Value,
            new[] { DisciplineId.New() }, "ka").Value;

        georgian.SetCover(MediaId.New());
        georgian.ReplaceBlocks(new ContentBlock[]
        {
            RichTextBlock.Create(0, Markdown.Create("## გვერდი").Value).Value
        });
        georgian.SetFacet(CodeFacet.Create(new[] { TechnologyId.New() }).Value);
        Check.Ok(georgian.Publish(w.Clock), "a Georgian work item publishes");
        Check.Ok(georgian.SetTranslation(
                Translation.Create("en", "Georgian work", "Written in Georgian.").Value),
            "and takes an English translation, which the old rule refused outright");

        w.Work.Items[georgian.Id] = georgian;

        var localized = await new GetSiteMapHandler(w.Timestamps)
            .Handle(new GetSiteMapQuery("onise-dev"), default);

        var georgianEntry = localized.Value.Entries.First(e => e.Path.EndsWith("qartuli-namusevari", StringComparison.Ordinal));

        Check.True(georgianEntry.PrimaryLanguage == "ka",
            $"the sitemap names the language the page is in (got {georgianEntry.PrimaryLanguage})");
        Check.True(georgianEntry.Languages is not null && georgianEntry.Languages[0] == "ka"
                   && georgianEntry.Languages.Contains("en"),
            "and lists it first among its alternates, with the translation beside it");

        // The entries that were already there must not have moved. Only new work follows the
        // portfolio's locale; relabelling finished English prose as Georgian would be the same
        // bug pointing the other way.
        Check.True(localized.Value.Entries.First(e => e.Path == itemEntry.Path).PrimaryLanguage == "en",
            "while the English items keep saying English");

        // The same fact in the vocabulary a crawler reads on the page. This was asserted over
        // HTTP first, and that assertion could not fail: at the point the fixture fetched
        // structured-data.json its portfolio had published nothing, so the graph was three nodes
        // and no work item node was ever examined. Here the Georgian item exists, so the rule has
        // something to be wrong about.
        var jsonld = await new GetStructuredDataHandler(w.Portfolios, w.Work, w.Cache)
            .Handle(new GetStructuredDataQuery("onise-dev", "https://folio.test"), default);

        Check.Ok(jsonld, "the structured data graph builds");

        string? LanguageOf(StructuredDataNodeDto node) =>
            node.Properties.TryGetValue("inLanguage", out var value) ? value as string : null;

        var georgianNode = jsonld.Value.Nodes.First(
            n => n.Properties.TryGetValue("@id", out var id)
                 && id is string url && url.EndsWith("qartuli-namusevari", StringComparison.Ordinal));

        Check.True(LanguageOf(georgianNode) == "ka",
            $"a Georgian case study declares itself Georgian (got {LanguageOf(georgianNode) ?? "nothing"})");

        // Content declares a language; navigation and people do not. The first version of this
        // rule said "everything that is not a Person", which would have failed against correct
        // code the moment a BreadcrumbList appeared - a breadcrumb is a path, not prose, and
        // schema.org has no reading of inLanguage on it that means anything.
        var contentTypes = new[] { "ProfilePage", "WebSite", "CreativeWork", "SoftwareSourceCode", "VideoObject" };

        var silent = jsonld.Value.Nodes
            .Where(n => contentTypes.Contains(n.Type, StringComparer.Ordinal))
            .Where(n => string.IsNullOrWhiteSpace(LanguageOf(n)))
            .Select(n => n.Type)
            .ToList();

        Check.True(silent.Count == 0,
            silent.Count == 0
                ? "and every content node in the graph says what language it is in"
                : $"these content nodes say nothing: {string.Join(", ", silent)}");

        Check.True(jsonld.Value.Nodes
                .Where(n => n.Type is "Person" or "BreadcrumbList")
                .All(n => LanguageOf(n) is null),
            "while a person and a breadcrumb do not, because neither is written in a language");

        var llms = await new GetLlmsTxtHandler(w.Portfolios, w.Work, w.Technologies)
            .Handle(new GetLlmsTxtQuery("onise-dev"), default);
        Check.True(llms.Value.Content.Contains("# Onise") && llms.Value.Content.Contains("## Work"),
            "llms.txt carries identity and work sections for an agent to quote");

        w.Search.Hits.Add(new SearchHitDto("Software", Guid.NewGuid(), "Subtitle Translator",
            "Chrome MV3 extension.", "/work/subtitle-translator"));

        var search = new SearchPortfolioHandler(w.Portfolios, w.Search);
        Check.Fails(await search.Handle(new SearchPortfolioQuery("onise-dev", "a", null, null), default),
            "search.term_too_short", "a one-character search is refused rather than scanning everything");
        var hits = await search.Handle(new SearchPortfolioQuery("onise-dev", "subtitle", null, null), default);
        Check.True(hits.Value.TotalCount == 1, "search finds the published work item");
        var job = await search.Handle(new SearchPortfolioQuery("onise-dev", "upwork chrome", null, null), default);
        Check.True(job.Value.Items.Any(h => h is { Kind: "experience", Title: "Freelance Fullstack Developer · Upwork", Path: "/about#experience" }
                && h.Snippet.Contains("Chrome extension")),
            "a job on About answers a search too, every word matched, its highlight as the line under it");
        Check.True((await search.Handle(new SearchPortfolioQuery("onise-dev", "upwork film", null, null), default)).Value.Items
                .All(h => h.Kind != "experience"),
            "and every word has to be in it, as with the work");
    }

    private static void Publish(
        TestWorld w, Guid portfolioId, string title, string slug,
        DisciplineId discipline, WorkFacet facet)
    {
        var item = WorkItem.Create(
            new PortfolioId(portfolioId), title, "For the coverage rule.",
            Slug.Create(slug).Value,
            DateRange.Create(new DateOnly(2026, 1, 1), null).Value,
            new[] { discipline }).Value;

        item.SetCover(MediaId.New());
        item.ReplaceBlocks(new ContentBlock[]
        {
            RichTextBlock.Create(0, Markdown.Create("## A page. With words on it.").Value).Value
        });
        item.SetFacet(facet);
        item.Publish(w.Clock);

        w.Work.Items[item.Id] = item;
    }
}
