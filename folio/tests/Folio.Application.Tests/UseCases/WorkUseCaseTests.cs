using Folio.Application.Contracts;
using Folio.Application.Portfolios;
using Folio.Application.Work;
using Folio.Domain.Common;
using Folio.Domain.Work;
using Folio.Domain.Work.Facets;
using Folio.TestKit;

namespace Folio.Application.Tests;

public static class WorkUseCaseTests
{
    public static async Task<(Guid Project, Guid Design)> Run(TestWorld w, Guid owner, Guid portfolioId)
    {
        Check.Section("Work items");

        var engineering = Guid.NewGuid();
        var film = Guid.NewGuid();
        var graphics = Guid.NewGuid();

        var create = new CreateWorkItemHandler(w.Portfolios, w.Work, w.Uow);
        var cmd = new CreateWorkItemCommand(owner, portfolioId, "Subtitle Translator",
            "Chrome MV3 extension with a shared translation memory.", "subtitle-translator",
            new DateOnly(2025, 4, 1), null, new[] { engineering });
        var project = await create.Handle(cmd, default);
        Check.Ok(project, "work item created");
        Check.Fails(await create.Handle(cmd, default), "work.slug_taken", "duplicate slug rejected");

        Check.Fails(await create.Handle(new CreateWorkItemCommand(owner, portfolioId, "Homeless",
                "Filed nowhere.", "homeless", new DateOnly(2026, 1, 1), null, Array.Empty<Guid>()), default),
            "work.disciplines_required", "work filed under no discipline rejected");

        var episode = await create.Handle(new CreateWorkItemCommand(owner, portfolioId, "CEO Ep4",
            "Vertical AI drama episode.", "ceo-ep4",
            new DateOnly(2026, 3, 1), new DateOnly(2026, 4, 1), new[] { film }), default);
        Check.Ok(episode, "a second item created");

        var art = await create.Handle(new CreateWorkItemCommand(owner, portfolioId, "CEO key art",
            "Poster set.", "ceo-key-art", new DateOnly(2026, 2, 1), null, new[] { graphics }), default);
        Check.Ok(art, "a third item created");

        Check.Section("Work editing");

        var setFacet = new SetWorkItemFacetHandler(w.Work, w.Portfolios, w.Uow);

        var basics = new UpdateWorkItemBasicsHandler(w.Work, w.Portfolios, w.Uow);
        Check.Ok(await basics.Handle(new UpdateWorkItemBasicsCommand(owner, project.Value,
            "Subtitle Translator", "Real-time Georgian subtitles in the browser.",
            new DateOnly(2025, 4, 1), null), default), "basics updated");

        // work.wrong_kind is gone with the hierarchy: there is no wrong kind to be, so a film
        // facet lands on any item. What used to be checked in the handler is checked by the
        // facet's own factory, which is where the rule always belonged.
        Check.Fails(await setFacet.Handle(new SetWorkItemFacetCommand(owner, episode.Value,
                new FacetDto("film", Film: new FilmFacetDto("ShortFilm", "Director",
                    VideoId: Guid.NewGuid(), DurationSeconds: 0))), default),
            "facet.duration", "zero-duration film refused by the facet, not by the handler");

        Check.Ok(await setFacet.Handle(new SetWorkItemFacetCommand(owner, episode.Value,
                new FacetDto("film", Film: new FilmFacetDto("ShortFilm", "Director",
                    VideoId: Guid.NewGuid(), DurationSeconds: 240, Client: "Chris Berkenkamp"))), default),
            "film facet set");

        Check.Ok(await setFacet.Handle(new SetWorkItemFacetCommand(owner, episode.Value,
                new FacetDto("film", Film: new FilmFacetDto("ShortFilm", "Editor",
                    VideoId: Guid.NewGuid(), DurationSeconds: 300))), default),
            "setting a facet twice replaces it rather than colliding");

        Check.Fails(await setFacet.Handle(new SetWorkItemFacetCommand(owner, project.Value,
                new FacetDto("hologram")), default),
            "facet.unknown_type", "unknown facet type rejected");

        Check.Ok(await setFacet.Handle(new SetWorkItemFacetCommand(owner, art.Value,
                new FacetDto("design", Design: new DesignFacetDto(graphics))), default),
            "design facet set");

        var removeFacet = new RemoveWorkItemFacetHandler(w.Work, w.Portfolios, w.Uow);
        Check.Fails(await removeFacet.Handle(new RemoveWorkItemFacetCommand(owner, project.Value, "Game"), default),
            "work.facet_not_found", "removing a facet the item does not have rejected");
        Check.Ok(await removeFacet.Handle(new RemoveWorkItemFacetCommand(owner, art.Value, "Design"), default),
            "design facet removed");

        var blocks = new ReplaceWorkItemBlocksHandler(w.Work, w.Portfolios, w.Uow);
        Check.Fails(await blocks.Handle(new ReplaceWorkItemBlocksCommand(owner, project.Value,
            new[] { new BlockDto("hologram") }), default), "block.unknown_type", "unknown block type rejected");
        var count = await blocks.Handle(new ReplaceWorkItemBlocksCommand(owner, project.Value, new[]
        {
            new BlockDto("richText", Markdown: "## Problem\nGeorgian subtitles are rare."),
            new BlockDto("metrics", Metrics: new[] { new MetricDto("Tests", "392", null) })
        }), default);
        Check.True(count.Value == 2, "blocks stored with server-assigned order");

        var publish = new PublishWorkItemHandler(w.Work, w.Portfolios, w.Uow, w.Clock);
        Check.Fails(await publish.Handle(new PublishWorkItemCommand(owner, project.Value), default),
            "work.cover_required", "domain invariant surfaces through the handler");
        var cover = new SetWorkItemCoverHandler(w.Work, w.Portfolios, w.Uow);
        await cover.Handle(new SetWorkItemCoverCommand(owner, project.Value, Guid.NewGuid()), default);

        // The invariant that arrived with facets, reached through the handler like the others.
        Check.Fails(await publish.Handle(new PublishWorkItemCommand(owner, project.Value), default),
            "work.facet_required", "publishing an item with no facet refused");

        Check.Ok(await setFacet.Handle(new SetWorkItemFacetCommand(owner, project.Value,
                new FacetDto("code", Code: new CodeFacetDto(
                    new[] { Guid.NewGuid() },
                    RepositoryUrl: "https://github.com/onise/subtitle-translator"))), default),
            "code facet set");

        Check.Ok(await publish.Handle(new PublishWorkItemCommand(owner, project.Value), default),
            "work item published");

        Check.Section("Work / a withheld prompt is actually withheld");

        // The flag existed, was stored, round-tripped through JSON and was carried in the DTO,
        // and hid nothing: the public case study shipped the prompt, the negative prompt and the
        // seed of every step to anybody who asked. The facet's own documentation promises the
        // opposite twice. Asserted through the handler a visitor actually reaches, because the
        // mapper being right is only half of it - the other half is which projection the public
        // read calls, and that was the part that was wrong.

        var openStep = new GenerationStepDto(
            0, "Script", "Claude", "opus-4.6", "A lighthouse keeper who stops keeping it.",
            null, null, Array.Empty<Guid>(), null, 2, true, "Third draft kept.");

        var heldStep = new GenerationStepDto(
            1, "Still", "Midjourney", "v7", "Lighthouse at dusk, 35mm, hard side light.",
            "text, watermark", 8842119L, Array.Empty<Guid>(), null, 14, false, "Held back.");

        Check.Ok(await setFacet.Handle(new SetWorkItemFacetCommand(owner, project.Value,
                new FacetDto("provenance", Provenance: new ProvenanceFacetDto(
                    new[] { openStep, heldStep }, "Written, then framed."))), default),
            "a provenance facet with one open and one withheld step is stored");

        var visitorRead = new GetPublishedWorkItemHandler(
            w.Portfolios, w.Work, w.Redirects, w.Media, new FakeBinnedWorkItems(w.Work));
        var portfolioSlugForWork = w.Portfolios.Items[new Folio.Domain.Common.PortfolioId(portfolioId)].Slug.Value;
        var projectSlug = (await w.Work.GetById(new Folio.Domain.Common.WorkItemId(project.Value), default))!.Slug.Value;

        var seenByVisitor = await visitorRead.Handle(
            new GetPublishedWorkItemQuery(portfolioSlugForWork, projectSlug), default);
        Check.Ok(seenByVisitor, "a visitor can read the published case study");

        var visitorSteps = seenByVisitor.Value.Item!.Facets
            .Single(f => f.Type == "Provenance").Provenance!.Steps;

        var visitorHeld = visitorSteps.Single(x => x.Order == 1);
        Check.True(visitorHeld.Prompt is null && visitorHeld.NegativePrompt is null && visitorHeld.Seed is null,
            "the withheld step arrives with no prompt, no negative prompt and no seed");
        Check.True(visitorHeld.Notes is null,
            "nor its notes, which are written about the prompt being withheld");

        // The whole point of the feature: withheld is not blank. The reader still learns that it
        // took fourteen attempts on a named model.
        Check.True(visitorHeld.Iterations == 14 && visitorHeld.Model == "Midjourney",
            "but keeps its iteration count and its model - withheld is not the same as absent");
        Check.True(visitorHeld.IsPublic == false, "and says of itself that it is withheld");

        var visitorOpen = visitorSteps.Single(x => x.Order == 0);
        Check.True(visitorOpen.Prompt == "A lighthouse keeper who stops keeping it."
                   && visitorOpen.Notes == "Third draft kept.",
            "a step that was not withheld is untouched");

        // SPEC 10.3: gone is not the same as never there. An item of its own, moved through its
        // withdrawn states directly, because what is under test is the read's answer to each -
        // and the case study above is still needed published by what follows.
        var withdrawn = Some.WorkItem()
            .In(new Folio.Domain.Common.PortfolioId(portfolioId)).At("gone-probe").Published(w.Clock).Build();
        w.Work.Items[withdrawn.Id] = withdrawn;

        Check.Ok(await visitorRead.Handle(new GetPublishedWorkItemQuery(portfolioSlugForWork, "gone-probe"), default),
            "a published item answers");

        Check.Ok(withdrawn.Archive(w.Clock), "it is archived");
        Check.Fails(await visitorRead.Handle(new GetPublishedWorkItemQuery(portfolioSlugForWork, "gone-probe"), default),
            "work.gone", "an archived case study answers gone, not not-found");

        Check.Ok(withdrawn.Bin(w.Clock), "and then binned");
        Check.Fails(await visitorRead.Handle(new GetPublishedWorkItemQuery(portfolioSlugForWork, "gone-probe"), default),
            "work.gone", "a binned case study that was once public answers gone too");

        var neverPublic = Some.WorkItem()
            .In(new Folio.Domain.Common.PortfolioId(portfolioId)).At("never-shown").Build();
        Check.Ok(neverPublic.Bin(w.Clock), "a draft nobody ever saw is binned");
        w.Work.Items[neverPublic.Id] = neverPublic;

        Check.Fails(await visitorRead.Handle(new GetPublishedWorkItemQuery(portfolioSlugForWork, "never-shown"), default),
            "work.not_found", "and answers not-found - to a visitor it never existed");

        // The fake has no query filter, so the two probes would count as the owner's items below.
        w.Work.Items.Remove(withdrawn.Id);
        w.Work.Items.Remove(neverPublic.Id);

        // And the owner, who is looking at their own copy, loses nothing.
        var ownerRead = new GetWorkItemByIdHandler(w.Work, w.Portfolios, w.Media);
        var seenByOwner = await ownerRead.Handle(new GetWorkItemByIdQuery(owner, project.Value), default);

        var ownerHeld = seenByOwner.Value.Facets
            .Single(f => f.Type == "Provenance").Provenance!.Steps.Single(x => x.Order == 1);

        Check.True(ownerHeld.Prompt == "Lighthouse at dusk, 35mm, hard side light."
                   && ownerHeld.Seed == 8842119L && ownerHeld.Notes == "Held back.",
            "the owner still sees everything they wrote - the hiding is a read concern, not a delete");

        Check.Section("Work / a page that reads differently to different readers");

        // ARCHITECTURE 18, item 34. Both documents lead with the claim that sections and blocks
        // appear and disappear between audiences. LensSpec was built onto both and nothing ever
        // consulted it, so an engineer and a recruiter were shown the same page.

        var forEngineers = Folio.Domain.Composition.LensSpec.Create(
            new[] { Folio.Domain.Sharing.AudienceLens.Engineer }, null);
        Check.Ok(forEngineers, "a block can say who it is for");

        var loaded = await w.Work.GetById(new Folio.Domain.Common.WorkItemId(project.Value), default);

        var everyone = Folio.Domain.Work.RichTextBlock.Create(
            0, Folio.Domain.Common.Markdown.Create("What it does, for anybody reading.").Value).Value;

        var engineersOnly = Folio.Domain.Work.RichTextBlock.Create(
            1, Folio.Domain.Common.Markdown.Create("Why the queue is at-least-once and not exactly-once.").Value,
            Folio.Domain.Work.BlockStyle.Create(
                Folio.Domain.Composition.BlockVariant.Default, null,
                Folio.Domain.Composition.Emphasis.Normal, false,
                lens: forEngineers.Value).Value).Value;

        Check.Ok(loaded!.ReplaceBlocks(new Folio.Domain.Work.ContentBlock[] { everyone, engineersOnly }),
            "and the item carries one of each");

        var asEngineer = WorkItemProjection.ToDto(loaded, lens: Folio.Domain.Sharing.AudienceLens.Engineer);
        Check.True(asEngineer.Blocks.Count == 2,
            $"an engineer sees both blocks (got {asEngineer.Blocks.Count})");

        var asRecruiter = WorkItemProjection.ToDto(loaded, lens: Folio.Domain.Sharing.AudienceLens.Recruiter);
        Check.True(asRecruiter.Blocks.Count == 1,
            $"a recruiter sees only the one written for everybody (got {asRecruiter.Blocks.Count})");

        // The default matters more than either. A reader nobody identified must see the whole
        // page: a filter that hid content when the lens was unknown would empty every portfolio
        // that ever used the feature.
        var anonymous = WorkItemProjection.ToDto(loaded);
        Check.True(anonymous.Blocks.Count == 2,
            $"and an unidentified visitor sees everything, not nothing (got {anonymous.Blocks.Count})");

        var whole = WorkItemProjection.ToOwnerDto(loaded);
        Check.True(whole.Blocks.Count == 2, "as does the owner, whoever the page was written for");

        Check.Section("Work queries");

        var listAll = new ListWorkItemsHandler(w.Portfolios, w.Work);
        var all = await listAll.Handle(
            new ListWorkItemsQuery(owner, portfolioId, null, null, null, null, null), default);
        Check.True(all.Value.TotalCount == 3 && all.Value.Items.Count == 3, "owner sees drafts and published alike");

        var byFacet = await listAll.Handle(
            new ListWorkItemsQuery(owner, portfolioId, "film", null, null, null, null), default);
        Check.True(byFacet.Value.TotalCount == 1, "facet filter applied");

        var byDiscipline = await listAll.Handle(
            new ListWorkItemsQuery(owner, portfolioId, null, film.ToString(), null, null, null), default);
        Check.True(byDiscipline.Value.TotalCount == 1, "discipline filter applied");

        // Dimensions narrow each other: the film item is filed under film, not under engineering.
        var narrowed = await listAll.Handle(
            new ListWorkItemsQuery(owner, portfolioId, "film", engineering.ToString(), null, null, null), default);
        Check.True(narrowed.Value.TotalCount == 0, "facet and discipline narrow each other rather than widen");

        Check.Fails(await listAll.Handle(
                new ListWorkItemsQuery(owner, portfolioId, "hologram", null, null, null, null), default),
            "filter.facet", "an unknown facet in a filter is rejected rather than ignored");

        var listPublic = new ListPublishedWorkHandler(w.Portfolios, w.Work);
        var published = await listPublic.Handle(
            new ListPublishedWorkQuery("onise-dev", null, null, null, null, null), default);
        Check.True(published.Value.TotalCount == 1, "visitors see published work only");

        var detail = new GetWorkItemByIdHandler(w.Work, w.Portfolios, w.Media);
        var dto = await detail.Handle(new GetWorkItemByIdQuery(owner, episode.Value), default);
        var filmDto = dto.Value.Facets.Single(f => f.Type == "Film").Film!;
        Check.True(filmDto.DurationSeconds == 300 && filmDto.Role == "Editor",
            "the projection carries the facet's own shape, not a flattened union of every kind");

        // Set replaces the whole facet rather than merging into it. The second call omitted the
        // client, so the client is gone - which is what an editor sending a complete form means,
        // and the opposite of what a merge would do with a field the user cleared.
        Check.True(filmDto.Client is null,
            "setting a facet replaces it wholesale: a field left out is a field removed");
        Check.True(dto.Value.DisciplineIds.Single() == film, "the projection carries the disciplines");

        // FilmFacet has carried a credit list since it was written - nine roles, an attribution
        // line, a limit of thirty - and it persisted correctly and was dropped at the API
        // boundary, so a filmmaker could not say who wrote the music.
        var credited = await setFacet.Handle(new SetWorkItemFacetCommand(owner, episode.Value,
            new FacetDto("film", Film: new FilmFacetDto("ShortFilm", "Director",
                Credits: new[]
                {
                    new CreditDto("Music", "A composer", "Licensed under CC BY 4.0"),
                    new CreditDto("Colour", "A colourist"),
                }))), default);
        Check.Ok(credited, "a film can carry its credits");

        var withCredits = await detail.Handle(new GetWorkItemByIdQuery(owner, episode.Value), default);
        var credits = withCredits.Value.Facets.Single(f => f.Type == "Film").Film!.Credits;

        Check.True(credits is { Count: 2 }, $"and they come back ({credits?.Count ?? 0})");
        Check.True(credits!.Any(c => c.Role == "Music" && c.Name == "A composer"
                                     && c.Attribution == "Licensed under CC BY 4.0"),
            "with the role, the name and the wording a licence requires");

        Check.Fails(await setFacet.Handle(new SetWorkItemFacetCommand(owner, episode.Value,
                new FacetDto("film", Film: new FilmFacetDto("ShortFilm", "Director",
                    Credits: new[] { new CreditDto("Choreography", "Someone") }))), default),
            "credit.role", "and a role the enum does not have is refused by name");

        Check.Section("Showcase, sharing, feedback, deletion");

        var showcase = new SetPortfolioShowcaseHandler(
            w.Portfolios, w.Work, w.Uow, w.Versions, w.Preconditions, w.Clock);
        Check.Ok(await showcase.Handle(new SetPortfolioShowcaseCommand(owner, portfolioId,
            new[] { project.Value, art.Value }), default), "showcase set");

        // ARCHITECTURE 02.4. The rule is conditional, and this portfolio is the case where it
        // correctly stands down: only one item is published here, so one discipline is all there
        // is to show and a narrow showcase is telling the truth rather than hiding anything.
        Check.Ok(await showcase.Handle(new SetPortfolioShowcaseCommand(owner, portfolioId,
                new[] { project.Value }), default),
            "one discipline published means a one-discipline showcase is honest, not a silo");

        // Clearing it is how an owner starts again.
        Check.Ok(await showcase.Handle(new SetPortfolioShowcaseCommand(owner, portfolioId,
                Array.Empty<Guid>()), default),
            "and emptying the showcase is allowed - an absence is not a silo either");

        // Now the case the rule exists for. Two published items in two disciplines, built here
        // because the fixture above publishes only one - and a rule asserted against data that
        // cannot trigger it is a rule asserted against nothing.
        var backend = DisciplineId.New();
        var games = DisciplineId.New();

        var api = Published(w, portfolioId, "Ledger API", "ledger-api", backend);
        var game = Published(w, portfolioId, "One-button game", "one-button", games);

        Check.Fails(await showcase.Handle(new SetPortfolioShowcaseCommand(owner, portfolioId,
                new[] { api }), default),
            "portfolio.showcase_single_discipline",
            "with two disciplines published, a showcase featuring one is refused");

        Check.Ok(await showcase.Handle(new SetPortfolioShowcaseCommand(owner, portfolioId,
                new[] { api, game }), default),
            "and accepted the moment it covers both - the home page cannot become one discipline "
            + "by accident or by laziness");

        // Put the original pair back, so what follows sees the showcase the rest of this expects.
        Check.Ok(await showcase.Handle(new SetPortfolioShowcaseCommand(owner, portfolioId,
            new[] { api, game }), default), "and the showcase is left covering both");

        return (project.Value, art.Value);
    }

    /// <summary>
    /// A published work item in one discipline, put straight into the repository.
    ///
    /// <para>Through the domain rather than a stub, so it is a real aggregate with a real cover,
    /// block and facet — the three things Publish refuses without. Built here because the fixture
    /// this file shares publishes exactly one item, and ARCHITECTURE 02.4's rule cannot be
    /// asserted against a portfolio that has nothing to spread across.</para>
    /// </summary>
    private static Guid Published(
        TestWorld w, Guid portfolioId, string title, string slug, DisciplineId discipline)
    {
        var item = WorkItem.Create(
            new PortfolioId(portfolioId), title, "Built for the showcase rule.",
            Slug.Create(slug).Value,
            DateRange.Create(new DateOnly(2026, 1, 1), null).Value,
            new[] { discipline }).Value;

        item.SetCover(MediaId.New());
        item.ReplaceBlocks(new ContentBlock[]
        {
            RichTextBlock.Create(0, Markdown.Create("## A page\nWith words on it.").Value).Value
        });
        item.SetFacet(CodeFacet.Create(new[] { TechnologyId.New() }).Value);
        item.Publish(w.Clock);

        w.Work.Items[item.Id] = item;
        return item.Id.Value;
    }
}
