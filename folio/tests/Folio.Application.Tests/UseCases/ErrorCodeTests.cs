using Folio.Application.Abstractions;
using Folio.Application.Assistant.Tools;
using Folio.Application.Auth;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Application.Cv;
using Folio.Application.Feedbacks;
using Folio.Application.Media;
using Folio.Application.Notifications;
using Folio.Application.Portfolios;
using Folio.Application.Presentation;
using Folio.Application.Search;
using Folio.Application.Sharing;
using Folio.Application.Site;
using Folio.Application.Taxonomy;
using Folio.Application.Work;
using Folio.Domain.Assistant;
using Folio.Domain.Common;
using Folio.Domain.Notifications;
using Folio.Domain.Users;
using Folio.Domain.Work;
using Folio.TestKit;

namespace Folio.Application.Tests;

/// <summary>
/// The application layer's remaining stable error codes, each provoked once through the handler
/// or mapper that raises it (BUILD-PLAN C45). Nothing here renames or deletes what the other
/// suites still read.
/// </summary>
public static class ErrorCodeTests
{
    public static async Task Run(TestWorld w, Guid owner, Guid portfolioId)
    {
        Check.Section("Error codes / request mapping");

        Check.Fails(BlockMapper.ToDomain(0, null), "block.missing", "a request with no block is refused");
        Check.Fails(BlockMapper.ToDomain(0, new BlockDto(" ")), "block.type_required", "a block that names no kind is refused");
        Check.Fails(BlockMapper.ToDomain(0, new BlockDto("Media")), "block.media_required", "a media block without a media id is refused");
        Check.Fails(BlockMapper.ToDomain(0, new BlockDto("Comparison", BeforeMediaId: Guid.NewGuid())),
            "block.media_required", "a comparison with one side is refused");
        Check.Fails(Mapping.All<BlockDto?, ContentBlock>(new BlockDto?[] { null }, d => BlockMapper.ToDomain(0, d)),
            "request.null_entry", "a list with an empty entry is refused by position");
        Check.Fails(CompositionMapper.ToDomain(new EasingDto("wobble")), "easing.kind", "an easing kind nobody defined is refused");

        Check.Fails(ConditionalWrite.Check(new object(), new NoVersions(), new NoPreconditions { ExpectedVersion = "\"stale\"" }),
            "concurrency.version_unavailable",
            "a conditional write against something that cannot report a version is refused rather than pretended");

        Check.Section("Error codes / things that are not there");

        Check.Fails(await new GetFeedbackHandler(w.Feedback, w.Portfolios, w.Work).Handle(new GetFeedbackQuery(owner, Guid.NewGuid()), default),
            "feedback.not_found", "feedback by an unknown id");
        Check.Fails(await new GetToolHandler(w.Tools, w.Media).Handle(new GetToolQuery(Guid.NewGuid()), default),
            "tool.not_found", "a tool by an unknown id");
        Check.Fails(await new GetTagHandler(w.Tags).Handle(new GetTagQuery(Guid.NewGuid()), default),
            "tag.not_found", "a tag by an unknown id");
        Check.Fails(await new UpdateSpecPresetHandler(w.Presets, w.Portfolios, w.Uow)
                .Handle(new UpdateSpecPresetCommand(owner, Guid.NewGuid(), "Wide", "{}"), default),
            "preset.not_found", "a preset by an unknown id");
        Check.Fails(await new RenameMediaCollectionHandler(w.Collections, w.Users, w.Uow)
                .Handle(new RenameMediaCollectionCommand(owner, Guid.NewGuid(), "Boards"), default),
            "collection.not_found", "a collection by an unknown id");
        Check.Fails(await new LiftSuppressionHandler(new NoSuppressions(), w.Users, w.Uow)
                .Handle(new LiftSuppressionCommand(owner, "nobody@example.com"), default),
            "suppression.not_found", "lifting a suppression that was never placed");

        Check.Section("Error codes / the owner's commands");

        var search = new SearchPortfolioHandler(w.Portfolios, w.Search);
        Check.Fails(await search.Handle(new SearchPortfolioQuery("onise-dev", new string('a', 101), null, null), default),
            "search.term_too_long", "a 101-character search term is refused before the index is asked");

        var redirects = new CreateRedirectHandler(w.SiteRedirects, w.Portfolios, w.Uow, w.Clock);
        var redirect = await redirects.Handle(new CreateRedirectCommand(owner, portfolioId, "/old-errors", "/work", 301), default);
        Check.Ok(redirect, "a redirect is created");
        Check.Fails(await redirects.Handle(new CreateRedirectCommand(owner, portfolioId, "/old-errors", "/method", 301), default),
            "redirect.taken", "a second redirect from the same path is refused");

        // Removed again: the management suite counts the owner's redirects, and this one is not theirs.
        Check.Ok(await new DeleteRedirectHandler(w.SiteRedirects, w.Portfolios, w.Uow)
                .Handle(new DeleteRedirectCommand(owner, redirect.Value), default),
            "and the one that was created is removed again");

        var other = await new CreatePortfolioHandler(w.Portfolios, w.Uow).Handle(
            new CreatePortfolioCommand(owner, "error-codes", "Error Codes", "Designer", "errors@example.com"), default);
        Check.Ok(other, "a second portfolio exists for the cross-portfolio checks");
        var foreignTheme = await new CreateThemeHandler(w.Portfolios, w.Themes, w.Uow)
            .Handle(new CreateThemeCommand(owner, other.Value, "Elsewhere", PresentationUseCaseTests.Payload()), default);
        Check.Fails(await new SetPortfolioThemeHandler(w.Portfolios, w.Themes, w.Uow, w.Clock)
                .Handle(new SetPortfolioThemeCommand(owner, portfolioId, foreignTheme.Value), default),
            "theme.wrong_portfolio", "a theme made for one portfolio cannot dress another");

        var confirmCv = new ConfirmCvImportHandler(w.Portfolios, w.Technologies,
            new UpdatePortfolioProfileHandler(w.Portfolios, w.Uow, w.Versions, w.Preconditions, w.Clock),
            new ReplacePortfolioExperienceHandler(w.Portfolios, w.Uow, w.Versions, w.Preconditions, w.Clock),
            new ReplacePortfolioEducationHandler(w.Portfolios, w.Uow, w.Versions, w.Preconditions, w.Clock),
            new ReplacePortfolioSkillsHandler(w.Portfolios, w.Uow, w.Versions, w.Preconditions, w.Clock),
            w.Uow);
        Check.Fails(await confirmCv.Handle(new ConfirmCvImportCommand(owner, portfolioId, null!), default),
            "cv.draft_required", "confirming a CV import without the draft is refused");

        var confirmRepository = new ConfirmRepositoryDraftHandler(w.Portfolios, w.Technologies,
            new CreateWorkItemHandler(w.Portfolios, w.Work, w.Uow),
            new SetWorkItemFacetHandler(w.Work, w.Portfolios, w.Uow),
            new ReplaceWorkItemBlocksHandler(w.Work, w.Portfolios, w.Uow),
            w.Uow);
        Check.Fails(await confirmRepository.Handle(new ConfirmRepositoryDraftCommand(owner, portfolioId, null!, Array.Empty<Guid>()), default),
            "repository.draft_required", "confirming a repository draft without the draft is refused");

        Check.Section("Error codes / a CV request that cannot be fulfilled");

        await new PublishPortfolioHandler(w.Portfolios, w.Uow, w.Versions, w.Preconditions, w.Clock)
            .Handle(new PublishPortfolioCommand(owner, other.Value), default);

        var bounces = new ScriptedDeliverability { Receives = false };
        var noChannel = new RequestCvHandler(w.Portfolios, w.Links, bounces, Array.Empty<INotificationSender>(), w.Uow, w.Clock, w.Settings);
        Check.Fails(await noChannel.Handle(new RequestCvCommand("error-codes", "jane@example.com", "Jane", null), default),
            "cv.undeliverable", "an address whose domain takes no mail is refused before a link is minted");

        bounces.Receives = true;
        Check.Fails(await noChannel.Handle(new RequestCvCommand("error-codes", "jane@example.com", "Jane", null), default),
            "cv.no_email_channel", "a portfolio with no email sender cannot send the CV");

        var unconfigured = new RequestCvHandler(w.Portfolios, w.Links, bounces, new INotificationSender[] { new EmailRecorder { Configured = false } }, w.Uow, w.Clock, w.Settings);
        Check.Fails(await unconfigured.Handle(new RequestCvCommand("error-codes", "jane@example.com", "Jane", null), default),
            "cv.no_email_channel", "and so can one whose SMTP section is unset, rather than telling the visitor a mail left");

        var mailbox = new EmailRecorder();
        var withMail = new RequestCvHandler(w.Portfolios, w.Links, bounces, new INotificationSender[] { mailbox }, w.Uow, w.Clock, w.Settings);

        Check.Section("CV request / the link a stranger is sent");

        Check.Ok(await withMail.Handle(new RequestCvCommand("error-codes", "jane@example.com", "Jane",
                "A backend role at our studio.", "folio.example"), default),
            "a recruiter asks for the CV");
        var sentLink = w.Links.Items.Values.Where(l => l.PortfolioId == new Folio.Domain.Common.PortfolioId(other.Value))
            .OrderByDescending(l => l.CreatedAt).First();
        Check.True(mailbox.LastBody?.Contains("https://folio.example/s/", StringComparison.Ordinal) == true,
            $"the emailed link is absolute, on the host the request came in on when no canonical host is set ({mailbox.LastBody})");
        Check.True(sentLink.Label == "CV for Jane" && !sentLink.Label.Contains('@'),
            $"the label the reader sees names them by name, never by address ({sentLink.Label})");
        Check.True(sentLink.IntroMessage == RequestCvHandler.Intro,
            "the intro is one neutral line, not the requester's words signed by the owner");
        Check.True(sentLink.PrivateNote == "Requested by Jane <jane@example.com>. For: A backend role at our studio.",
            $"who asked, at which address and what for, kept in the owner's private note ({sentLink.PrivateNote})");

        var issued = 1;
        Result<bool> last = Result<bool>.Ok(true);
        for (var i = 0; i < RequestCvHandler.DailyCap + 1 && last.IsSuccess; i++)
        {
            last = await withMail.Handle(new RequestCvCommand("error-codes", $"flood{i}@example.com", null, null), default);
            if (last.IsSuccess) issued++;
        }
        Check.Fails(last, "cv.daily_cap", $"the day's cap closes the door after {issued} links");
        Check.True(issued == RequestCvHandler.DailyCap && mailbox.Sent == issued,
            "and the request nothing could mail minted no link and counted for nothing");

        Check.Section("Error codes / the assistant and the passkey ceremony");

        var feedback = new CannedHandler<SubmitFeedbackCommand, Guid>(_ => Result<Guid>.Ok(Guid.NewGuid()));
        var links = new CannedHandler<CreateShareLinkCommand, ShareLinkCreatedDto>(_ =>
            Result<ShareLinkCreatedDto>.Ok(new ShareLinkCreatedDto(Guid.NewGuid(), "tok", "/s/tok")));
        var cv = new CannedHandler<RequestCvCommand, bool>(_ => Result<bool>.Ok(true));
        var publish = new CannedHandler<PublishWorkItemCommand, bool>(_ => Result<bool>.Ok(true));
        var unpublish = new CannedHandler<UnpublishWorkItemCommand, bool>(_ => Result<bool>.Ok(true));
        var executor = new ToolExecutor(w.Portfolios, w.Work, new NoBooking(), cv, feedback, links, publish, unpublish, w.Clock);
        var conversation = Conversation.Create(new PortfolioId(portfolioId), ConversationFace.Visitor, "error-codes", w.Clock).Value;

        Check.Fails(await executor.Execute(conversation, PendingAction.Create("teleport", "{}", w.Clock.UtcNow).Value, default),
            "assistant.unknown_tool", "a tool nobody defined is refused by name");
        Check.Fails(await executor.Execute(conversation,
                PendingAction.Create(AssistantToolNames.LeaveMessage, "{\"body\":\"   \"}", w.Clock.UtcNow).Value, default),
            "assistant.message_required", "a message with no words in it is not left");

        var signIn = new CompletePasskeyAuthenticationHandler(w.Users, new UnregisteredCeremony(), w.Uow, w.Clock);
        Check.Fails(await signIn.Handle(new CompletePasskeyAuthenticationCommand(Guid.NewGuid(), "{}"), default),
            "passkey.rejected", "an assertion from a credential no account holds is rejected");

        await OutsideTheirEnums(w, owner, portfolioId);
    }

    /// <summary>
    /// Every code a request earns by naming a value its enum does not have. They reached clients
    /// all along and the catalogue did not list them, because the code is handed to a parser
    /// rather than written beside the message; now it does, and each is provoked here.
    /// </summary>
    private static async Task OutsideTheirEnums(TestWorld w, Guid owner, Guid portfolioId)
    {
        Check.Section("Error codes / a value outside its enum");

        var parsed = Mapping.ToEnum<Domain.Media.MediaKind>("Hologram", "media.kind");
        Check.Fails(parsed, "media.kind", "a name the enum does not have is refused");
        Check.True(parsed.IsFailure && parsed.Error.Message.Contains("Image, Video, Model", StringComparison.Ordinal),
            "and the refusal names the values that would have been taken");
        Check.Fails(Mapping.ToEnum<Domain.Media.MediaKind>("7", "media.kind"), "media.kind",
            "a number is refused too: Enum.TryParse would have taken it for a value the enum does not have");

        var fade = new MotionTrackDto("Opacity", new[] { new KeyframeDto(0, 0), new KeyframeDto(1, 1) }, 300);
        Check.Fails(CompositionMapper.ToDomain(new MotionSpecDto("Sometimes", new[] { fade })), "motion.trigger", "a trigger");
        Check.Fails(CompositionMapper.ToDomain(new MotionSpecDto("OnLoad", new[] { fade with { Property = "Wobble" } })),
            "motion.property", "an animated property");
        Check.Fails(CompositionMapper.ToDomain(new MotionSpecDto("OnLoad", new[] { fade }, new StaggerDto(40, "Middle", "Sequential"))),
            "stagger.from", "where a stagger starts");
        Check.Fails(CompositionMapper.ToDomain(new MotionSpecDto("OnLoad", new[] { fade }, new StaggerDto(40, "First", "Shuffled"))),
            "stagger.order", "the order it runs in");

        Check.Fails(CompositionMapper.ToDomain(new LayoutSpecDto("Spiral")), "layout.primitive", "a layout primitive");
        var carousel = new CarouselSpecDto("Horizontal", true, "Center", 1200, 0.5m, null, 0.5m, 0);
        Check.Fails(CompositionMapper.ToDomain(new LayoutSpecDto("Carousel", Carousel: carousel with { Axis = "Diagonal" })),
            "carousel.axis", "a carousel's axis");
        Check.Fails(CompositionMapper.ToDomain(new LayoutSpecDto("Carousel", Carousel: carousel with { SnapAlign = "End" })),
            "carousel.snap_align", "where it snaps");
        Check.Fails(CompositionMapper.ToDomain(new LayoutSpecDto("Carousel", Carousel: carousel with { Wheel = "Spin" })),
            "carousel.wheel", "what the wheel does to it");
        var scene = new Scene3DSpecDto(60, 0.5m, 3, 10);
        Check.Fails(CompositionMapper.ToDomain(new LayoutSpecDto("Scene3D", Scene: scene with { Lights = new[] { new SceneLightDto("Laser", "Accent", 1) } })),
            "light.kind", "a light's kind");
        Check.Fails(CompositionMapper.ToDomain(new LayoutSpecDto("Scene3D", Scene: scene with { Lights = new[] { new SceneLightDto("Ambient", "Gold", 1) } })),
            "light.colour", "a light's colour role");
        Check.Fails(CompositionMapper.ToDomain(new LayoutSpecDto("Stack", Responsive: new[] { new ResponsiveOverrideDto("Huge", new LayoutSpecDto("Stack")) })),
            "layout.breakpoint", "a breakpoint");

        var card = new CardSpecDto("Flat", new AspectRatioDto(4, 3), "Cover", new[] { "Title" }, new SizingDto(200, 400));
        Check.Fails(CompositionMapper.ToDomain(card with { Shell = "Paper" }), "card.shell", "a card's shell");
        Check.Fails(CompositionMapper.ToDomain(card with { MediaFit = "Stretch" }), "card.media_fit", "how its picture fits");
        Check.Fails(CompositionMapper.ToDomain(card with { Slots = new[] { "Title", "Sparkle" } }), "card.slot", "a card slot");

        Check.Fails(CompositionMapper.ToDomain(new StyleSpecDto("Table")), "style.tag", "an element");
        Check.Fails(CompositionMapper.ToDomain(new StyleSpecDto(TextRole: "Gold")), "style.text_role", "a text colour role");
        Check.Fails(CompositionMapper.ToDomain(new StyleSpecDto(BackgroundRole: "Gold")), "style.background_role", "a background role");
        Check.Fails(CompositionMapper.ToDomain(new StyleSpecDto(Align: "Justify")), "style.align", "an alignment");
        Check.Fails(CompositionMapper.ToDomain(new LensSpecDto(new[] { "Investor" })), "lens.audience", "an audience");
        Check.Fails(CompositionMapper.ToDomain(new LensSpecDto(Emphasis: "Loud")), "lens.emphasis", "a lens's emphasis");
        Check.Fails(CompositionMapper.ToDomain(new BlockStyleDto(Variant: "Huge")), "block.variant", "a block variant");
        Check.Fails(CompositionMapper.ToDomain(new BlockStyleDto(Emphasis: "Loud")), "block.emphasis", "a block's emphasis");

        Check.Fails(BlockMapper.ToDomain(0, new BlockDto("Media", MediaId: Guid.NewGuid(), MediaLayout: "Poster")),
            "block.media_layout", "a media block's layout");
        Check.Fails(BlockMapper.ToDomain(0, new BlockDto("Comparison", BeforeMediaId: Guid.NewGuid(), AfterMediaId: Guid.NewGuid(),
            ComparisonMode: "Overlay")), "block.comparison_mode", "a comparison's mode");
        Check.Fails(BlockMapper.ToDomain(0, new BlockDto("Embed", Url: "https://example.com/x", EmbedProvider: "Dailymotion")),
            "block.embed_provider", "an embed's provider");

        var game = new GameFacetDto("Unity", new[] { "Web" }, "Released");
        Check.Fails(FacetMapper.ToDomain(new FacetDto("Game", Game: game with { Platforms = new[] { "Amiga" } })), "facet.platform", "a platform");
        Check.Fails(FacetMapper.ToDomain(new FacetDto("Game", Game: game with { Inputs = new[] { "Thought" } })), "facet.input", "an input");
        Check.Fails(FacetMapper.ToDomain(new FacetDto("Game", Game: game with { Status = "Rumoured" })), "facet.status", "a release status");
        Check.Fails(FacetMapper.ToDomain(new FacetDto("Game", Game: game with { Stores = new[] { new StorePageDto("Bazaar", "https://example.com") } })),
            "facet.storefront", "a storefront");
        Check.Fails(FacetMapper.ToDomain(new FacetDto("Film", Film: new FilmFacetDto("Opera", "Director"))), "facet.format", "a film format");
        Check.Fails(FacetMapper.ToDomain(new FacetDto("Sequence", Sequence: new SequenceFacetDto(Array.Empty<PanelDto>(), null!))),
            "facet.aspect_required", "a storyboard with no aspect ratio");
        Check.Fails(FacetMapper.ToDomain(new FacetDto("Sequence", Sequence: new SequenceFacetDto(
                new[] { new PanelDto(0, Guid.NewGuid(), "1A", Out: "Teleport") }, new AspectDto(16, 9)))),
            "facet.transition", "a cut between panels");
        Check.Fails(FacetMapper.ToDomain(new FacetDto("Provenance", Provenance: new ProvenanceFacetDto(
                new[] { new GenerationStepDto(0, "Dream", "Model") }))),
            "facet.step_kind", "a generation step");
        Check.Fails(FacetMapper.ToDomain(new FacetDto("Film")), "facet.payload_missing", "a facet that names a kind and carries nothing");

        Check.Fails(WorkFilterMapper.FromQuery(null, "not-an-id", null), "filter.discipline", "a discipline that is not an id");
        Check.Fails(WorkFilterMapper.FromQuery(null, null, "not-an-id"), "filter.tag", "a tag that is not an id");
        var id = Guid.NewGuid();
        Check.Fails(WorkFilterMapper.FromQuery("Film,Film", null, null), "filter.facets_duplicate", "a facet named twice");
        Check.Fails(WorkFilterMapper.FromQuery(null, $"{id},{id}", null), "filter.disciplines_duplicate", "a discipline named twice");
        Check.Fails(WorkFilterMapper.FromQuery(null, null, $"{id},{id}"), "filter.tags_duplicate", "a tag named twice");

        Check.Fails(ThemeBuilder.Font(new FontDto("Geist", "Cursive")), "font.fallback", "a font's fallback");
        Check.Fails(ThemeBuilder.Motion(new MotionTokensDto(120, 200, 320, "Standard", "Wild")),
            "motion.intensity", "a theme's motion intensity");

        Check.Fails(await new ReplacePortfolioExperienceHandler(w.Portfolios, w.Uow, w.Versions, w.Preconditions, w.Clock)
                .Handle(new ReplacePortfolioExperienceCommand(owner, portfolioId, new[]
                {
                    new ExperienceDto("Engineer", "Folio", new DateOnly(2020, 1, 1), null, "Moonlighting", null, Array.Empty<string>(), null)
                }), default),
            "experience.type", "a kind of employment");
        Check.Fails(await new UpdatePortfolioProfileHandler(w.Portfolios, w.Uow, w.Versions, w.Preconditions, w.Clock)
                .Handle(new UpdatePortfolioProfileCommand(owner, portfolioId, "Onise", null, null, null, null, "Sometimes", null), default),
            "profile.availability", "an availability");
        Check.Fails(await new UpdatePortfolioContactHandler(w.Portfolios, w.Uow, w.Versions, w.Preconditions, w.Clock)
                .Handle(new UpdatePortfolioContactCommand(owner, portfolioId, "onise@example.com", null, null,
                    new[] { new SocialLinkDto("MySpace", null, "https://example.com") }), default),
            "social.kind", "a social network");
        Check.Fails(await new ReplacePortfolioSectionsHandler(w.Portfolios, w.Uow, w.Versions, w.Preconditions, w.Clock)
                .Handle(new ReplacePortfolioSectionsCommand(owner, portfolioId, new[] { new SectionDto("Guestbook", "guestbook", 0, true, null) }), default),
            "section.kind", "a section kind");
        Check.Fails(await new ReplacePortfolioSkillsHandler(w.Portfolios, w.Uow, w.Versions, w.Preconditions, w.Clock)
                .Handle(new ReplacePortfolioSkillsCommand(owner, portfolioId, new[] { new SkillDto(Guid.NewGuid(), null, "Tertiary", null, null) }), default),
            "skill.tier", "a skill's tier");
        Check.Fails(await new ReplacePortfolioSkillsHandler(w.Portfolios, w.Uow, w.Versions, w.Preconditions, w.Clock)
                .Handle(new ReplacePortfolioSkillsCommand(owner, portfolioId, new[] { new SkillDto(Guid.NewGuid(), null, "Primary", "Wizard", null) }), default),
            "skill.level", "a skill's level");
        Check.Fails(await new ListFeedbackHandler(w.Feedback, w.Portfolios, w.Work)
                .Handle(new ListFeedbackQuery(owner, portfolioId, "Lost", null, null), default),
            "feedback.status", "a moderation status to list by");
        Check.Fails(await new CreateShareLinkHandler(w.Portfolios, w.Links, w.Disciplines, w.Work, w.Uow, w.Clock)
                .Handle(new CreateShareLinkCommand(owner, portfolioId, "Facets", w.Clock.UtcNow.AddDays(7), Array.Empty<Guid>(),
                    null, "Recruiter", Facets: new[] { "Opera" }), default),
            "sharelink.facet", "a facet a link is about");
        Check.Fails(await new SuppressAddressHandler(new NoSuppressions(), w.Users, w.Uow, w.Clock)
                .Handle(new SuppressAddressCommand(owner, "someone@example.com", "Bored", null), default),
            "suppression.reason", "why an address was stopped");

        var notices = new SetNotificationPreferenceHandler(new NoSettings(), w.Portfolios, w.Uow);
        Check.Fails(await notices.Handle(new SetNotificationPreferenceCommand(owner, portfolioId, "Birthday", new[] { "Email" }, null, null, "Normal"), default),
            "notification.kind", "a kind of notice");
        Check.Fails(await notices.Handle(new SetNotificationPreferenceCommand(owner, portfolioId, "NewFeedback", new[] { "Email" }, null, null, "Urgentest"), default),
            "notification.urgency", "an urgency");
    }

    /// <summary>A portfolio with no notification settings yet, which the handler makes on first write.</summary>
    private sealed class NoSettings : INotificationSettingsRepository
    {
        public Task<NotificationSettings?> ForPortfolio(PortfolioId portfolioId, CancellationToken ct) =>
            Task.FromResult<NotificationSettings?>(null);

        public void Add(NotificationSettings settings) { }
    }

    /// <summary>A provider that cannot say which version it holds, which the in-memory one never is.</summary>
    private sealed class NoVersions : IEntityVersions
    {
        public Task<string?> Current(EntityKind kind, Guid id, CancellationToken ct) => Task.FromResult<string?>(null);

        public string? Of(object aggregate) => null;
    }

    private sealed class NoSuppressions : IEmailSuppressionRepository
    {
        public Task<EmailSuppression?> ByAddress(string address, CancellationToken ct) => Task.FromResult<EmailSuppression?>(null);

        public Task<IReadOnlyList<EmailSuppression>> List(CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<EmailSuppression>>(Array.Empty<EmailSuppression>());

        public void Add(EmailSuppression suppression) { }
    }

    private sealed class ScriptedDeliverability : IEmailDeliverability
    {
        public bool Receives { get; set; } = true;

        public Task<Result<bool>> CanReceive(string address, CancellationToken ct) => Task.FromResult(Result<bool>.Ok(Receives));
    }

    private sealed class EmailRecorder : INotificationSender, IOptionalSender
    {
        public int Sent { get; private set; }

        public bool Configured { get; init; } = true;

        public bool IsConfigured => Configured;

        public Channel Channel => Channel.Email;

        public string? LastBody { get; private set; }

        public Task<Result> Send(string address, string subject, string body, CancellationToken ct)
        {
            Sent++;
            LastBody = body;
            return Task.FromResult(Result.Ok());
        }
    }

    /// <summary>
    /// A ceremony that verifies whatever it is given but finds no account behind the credential:
    /// the handler, not the ceremony, is what must then refuse.
    /// </summary>
    private sealed class UnregisteredCeremony : IPasskeyCeremony
    {
        public Task<Result<CeremonyStart>> BeginRegistration(User user, CancellationToken ct) =>
            Task.FromResult(Result<CeremonyStart>.Ok(new CeremonyStart(Guid.NewGuid(), "{}")));

        public Task<Result<RegisteredCredential>> CompleteRegistration(Guid handle, string responseJson, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<Result<CeremonyStart>> BeginAuthentication(CancellationToken ct) =>
            Task.FromResult(Result<CeremonyStart>.Ok(new CeremonyStart(Guid.NewGuid(), "{}")));

        public async Task<Result<VerifiedAssertion>> CompleteAuthentication(
            Guid handle, string responseJson, Func<byte[], Task<(User? User, Passkey? Passkey)>> lookup, CancellationToken ct)
        {
            var credential = new byte[] { 1, 2, 3 };
            await lookup(credential);
            return Result<VerifiedAssertion>.Ok(new VerifiedAssertion(credential, 1));
        }
    }
}
