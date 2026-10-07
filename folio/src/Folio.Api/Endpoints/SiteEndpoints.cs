using Folio.Api.Common;
using Folio.Api.Infrastructure;
using Folio.Api.Requests;
using Folio.Application.Abstractions;
using Folio.Application.Contracts;
using Folio.Application.Media;
using Folio.Application.Notifications;
using Folio.Application.Site;

namespace Folio.Api.Endpoints;

/// <summary>
/// The management layer: what the site is called, its standing pages, its redirects, its saved
/// composition, and the owner's filing of their own media library. None of this is content, and
/// without it the owner could not change the site's name without a deploy.
/// </summary>
public static class SiteEndpoints
{
    public static IEndpointRouteBuilder MapSiteEndpoints(this IEndpointRouteBuilder app)
    {
        var settings = app.MapGroup("/api/v1/portfolios/{portfolioId:guid}/site")
            .WithTags("Site").WithFolioProblems();

        settings.MapGet("/", (Guid portfolioId, ICurrentUser user,
                IQueryHandler<GetSiteSettingsQuery, SiteSettingsDto> h, CancellationToken ct) =>
            user.Guarded(actor => h.Ask(new GetSiteSettingsQuery(actor, portfolioId), ct)))
            .WithName("GetSiteSettings")
            .Produces<SiteSettingsDto>(StatusCodes.Status200OK)
            .WithSummary("Answers with defaults before anything has been saved, rather than 404.");

        settings.MapPut("/", (Guid portfolioId, SiteSettingsRequest r, ICurrentUser user,
                ICommandHandler<UpdateSiteSettingsCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new UpdateSiteSettingsCommand(
                actor, portfolioId, r.SiteName, r.DefaultMetaTitle, r.DefaultMetaDescription,
                r.DefaultOgImageId, r.FaviconId, r.Robots ?? "Allow", r.IndexingEnabled,
                r.CanonicalHost, r.TimeZone ?? "UTC", r.AssistantEnabled), ct)))
            .WithName("UpdateSiteSettings")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("IndexingEnabled is a kill switch, separate from the robots policy.");

        // What a visitor's page honours of the settings: the favicon, the robots policy and the
        // indexing switch, the canonical host, the assistant's switch. Cached like every public read.
        app.MapGet("/api/v1/public/portfolios/{portfolioSlug}/site", async (string portfolioSlug, HttpContext http,
                IQueryHandler<GetPublicSiteQuery, PublicSiteDto> h, CancellationToken ct) =>
            CachedResults.Public(http, await h.Handle(new GetPublicSiteQuery(portfolioSlug), ct)))
            .WithTags("Site (public)")
            .WithFolioProblems(ownerOnly: false)
            .WithName("GetPublicSite")
            .Produces<PublicSiteDto>(StatusCodes.Status200OK)
            .WithSummary("The settings a public page honours. The owner's time zone stays out.");

        // Pages are read publicly. A privacy notice nobody can read is not a privacy notice.
        var publicPages = app.MapGroup("/api/v1/public/portfolios/{portfolioSlug}/pages")
            .WithTags("Pages (public)").WithFolioProblems(ownerOnly: false)
            .CacheOutput(Folio.Api.Caching.NegativeCachePolicy.PolicyName);

        publicPages.MapGet("/", async (string portfolioSlug, string? lang, HttpContext http,
                IQueryHandler<ListPagesQuery, IReadOnlyList<PageSummaryDto>> h, CancellationToken ct) =>
            CachedResults.Public(http, await h.Handle(new ListPagesQuery(portfolioSlug, lang), ct)))
            .WithName("ListPages")
            .Produces<IReadOnlyList<PageSummaryDto>>(StatusCodes.Status200OK);

        publicPages.MapGet("/{pageSlug}", async (string portfolioSlug, string pageSlug, string? lang, HttpContext http,
                IQueryHandler<GetPageQuery, PageDto> h, CancellationToken ct) =>
            CachedResults.Public(http, await h.Handle(new GetPageQuery(portfolioSlug, pageSlug, lang), ct)))
            .WithName("GetPage")
            .Produces<PageDto>(StatusCodes.Status200OK)
            .WithSummary("A draft page answers not-found: to a visitor it does not exist.");

        var pages = app.MapGroup("/api/v1/portfolios/{portfolioId:guid}/pages")
            .WithTags("Pages").WithFolioProblems();

        pages.MapPost("/", async (Guid portfolioId, PageRequest r, ICurrentUser user,
            ICommandHandler<CreatePageCommand, Guid> h, CancellationToken ct) =>
        {
            if (!user.TryActor(out var actor, out var deny)) return deny!;
            return ApiResults.Created(
                await h.Handle(new CreatePageCommand(actor, portfolioId, r.Kind, r.Slug, r.Title,
                    r.ShowInFooter, r.Order, r.ShowInHeader), ct),
                id => $"/api/v1/pages/{id}");
        }).WithName("CreatePage")
        .Produces<Guid>(StatusCodes.Status201Created);

        // The owner's list: drafts included, in their order, each whole.
        pages.MapGet("/", (Guid portfolioId, ICurrentUser user,
                IQueryHandler<ListOwnerPagesQuery, IReadOnlyList<PageDto>> h, CancellationToken ct) =>
            user.Guarded(actor => h.Ask(new ListOwnerPagesQuery(actor, portfolioId), ct)))
            .WithName("ListOwnerPages")
            .Produces<IReadOnlyList<PageDto>>(StatusCodes.Status200OK)
            .WithSummary("Every page, drafts included, in the owner's order.");

        var page = app.MapGroup("/api/v1/pages/{pageId:guid}").WithTags("Pages").WithFolioProblems();

        page.MapGet("/", (Guid pageId, ICurrentUser user,
                IQueryHandler<ReadPageQuery, PageDto> h, CancellationToken ct) =>
            user.Guarded(actor => h.Ask(new ReadPageQuery(actor, pageId), ct)))
            .WithName("ReadPage")
            .Produces<PageDto>(StatusCodes.Status200OK)
            .EmitsVersion(EntityKind.Page, "pageId")
            .WithSummary("One page, whatever its state, with its version in the ETag the update's If-Match echoes.");

        page.MapGet("/translations", (Guid pageId, ICurrentUser user,
                IQueryHandler<ListPageTranslationsQuery, IReadOnlyList<PageTranslationDto>> h, CancellationToken ct) =>
            user.Guarded(actor => h.Ask(new ListPageTranslationsQuery(actor, pageId), ct)))
            .WithName("ListPageTranslations")
            .Produces<IReadOnlyList<PageTranslationDto>>(StatusCodes.Status200OK)
            .WithSummary("The translations the page has, each with its title and blocks.");

        page.MapPut("/", (Guid pageId, UpdatePageRequest r, ICurrentUser user,
                ICommandHandler<UpdatePageCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new UpdatePageCommand(
                actor, pageId, r.Title, r.Slug, r.Order, r.ShowInFooter,
                r.MetaTitle, r.MetaDescription, OgImageId: r.OgImageId, ShowInHeader: r.ShowInHeader), ct)))
            .WithName("UpdatePage")
            .Produces(StatusCodes.Status204NoContent)
            .RequiresIfMatch(EntityKind.Page, "pageId");

        // SPEC 19: a page in another language, title and blocks together.
        page.MapPut("/translations/{language}", (Guid pageId, string language, PageTranslationRequest r,
                ICurrentUser user, ICommandHandler<SetPageTranslationCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new SetPageTranslationCommand(
                actor, pageId, language, r.Title, r.Blocks ?? Array.Empty<Folio.Application.Contracts.BlockDto>()), ct)))
            .WithName("SetPageTranslation")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("Upsert: translating again replaces the previous version. The portfolio's own language is refused.");

        page.MapDelete("/translations/{language}", (Guid pageId, string language, ICurrentUser user,
                ICommandHandler<RemovePageTranslationCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new RemovePageTranslationCommand(actor, pageId, language), ct)))
            .WithName("RemovePageTranslation")
            .Produces(StatusCodes.Status204NoContent);

        page.MapPut("/blocks", (Guid pageId, PageBlocksRequest r, ICurrentUser user,
                ICommandHandler<ReplacePageBlocksCommand, int> h, CancellationToken ct) =>
            user.Guarded(actor => h.Send(new ReplacePageBlocksCommand(
                actor, pageId, r.Blocks ?? Array.Empty<BlockDto>()), ct)))
            .WithName("ReplacePageBlocks")
            .Produces<int>(StatusCodes.Status200OK)
            .WithSummary("The same eight block types a case study uses; order comes from position.");

        page.MapPost("/publish", (Guid pageId, ICurrentUser user,
                ICommandHandler<PublishPageCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new PublishPageCommand(actor, pageId), ct)))
            .WithName("PublishPage")
            .Produces(StatusCodes.Status204NoContent);

        page.MapPost("/unpublish", (Guid pageId, ICurrentUser user,
                ICommandHandler<UnpublishPageCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new UnpublishPageCommand(actor, pageId), ct)))
            .WithName("UnpublishPage")
            .Produces(StatusCodes.Status204NoContent);

        page.MapDelete("/", (Guid pageId, ICurrentUser user,
                ICommandHandler<DeletePageCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new DeletePageCommand(actor, pageId), ct)))
            .WithName("DeletePage")
            .Produces(StatusCodes.Status204NoContent);

        var redirects = app.MapGroup("/api/v1/portfolios/{portfolioId:guid}/redirects")
            .WithTags("Site").WithFolioProblems();

        redirects.MapGet("/", (Guid portfolioId, ICurrentUser user,
                IQueryHandler<ListRedirectsQuery, IReadOnlyList<RedirectDto>> h, CancellationToken ct) =>
            user.Guarded(actor => h.Ask(new ListRedirectsQuery(actor, portfolioId), ct)))
            .WithName("ListRedirects")
            .Produces<IReadOnlyList<RedirectDto>>(StatusCodes.Status200OK)
            .WithSummary("Least used first: the list exists to be pruned.");

        redirects.MapGet("/system", (Guid portfolioId, ICurrentUser user,
                IQueryHandler<ListSystemRedirectsQuery, IReadOnlyList<SystemRedirectDto>> h, CancellationToken ct) =>
            user.Guarded(actor => h.Ask(new ListSystemRedirectsQuery(actor, portfolioId), ct)))
            .WithName("ListSystemRedirects")
            .Produces<IReadOnlyList<SystemRedirectDto>>(StatusCodes.Status200OK)
            .WithSummary("The redirects slug changes wrote - read-only, newest first. Owner redirects are the list above.");

        redirects.MapPost("/", async (Guid portfolioId, RedirectRequest r, ICurrentUser user,
            ICommandHandler<CreateRedirectCommand, Guid> h, CancellationToken ct) =>
        {
            if (!user.TryActor(out var actor, out var deny)) return deny!;
            return ApiResults.Created(
                await h.Handle(new CreateRedirectCommand(actor, portfolioId, r.FromPath, r.ToPath,
                    r.StatusCode == 0 ? 301 : r.StatusCode), ct),
                id => $"/api/v1/redirects/{id}");
        }).WithName("CreateRedirect")
        .Produces<Guid>(StatusCodes.Status201Created);

        var redirect = app.MapGroup("/api/v1/redirects/{redirectId:guid}")
            .WithTags("Site").WithFolioProblems();

        redirect.MapPut("/", (Guid redirectId, RedirectRequest r, ICurrentUser user,
                ICommandHandler<UpdateRedirectCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new UpdateRedirectCommand(
                actor, redirectId, r.ToPath, r.StatusCode == 0 ? 301 : r.StatusCode), ct)))
            .WithName("UpdateRedirect")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("The source path is fixed: changing it is a new redirect, not an edit.");

        redirect.MapDelete("/", (Guid redirectId, ICurrentUser user,
                ICommandHandler<DeleteRedirectCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new DeleteRedirectCommand(actor, redirectId), ct)))
            .WithName("DeleteRedirect")
            .Produces(StatusCodes.Status204NoContent);

        // Public, and deliberately not cached: the whole point of the call is that it counts.
        app.MapGet("/api/v1/public/portfolios/{portfolioSlug}/redirects/resolve",
                (string portfolioSlug, string from,
                    IQueryHandler<ResolveRedirectQuery, RedirectDto> h, CancellationToken ct) =>
            h.Ask(new ResolveRedirectQuery(portfolioSlug, from), ct))
            .WithTags("Site (public)").WithFolioProblems(ownerOnly: false)
            .WithName("ResolveRedirect")
            .Produces<RedirectDto>(StatusCodes.Status200OK)
            .WithSummary("Asked on a miss. Answers where to go, and counts the hit while doing it.");

        var presets = app.MapGroup("/api/v1/portfolios/{portfolioId:guid}/presets")
            .WithTags("Site").WithFolioProblems();

        presets.MapGet("/", (Guid portfolioId, ICurrentUser user,
                IQueryHandler<ListSpecPresetsQuery, IReadOnlyList<SpecPresetDto>> h, CancellationToken ct) =>
            user.Guarded(actor => h.Ask(new ListSpecPresetsQuery(actor, portfolioId), ct)))
            .WithName("ListSpecPresets")
            .Produces<IReadOnlyList<SpecPresetDto>>(StatusCodes.Status200OK);

        presets.MapPost("/", async (Guid portfolioId, SpecPresetRequest r, ICurrentUser user,
            ICommandHandler<CreateSpecPresetCommand, Guid> h, CancellationToken ct) =>
        {
            if (!user.TryActor(out var actor, out var deny)) return deny!;
            return ApiResults.Created(
                await h.Handle(new CreateSpecPresetCommand(actor, portfolioId, r.Name, r.Kind, r.Spec), ct),
                id => $"/api/v1/presets/{id}");
        })
            .WithName("CreateSpecPreset")
            .Produces<Guid>(StatusCodes.Status201Created)
            .WithSummary("Applying a preset copies its values, so deleting one cannot break a section.");

        var preset = app.MapGroup("/api/v1/presets/{presetId:guid}").WithTags("Site").WithFolioProblems();

        preset.MapPut("/", (Guid presetId, SpecPresetRequest r, ICurrentUser user,
                ICommandHandler<UpdateSpecPresetCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new UpdateSpecPresetCommand(
                actor, presetId, r.Name, r.Spec), ct)))
            .WithName("UpdateSpecPreset")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("The kind is fixed: a layout preset that became a motion preset would carry "
                         + "a payload nothing on the other side could read.");

        preset.MapDelete("/", (Guid presetId, ICurrentUser user,
                ICommandHandler<DeleteSpecPresetCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new DeleteSpecPresetCommand(actor, presetId), ct)))
            .WithName("DeleteSpecPreset")
            .Produces(StatusCodes.Status204NoContent);

        var notifications = app.MapGroup("/api/v1/portfolios/{portfolioId:guid}/notifications")
            .WithTags("Notifications").WithFolioProblems();

        notifications.MapGet("/", (Guid portfolioId, ICurrentUser user,
                IQueryHandler<GetNotificationSettingsQuery, NotificationSettingsDto> h, CancellationToken ct) =>
            user.Guarded(actor => h.Ask(new GetNotificationSettingsQuery(actor, portfolioId), ct)))
            .WithName("GetNotificationSettings")
            .Produces<NotificationSettingsDto>(StatusCodes.Status200OK)
            .WithSummary("Answers with an empty set before anything is configured, rather than 404.");

        notifications.MapPut("/{kind}", (Guid portfolioId, string kind, NotificationPreferenceRequest r,
                ICurrentUser user,
                ICommandHandler<SetNotificationPreferenceCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new SetNotificationPreferenceCommand(
                actor, portfolioId, kind, r.Channels ?? Array.Empty<string>(),
                r.QuietFrom, r.QuietTo, r.MinimumUrgency ?? "Normal"), ct)))
            .WithName("SetNotificationPreference")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("One rule per kind. High urgency ignores quiet hours by design.");

        notifications.MapDelete("/{kind}", (Guid portfolioId, string kind, ICurrentUser user,
                ICommandHandler<RemoveNotificationPreferenceCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(
                new RemoveNotificationPreferenceCommand(actor, portfolioId, kind), ct)))
            .WithName("RemoveNotificationPreference")
            .Produces(StatusCodes.Status204NoContent);

        // Sent now and answered now, so "does this reach me" is settled on the settings screen
        // rather than by the first real notice that never arrives.
        notifications.MapPost("/test", (Guid portfolioId, TestNotificationRequest r, ICurrentUser user,
                ICommandHandler<SendTestNotificationCommand, TestNotificationDto> h, CancellationToken ct) =>
            user.Guarded(actor => h.Send(new SendTestNotificationCommand(actor, portfolioId, r.Channel), ct)))
            .WithName("SendTestNotification")
            .Produces<TestNotificationDto>(StatusCodes.Status200OK)
            .WithSummary("channel = Telegram | Email | Sms | WebPush. Refused per channel when the server lacks "
                         + "it, or the portfolio has nowhere to send on it.");

        notifications.MapPut("/telegram", (Guid portfolioId, TelegramRequest r, ICurrentUser user,
                ICommandHandler<ConnectTelegramCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(
                new ConnectTelegramCommand(actor, portfolioId, r.ChatId), ct)))
            .WithName("ConnectTelegram")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("Until this is set, Telegram is dropped from routing rather than attempted.");

        notifications.MapDelete("/telegram", (Guid portfolioId, ICurrentUser user,
                ICommandHandler<DisconnectTelegramCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(
                new DisconnectTelegramCommand(actor, portfolioId), ct)))
            .WithName("DisconnectTelegram")
            .Produces(StatusCodes.Status204NoContent);

        // The two addresses the other two channels never had. SMS and web push could be chosen
        // on the settings page from the day it existed and were dropped on every notice with a
        // warning about an address nothing could set.
        notifications.MapPut("/phone", (Guid portfolioId, PhoneNumberRequest r, ICurrentUser user,
                ICommandHandler<SetPhoneNumberCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(
                new SetPhoneNumberCommand(actor, portfolioId, r.PhoneNumber), ct)))
            .WithName("SetNotificationPhone")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("E.164. Until this is set, SMS is dropped from routing rather than attempted.");

        notifications.MapDelete("/phone", (Guid portfolioId, ICurrentUser user,
                ICommandHandler<ClearPhoneNumberCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new ClearPhoneNumberCommand(actor, portfolioId), ct)))
            .WithName("ClearNotificationPhone")
            .Produces(StatusCodes.Status204NoContent);

        notifications.MapPost("/push-subscriptions", async (Guid portfolioId, PushSubscriptionRequest r,
            ICurrentUser user, ICommandHandler<AddPushSubscriptionCommand, Guid> h, CancellationToken ct) =>
        {
            if (!user.TryActor(out var actor, out var deny)) return deny!;

            return ApiResults.Created(
                await h.Handle(new AddPushSubscriptionCommand(actor, portfolioId, r.Endpoint, r.P256dh, r.Auth), ct),
                id => $"/api/v1/portfolios/{portfolioId}/notifications/push-subscriptions/{id}");
        })
            .WithName("AddPushSubscription")
            .Produces<Guid>(StatusCodes.Status201Created)
            .WithSummary("A browser's PushSubscription: the endpoint and its two keys. The same "
                         + "endpoint again replaces the keys and answers with the same id.");

        notifications.MapDelete("/push-subscriptions/{subscriptionId:guid}", (Guid portfolioId, Guid subscriptionId,
                ICurrentUser user, ICommandHandler<RemovePushSubscriptionCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(
                new RemovePushSubscriptionCommand(actor, portfolioId, subscriptionId), ct)))
            .WithName("RemovePushSubscription")
            .Produces(StatusCodes.Status204NoContent);

        var collections = app.MapGroup("/api/v1/media/collections").WithTags("Media").WithFolioProblems();

        collections.MapGet("/", (ICurrentUser user,
                IQueryHandler<ListMediaCollectionsQuery, IReadOnlyList<MediaCollectionDto>> h,
                CancellationToken ct) =>
            user.Guarded(actor => h.Ask(new ListMediaCollectionsQuery(actor), ct)))
            .WithName("ListMediaCollections")
            .Produces<IReadOnlyList<MediaCollectionDto>>(StatusCodes.Status200OK);

        collections.MapPost("/", async (MediaCollectionRequest r, ICurrentUser user,
            ICommandHandler<CreateMediaCollectionCommand, Guid> h, CancellationToken ct) =>
        {
            if (!user.TryActor(out var actor, out var deny)) return deny!;
            return ApiResults.Created(
                await h.Handle(new CreateMediaCollectionCommand(actor, r.Name, r.Kind, r.WorkItemId), ct),
                id => $"/api/v1/media/collections/{id}");
        })
            .WithName("CreateMediaCollection")
            .Produces<Guid>(StatusCodes.Status201Created)
            .WithSummary("A board names the work item it belongs to; the other kinds do not.");

        var collection = app.MapGroup("/api/v1/media/collections/{collectionId:guid}")
            .WithTags("Media").WithFolioProblems();

        collection.MapPut("/", (Guid collectionId, MediaCollectionRequest r, ICurrentUser user,
                ICommandHandler<RenameMediaCollectionCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(
                new RenameMediaCollectionCommand(actor, collectionId, r.Name), ct)))
            .WithName("RenameMediaCollection")
            .Produces(StatusCodes.Status204NoContent);

        collection.MapPut("/items", (Guid collectionId, CollectionItemsRequest r, ICurrentUser user,
                ICommandHandler<ReplaceCollectionItemsCommand, int> h, CancellationToken ct) =>
            user.Guarded(actor => h.Send(new ReplaceCollectionItemsCommand(
                actor, collectionId, r.MediaIds ?? Array.Empty<Guid>()), ct)))
            .WithName("ReplaceCollectionItems")
            .Produces<int>(StatusCodes.Status200OK)
            .WithSummary("Order comes from position, so reordering a board is a re-send of the list.");

        collection.MapDelete("/", (Guid collectionId, ICurrentUser user,
                ICommandHandler<DeleteMediaCollectionCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(
                new DeleteMediaCollectionCommand(actor, collectionId), ct)))
            .WithName("DeleteMediaCollection")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("Deleting the folder does not delete the images.");

        return app;
    }
}
