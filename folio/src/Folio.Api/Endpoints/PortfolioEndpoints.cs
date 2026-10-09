using Folio.Api.Common;
using Folio.Api.Infrastructure;
using Folio.Api.Requests;
using Folio.Application.Abstractions;
using Folio.Application.Content;
using Folio.Application.Contracts;
using Folio.Application.Cv;
using Folio.Application.Portfolios;
using Folio.Application.Work;
using Folio.Domain.Common;

namespace Folio.Api.Endpoints;

public static class PortfolioEndpoints
{
    public static IEndpointRouteBuilder MapPortfolioEndpoints(this IEndpointRouteBuilder app)
    {
        MapPublic(app);
        MapOwner(app);
        return app;
    }

    private static void MapPublic(IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/public/portfolios").WithTags("Portfolios (public)").WithFolioProblems(ownerOnly: false)
            .CacheOutput(Folio.Api.Caching.NegativeCachePolicy.PolicyName);

        group.MapGet("/{slug}", async (string slug, string? lang, HttpContext http,
            IQueryHandler<GetPublicPortfolioQuery, PublicPortfolioResult> h, CancellationToken ct) =>
        {
            // ?lang= is the whole language contract: the output cache keys on the URL, so a
            // negotiated Accept-Language answer would be cached under an address that says
            // nothing about its language. The renderer turns the browser's preference into this
            // query, as it does with the lens (SPEC 17).
            var result = await h.Handle(new GetPublicPortfolioQuery(slug, lang), ct);
            if (result.IsFailure) return ApiResults.Problem(result.Error);

            // A renamed portfolio answers 301, not 404: the link in someone's inbox still works
            // and search engines carry the ranking across instead of dropping the page.
            return result.Value.MovedToSlug is { } moved
                ? Results.Redirect($"/api/v1/public/portfolios/{moved}", permanent: true)
                : CachedResults.Public(http, Result<PortfolioPublicDto>.Ok(result.Value.Portfolio!));
        })
            .WithName("GetPublicPortfolio")
            .Produces<PortfolioPublicDto>(StatusCodes.Status200OK)
            .WithSummary("Drafts answer 404; renamed slugs answer 301.");

        // SectionKind.Awards exists so a page has somewhere to gather the awards, and until this
        // route nothing gathered them: each case study carried its own, and a section would have
        // needed every case study loaded to show one line. Public and cached like the portfolio.
        group.MapGet("/{slug}/awards", async (string slug, HttpContext http,
                IQueryHandler<ListAwardsQuery, IReadOnlyList<PortfolioAwardDto>> h,
                CancellationToken ct) =>
            CachedResults.Public(http, await h.Handle(new ListAwardsQuery(slug), ct)))
            .WithName("ListAwards")
            .Produces<IReadOnlyList<PortfolioAwardDto>>(StatusCodes.Status200OK)
            .WithSummary("Every award on every published work item, newest first, each naming "
                         + "the work it was given for. The Awards section reads this.");
    }

    private static void MapOwner(IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/portfolios").WithTags("Portfolios").WithFolioProblems();

        group.MapGet("/", (ICurrentUser user,
                IQueryHandler<ListPortfoliosQuery, IReadOnlyList<PortfolioSummaryDto>> h, CancellationToken ct) =>
            user.Guarded(actor => h.Ask(new ListPortfoliosQuery(actor), ct)))
            .WithName("ListPortfolios")
            .Produces<IReadOnlyList<PortfolioSummaryDto>>(StatusCodes.Status200OK);

        group.MapGet("/{id:guid}", (Guid id, ICurrentUser user,
                IQueryHandler<GetPortfolioByIdQuery, PortfolioAdminDto> h, CancellationToken ct) =>
            user.Guarded(actor => h.Ask(new GetPortfolioByIdQuery(actor, id), ct)))
            .WithName("GetPortfolio")
            .Produces<PortfolioAdminDto>(StatusCodes.Status200OK)
            .EmitsVersion(EntityKind.Portfolio, "id");

        group.MapPost("/", async (CreatePortfolioRequest r, ICurrentUser user,
            ICommandHandler<CreatePortfolioCommand, Guid> h, CancellationToken ct) =>
        {
            if (!user.TryActor(out var actor, out var deny)) return deny!;
            var result = await h.Handle(
                new CreatePortfolioCommand(actor, r.Slug, r.FullName, r.Headline, r.Email), ct);
            return ApiResults.Created(result, id => $"/api/v1/portfolios/{id}");
        }).WithName("CreatePortfolio")
        .Produces<Guid>(StatusCodes.Status201Created);

        group.MapPut("/{id:guid}/profile", (Guid id, UpdateProfileRequest r, ICurrentUser user,
                ICommandHandler<UpdatePortfolioProfileCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new UpdatePortfolioProfileCommand(actor, id, r.FullName, r.Headline, r.Bio, r.AvatarId, r.Location, r.Availability, r.AvailabilityNote, r.ResponseTime), ct)))
            .WithName("UpdateProfile")
            .Produces(StatusCodes.Status204NoContent);

        group.MapPut("/{id:guid}/contact", (Guid id, UpdateContactRequest r, ICurrentUser user,
                ICommandHandler<UpdatePortfolioContactCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new UpdatePortfolioContactCommand(actor, id, r.Email, r.Phone, r.BookingUrl, r.Socials ?? Array.Empty<SocialLinkDto>()), ct)))
            .WithName("UpdateContact")
            .Produces(StatusCodes.Status204NoContent);

        group.MapPut("/{id:guid}/slug", (Guid id, ChangeSlugRequest r, ICurrentUser user,
                ICommandHandler<ChangePortfolioSlugCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new ChangePortfolioSlugCommand(actor, id, r.Slug), ct)))
            .WithName("ChangePortfolioSlug")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("Changing a published slug records a redirect so existing links keep working.");

        group.MapPut("/{id:guid}/sections", (Guid id, SectionsRequest r, ICurrentUser user,
                ICommandHandler<ReplacePortfolioSectionsCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new ReplacePortfolioSectionsCommand(actor, id, r.Sections), ct)))
            .WithName("ReplaceSections")
            .Produces(StatusCodes.Status204NoContent);

        // A replace carries an omitted part over, so a reorder cannot wipe a design; this is how
        // a design is taken off on purpose, one part at a time.
        group.MapDelete("/{id:guid}/sections/{key}/{part}", (Guid id, string key, string part, ICurrentUser user,
                ICommandHandler<ClearSectionPartCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new ClearSectionPartCommand(actor, id, key, part), ct)))
            .WithName("ClearSectionPart")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("part is layout, motion, style, lens or card; the section falls back to its kind's own.");

        // Under the section it changes rather than under the preset, because the write is to the
        // portfolio: it answers to the portfolio's If-Match like every other section save.
        group.MapPost("/{id:guid}/sections/{key}/preset", (Guid id, string key, ApplyPresetRequest r, ICurrentUser user,
                ICommandHandler<ApplyPresetCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new ApplyPresetCommand(actor, id, key, r.PresetId), ct)))
            .WithName("ApplyPreset")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("Copies the preset into the section part its kind names - Layout, Motion, Style or Card - "
                         + "checked exactly as a section save checks it.");

        group.MapPut("/{id:guid}/showcase", (Guid id, ShowcaseRequest r, ICurrentUser user,
                ICommandHandler<SetPortfolioShowcaseCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new SetPortfolioShowcaseCommand(actor, id, r.WorkItemIds ?? Array.Empty<Guid>()), ct)))
            .WithName("SetShowcase")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("At most four items: a homepage that features everything features nothing.");

        group.MapPut("/{id:guid}/experience", (Guid id, ExperienceRequest r, ICurrentUser user,
                ICommandHandler<ReplacePortfolioExperienceCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new ReplacePortfolioExperienceCommand(actor, id, r.Entries), ct)))
            .WithName("ReplaceExperience")
            .Produces(StatusCodes.Status204NoContent);

        group.MapPut("/{id:guid}/education", (Guid id, EducationRequest r, ICurrentUser user,
                ICommandHandler<ReplacePortfolioEducationCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new ReplacePortfolioEducationCommand(actor, id, r.Entries), ct)))
            .WithName("ReplaceEducation")
            .Produces(StatusCodes.Status204NoContent);

        group.MapPut("/{id:guid}/certificates", (Guid id, CertificatesRequest r, ICurrentUser user,
                ICommandHandler<ReplacePortfolioCertificatesCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new ReplacePortfolioCertificatesCommand(actor, id, r.Entries), ct)))
            .WithName("ReplaceCertificates")
            .Produces(StatusCodes.Status204NoContent);

        group.MapPut("/{id:guid}/awards", (Guid id, AwardsRequest r, ICurrentUser user,
                ICommandHandler<ReplacePortfolioAwardsCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new ReplacePortfolioAwardsCommand(actor, id, r.Awards ?? Array.Empty<AwardDto>()), ct)))
            .WithName("ReplacePortfolioAwards")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("The owner's own awards - the ones that name no single piece. A piece's awards live on the piece.");

        // A skill written from the portfolio itself: the owner picks a technology, the editor
        // fills the evidence, practices, tier and level from the pieces that use it.
        group.MapGet("/{id:guid}/skills/suggestion", (Guid id, Guid technologyId, ICurrentUser user,
                IQueryHandler<SuggestSkillQuery, SkillSuggestionDto> h, CancellationToken ct) =>
            user.Guarded(actor => h.Ask(new SuggestSkillQuery(actor, id, technologyId), ct)))
            .WithName("SuggestSkill")
            .Produces<SkillSuggestionDto>(StatusCodes.Status200OK)
            .WithSummary("The pieces whose code names the technology (evidence, published first), their practices, "
                         + "a tier and a level they carry (never Expert), and the jobs that list it. A suggestion.");

        // docs/ROLES.md. Who helps on the portfolio: an existing account whose role is
        // Collaborator, by its email - accounts are made on the Users screen, never here. Owner only.
        group.MapPost("/{id:guid}/collaborators", (Guid id, CollaboratorRequest r, ICurrentUser user,
                ICommandHandler<AddPortfolioCollaboratorCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new AddPortfolioCollaboratorCommand(actor, id, r.Email), ct)))
            .WithName("AddPortfolioCollaborator")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("Lets an active account whose role is Collaborator help: drafts and the media library, "
                         + "never publishing, the Inbox or Visits (docs/ROLES.md).");

        group.MapDelete("/{id:guid}/collaborators/{userId:guid}", (Guid id, Guid userId, ICurrentUser user,
                ICommandHandler<RemovePortfolioCollaboratorCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new RemovePortfolioCollaboratorCommand(actor, id, userId), ct)))
            .WithName("RemovePortfolioCollaborator")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("Stops someone helping. What they made stays - it was the owner's all along.");

        // The faces of the portfolio. "Fullstack developer" is Backend and Frontend; a game
        // studio's link shows Game first. One is the default and it is what Home shows.
        group.MapPut("/{id:guid}/professions", (Guid id, ProfessionsRequest r, ICurrentUser user,
                ICommandHandler<ReplacePortfolioProfessionsCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new ReplacePortfolioProfessionsCommand(actor, id, r.Entries), ct)))
            .WithName("ReplaceProfessions")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("The professions, replaced whole: slug, title, headline, the disciplines "
                         + "in order, and which one is the default Home shows. Every discipline "
                         + "must exist.");

        group.MapPut("/{id:guid}/languages", (Guid id, LanguagesRequest r, ICurrentUser user,
                ICommandHandler<ReplacePortfolioLanguagesCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new ReplacePortfolioLanguagesCommand(actor, id, r.Entries), ct)))
            .WithName("ReplaceLanguages")
            .Produces(StatusCodes.Status204NoContent);

        group.MapPut("/{id:guid}/seo", (Guid id, PortfolioSeoRequest r, ICurrentUser user,
                ICommandHandler<UpdatePortfolioSeoCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(
                new UpdatePortfolioSeoCommand(actor, id, r.MetaTitle, r.MetaDescription, r.OgImageId), ct)))
            .WithName("UpdatePortfolioSeo")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("Without this the title a search engine shows is whatever the renderer guessed.");

        group.MapPut("/{id:guid}/skills", (Guid id, SkillsRequest r, ICurrentUser user,
                ICommandHandler<ReplacePortfolioSkillsCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new ReplacePortfolioSkillsCommand(actor, id, r.Entries), ct)))
            .WithName("ReplaceSkills")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("Curated emphasis only — evidence comes from the work items themselves.");

        group.MapPut("/{id:guid}/feedback-policy", (Guid id, FeedbackPolicyRequest r, ICurrentUser user,
                ICommandHandler<UpdateFeedbackPolicyCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new UpdateFeedbackPolicyCommand(actor, id, r.AcceptsFeedback, r.RequiresApproval, r.AllowsAnonymous, r.RequiresRating), ct)))
            .WithName("UpdateFeedbackPolicy")
            .Produces(StatusCodes.Status204NoContent);

        // One CV per lens, shaped by the owner: every lens is answered, default or not, so the
        // screen has no empty tab; the pieces put forward are picked, never typed.
        group.MapGet("/{id:guid}/cv-settings", (Guid id, ICurrentUser user,
                IQueryHandler<GetCvSettingsQuery, CvSettingsDto> h, CancellationToken ct) =>
            user.Guarded(actor => h.Ask(new GetCvSettingsQuery(actor, id), ct)))
            .WithName("GetCvSettings")
            .Produces<CvSettingsDto>(StatusCodes.Status200OK)
            .WithSummary("How each lens's CV is shaped: headline, the parts in print order, the pieces put forward, the PDF on the first answer.");

        group.MapPut("/{id:guid}/cv-settings/{lens}", (Guid id, string lens, CvLensSettingsRequest r, ICurrentUser user,
                ICommandHandler<UpdateCvSettingsCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new UpdateCvSettingsCommand(actor, id, lens, r.Headline, r.Sections, r.Projects, r.AttachPdfToFirstAnswer), ct)))
            .WithName("UpdateCvSettings")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("Shapes one lens's CV. Sections must each appear once; pieces must be this portfolio's own, at most eight.");

        group.MapPut("/{id:guid}/theme", (Guid id, SetThemeRequest r, ICurrentUser user,
                ICommandHandler<SetPortfolioThemeCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new SetPortfolioThemeCommand(actor, id, r.ThemeId), ct)))
            .WithName("SetPortfolioTheme")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("null clears the theme and the built-in default takes over.");

        // SPEC 19. The profile in another language; per portfolio and optional, like a work
        // item's translation. The section titles ride along because the owner named them.
        group.MapPut("/{id:guid}/translations/{language}", (Guid id, string language, ProfileTranslationRequest r,
                ICurrentUser user, ICommandHandler<SetProfileTranslationCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new SetProfileTranslationCommand(
                actor, id, language, r.Headline, r.Bio, r.AvailabilityNote, r.SectionTitles, r.Faces, r.ResponseTime, r.Location), ct)))
            .WithName("SetProfileTranslation")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("Upsert: translating again replaces the previous version. The portfolio's own language is refused.");

        group.MapGet("/{id:guid}/translations", (Guid id, ICurrentUser user,
                IQueryHandler<ListProfileTranslationsQuery, IReadOnlyList<ProfileTranslationDto>> h, CancellationToken ct) =>
            user.Guarded(actor => h.Ask(new ListProfileTranslationsQuery(actor, id), ct)))
            .WithName("ListProfileTranslations")
            .Produces<IReadOnlyList<ProfileTranslationDto>>(StatusCodes.Status200OK)
            .WithSummary("The profile's translations, section titles included.");

        group.MapDelete("/{id:guid}/translations/{language}", (Guid id, string language, ICurrentUser user,
                ICommandHandler<RemoveProfileTranslationCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new RemoveProfileTranslationCommand(actor, id, language), ct)))
            .WithName("RemoveProfileTranslation")
            .Produces(StatusCodes.Status204NoContent);

        // The admin's sidebar: the numbers beside its entries, in one read on every screen.
        group.MapGet("/{id:guid}/counts", (Guid id, ICurrentUser user,
                IQueryHandler<GetOwnerCountsQuery, OwnerCountsDto> h, CancellationToken ct) =>
            user.Guarded(actor => h.Ask(new GetOwnerCountsQuery(actor, id), ct)))
            .WithName("GetOwnerCounts")
            .Produces<OwnerCountsDto>(StatusCodes.Status200OK)
            .WithSummary("How many pieces there are outside the bin and in it, media files and pages, how much "
                         + "feedback waits for a decision, how many share links are live, and - for an "
                         + "administrator, null for anybody else - how many deliveries stopped and wait "
                         + "for a person.");

        // BUILD-PLAN U10, SPEC §7.4: the whole portfolio as one document, in the API's own shapes.
        group.MapGet("/{id:guid}/export", (Guid id, ICurrentUser user,
                IQueryHandler<ExportPortfolioQuery, PortfolioExportDto> h, CancellationToken ct) =>
            user.Guarded(actor => h.Ask(new ExportPortfolioQuery(actor, id), ct)))
            .WithName("ExportPortfolio")
            .Produces<PortfolioExportDto>(StatusCodes.Status200OK)
            .WithSummary("Everything held for this portfolio - profile, work, bin, media, feedback, "
                         + "share links with their view logs, throughlines, pages, redirects, presets, "
                         + "themes, notification and site settings, revisions and the audit log - as one "
                         + "JSON document the owner can keep or take elsewhere.");

        group.MapPut("/{id:guid}/locale", (Guid id, SetLocaleRequest r, ICurrentUser user,
                ICommandHandler<SetPortfolioLocaleCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new SetPortfolioLocaleCommand(actor, id, r.Locale), ct)))
            .WithName("SetPortfolioLocale")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("The language the portfolio is written in. Existing work keeps its own.");

        group.MapPost("/{id:guid}/publish", (Guid id, ICurrentUser user,
                ICommandHandler<PublishPortfolioCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new PublishPortfolioCommand(actor, id), ct)))
            .WithName("PublishPortfolio")
            .Produces(StatusCodes.Status204NoContent);

        group.MapPost("/{id:guid}/unpublish", (Guid id, ICurrentUser user,
                ICommandHandler<UnpublishPortfolioCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new UnpublishPortfolioCommand(actor, id), ct)))
            .WithName("UnpublishPortfolio")
            .Produces(StatusCodes.Status204NoContent);

        group.MapDelete("/{id:guid}", (Guid id, ICurrentUser user,
                ICommandHandler<DeletePortfolioCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new DeletePortfolioCommand(actor, id), ct)))
            .WithName("DeletePortfolio")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("Cascades to work items, feedback, share links and themes — delete means gone.");
    }
}
