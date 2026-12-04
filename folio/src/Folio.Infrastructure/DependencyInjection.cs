using Folio.Application.Abstractions;
using Folio.Domain.Common;
using Folio.Infrastructure.Audit;
using Folio.Infrastructure.Idempotency;
using Folio.Infrastructure.Media;
using Folio.Infrastructure.Outbox;
using Folio.Infrastructure.Persistence;
using Folio.Infrastructure.Persistence.Projections;
using Folio.Infrastructure.Persistence.Repositories;
using Folio.Infrastructure.Resilience;
using Folio.Infrastructure.Search;
using Folio.Infrastructure.Security;
using Folio.Infrastructure.Seo;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Folio.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddFolioInfrastructure(
        this IServiceCollection services,
        Action<DbContextOptionsBuilder> configureDb,
        IConfiguration? configuration = null)
    {
        services.AddSingleton<OutboxSaveChangesInterceptor>();
        services.AddScoped<AuditSaveChangesInterceptor>();
        services.AddSingleton<ConcurrencyStampInterceptor>();
        services.AddSingleton<ProjectionSyncInterceptor>();
        services.AddScoped<TimestampInterceptor>();
        services.AddSingleton<IDateTimeProvider, SystemDateTimeProvider>();

        services.AddDbContext<FolioDbContext>((sp, options) =>
        {
            options.AddInterceptors(
                sp.GetRequiredService<ConcurrencyStampInterceptor>(),
                sp.GetRequiredService<OutboxSaveChangesInterceptor>(),
                sp.GetRequiredService<ProjectionSyncInterceptor>(),
                sp.GetRequiredService<TimestampInterceptor>(),
                sp.GetRequiredService<AuditSaveChangesInterceptor>(),

                // Always registered, and inert until somebody calls Begin(). ARCHITECTURE 06:
                // a budget is only a budget when it is a test.
                sp.GetRequiredService<QueryCountingInterceptor>());
            configureDb(options);
        });

        services.AddSingleton<QueryCountingInterceptor>();
        services.AddScoped<IUnitOfWork, EfUnitOfWork>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IPortfolioRepository, PortfolioRepository>();
        services.AddScoped<IWorkItemRepository, WorkItemRepository>();
        services.AddScoped<IFeedbackRepository, FeedbackRepository>();
        services.AddScoped<IShareLinkRepository, ShareLinkRepository>();
        services.AddScoped<IPresentationProfileRepository, PresentationProfileRepository>();
        services.AddScoped<IMediaAssetRepository, MediaAssetRepository>();
        services.AddScoped<ITechnologyRepository, TechnologyRepository>();
        services.AddScoped<IDisciplineRepository, DisciplineRepository>();
        services.AddScoped<IThreadRepository, ThreadRepository>();
        services.AddScoped<IContentSnapshotRepository, ContentSnapshotRepository>();
        services.AddScoped<ISiteSettingsRepository, SiteSettingsRepository>();
        services.AddScoped<IPageRepository, PageRepository>();
        services.AddScoped<IRedirectRepository, RedirectRepository>();
        services.AddScoped<ISpecPresetRepository, SpecPresetRepository>();
        services.AddScoped<IMediaCollectionRepository, MediaCollectionRepository>();
        services.AddScoped<IMediaUploadRepository, MediaUploadRepository>();
        services.AddScoped<IConversationRepository, ConversationRepository>();
        services.AddScoped<ISignInSessionRepository, SignInSessionRepository>();
        // "Last seen" noted by the request in memory and written by a background pass, so using a
        // session costs the request nothing (ISessionActivity).
        services.AddSingleton<Security.SessionActivity>();
        services.AddSingleton<ISessionActivity>(sp => sp.GetRequiredService<Security.SessionActivity>());
        services.AddScoped<INotificationSettingsRepository, NotificationSettingsRepository>();

        // SPEC 5's first real subscriber: new feedback reaches whichever channels the owner
        // asked for, with the routing decided by the aggregate rather than repeated here.
        services.AddScoped<IOutboxMessageHandler, Notifications.FeedbackNotificationHandler>();

        // ARCHITECTURE 19 T11. The link is sent to one named person, so its being opened is the
        // most informative thing that happens on this site - and until now the event was raised,
        // written to the outbox, and dispatched to nobody.
        services.AddScoped<IOutboxMessageHandler, Notifications.ShareLinkOpenedNotificationHandler>();
        services.AddScoped<IOutboxMessageHandler, Notifications.CvRequestedNotificationHandler>();

        // Not routed through the notification preferences like the two above: a password reset is
        // addressed to the account holder, and nobody opts out of being able to get back into
        // their own account.
        // The site's address for links in messages: the canonical host, else the configured frontend origin.
        services.AddSingleton(sp => new Notifications.PublicOrigin(sp.GetService<Microsoft.Extensions.Configuration.IConfiguration>()));
        services.AddScoped<IOutboxMessageHandler, Notifications.PasswordResetEmailHandler>();

        // The last event that was raised with nothing listening. A welcome note, sent through the
        // same sender as the reset mail and quiet when SMTP is absent.
        services.AddScoped<IOutboxMessageHandler, Notifications.WelcomeEmailHandler>();
        services.AddScoped<IOutboxMessageHandler, Notifications.FeedbackAnswerEmailHandler>();
        services.AddScoped<IOutboxMessageHandler, Notifications.LinkRottedNotificationHandler>();

        // SPEC 4: visitor intelligence. The weights and the threshold come from the Visits
        // section; the live stream is one in-process channel per open dashboard; the aggregate
        // raises HighIntentVisitor once per session and this is what hears it.
        services.AddScoped<IVisitSessionRepository, Visits.VisitSessionRepository>();
        services.AddScoped<IVisitRollupRepository, Visits.VisitRollupRepository>();
        services.AddSingleton<IEngagementPolicy, Visits.ConfiguredEngagementPolicy>();
        services.AddSingleton<IVisitStream, Visits.VisitStream>();
        services.AddScoped<IOutboxMessageHandler, Notifications.HighIntentVisitorNotificationHandler>();
        // The last three of SPEC 5's seven kinds. A conversation raises the handoff, the ops
        // webhook writes the build failure, and the visitor module will raise the high-intent
        // event; each had a handler-shaped hole and an allowance saying so.
        services.AddScoped<IOutboxMessageHandler, Notifications.ChatHandoffNotificationHandler>();
        services.AddScoped<IOutboxMessageHandler, Notifications.BuildFailedNotificationHandler>();
        // Sign-ins from a new device: through the owner's preferences, or straight to a helper's
        // inbox when the account owns no portfolio to have preferences on.
        services.AddScoped<IOutboxMessageHandler, Notifications.NewDeviceSignInNotificationHandler>();
        services.AddScoped<IOutboxMessageHandler, Notifications.NewDeviceSignInEmailHandler>();
        // An address is moved only once a link sent there is opened, and the old one is told.
        services.AddScoped<IOutboxMessageHandler, Notifications.EmailConfirmationEmailHandler>();
        services.AddScoped<IOutboxMessageHandler, Notifications.EmailChangedEmailHandler>();
        services.AddScoped<Notifications.BuildFailureReporter>();
        // SPEC 10.5: publish → OG image. A page that names no picture gets one drawn.
        services.AddScoped<IOutboxMessageHandler, Seo.WorkItemOpenGraphCard>();
        services.AddScoped<IOutboxMessageHandler, Seo.PortfolioOpenGraphCard>();
        // And a piece deleted for good takes the card drawn for it along (nothing else uses it).
        services.AddScoped<IOutboxMessageHandler, Seo.WorkItemDeletedCardCleanup>();
        // SPEC 9: retry with jitter, a circuit breaker and a timeout on every outbound call.
        // Applied to the client rather than written into each sender, so a new integration
        // inherits it instead of having to remember it.
        services.AddHttpClient<ISearchEnginePing, Seo.IndexNowPing>().AddFolioResilience();

        // The only outbound request this system makes to an address a user typed, which is why it
        // is one implementation with one guard rather than a call from wherever it is needed.
        services.AddHttpClient<ILinkProbe, Seo.HttpLinkProbe>().AddFolioResilience();

        // ARCHITECTURE 14. Shares the assistant's model configuration rather than adding a
        // second key: there is one model for this deployment or there is none.
        services.AddHttpClient<IAltTextSuggester, Media.ModelAltTextSuggester>().AddFolioResilience();

        // SPEC §3.5: the same model screens feedback, on the owner's button and - opted into -
        // on every submission. Without a key the moderator says so and the queue is a person's.
        if (!string.IsNullOrWhiteSpace(configuration?.GetSection("Model")["ApiKey"]))
            services.AddHttpClient<IFeedbackModerator, Moderation.ModelFeedbackModerator>().AddFolioResilience();
        else
            services.AddSingleton<IFeedbackModerator, Moderation.NoFeedbackModerator>();
        services.AddScoped<IOutboxMessageHandler, Moderation.FeedbackScreeningHandler>();

        // SPEC 16.3: the owner's copilot. The digest is due weekly through the outbox and goes by
        // the notice channel; reply drafts come from the model when there is one.
        services.AddScoped<IOutboxMessageHandler, Notifications.WeeklyDigestNotificationHandler>();
        services.AddHostedService<Copilot.WeeklyDigestJob>();
        if (!string.IsNullOrWhiteSpace(configuration?.GetSection("Model")["ApiKey"]))
            services.AddHttpClient<IReplyDrafter, Copilot.ModelReplyDrafter>().AddFolioResilience();
        else
            services.AddSingleton<IReplyDrafter, Copilot.NoReplyDrafter>();

        // SPEC §3.5: a CV in, a draft out. PdfPig reads the words; the model reads them into the
        // profile's shapes when there is one, and the headings and dates are read by rule when not.
        services.AddSingleton<IDocumentTextExtractor, Cv.PdfTextExtractor>();
        // SPEC §3.5: a repository address in, a draft of the piece out. Public repositories need
        // no key; GitHub:Token raises the limit and opens the owner's private ones.
        services.AddHttpClient<IRepositoryReader, Repositories.GitHubRepositoryReader>().AddFolioResilience();
        if (!string.IsNullOrWhiteSpace(configuration?.GetSection("Model")["ApiKey"]))
            services.AddHttpClient<ICvParser, Cv.ModelCvParser>().AddFolioResilience();
        else
            services.AddSingleton<ICvParser, Cv.NoCvParser>();
        // One Bot API client, two callers: the sender that carries a notice out and the webhook
        // processor that answers what the owner pressed under it.
        services.AddHttpClient<Notifications.ITelegramClient, Notifications.TelegramClient>().AddFolioResilience();
        services.AddScoped<INotificationSender, Notifications.TelegramSender>();
        services.AddScoped<Notifications.TelegramWebhookProcessor>();
        // The setup around the channels: the bot's name and webhook, the one-time link codes a
        // t.me link carries, and the no-secrets account of what the server can send on.
        services.AddScoped<ITelegramBot, Notifications.TelegramBot>();
        services.AddScoped<ITelegramLinkCodes, Notifications.TelegramLinkCodes>();
        services.AddScoped<IIntegrationStatus, Notifications.IntegrationStatus>();
        // SPEC 7.3: the challenge on public forms. Off without a secret, like every integration.
        services.AddHttpClient<ITurnstileVerifier, Security.TurnstileVerifier>().AddFolioResilience();

        // SPEC 6.1's last step: purge-by-tag at the edge. Off without a zone and a token.
        services.AddHttpClient<ICdnPurger, Caching.CloudflarePurger>().AddFolioResilience();
        services.AddHttpClient<INotificationSender, Notifications.SmsSender>().AddFolioResilience();
        services.AddHttpClient<INotificationSender, Notifications.WebPushSender>().AddFolioResilience();
        services.AddScoped<INotificationSender, Notifications.EmailSender>();
        services.AddScoped<IEmailDeliverability, Notifications.DnsEmailDeliverability>();
        services.AddScoped<IEmailSuppressionRepository, EmailSuppressionRepository>();
        services.AddScoped<IEntityVersions, EfEntityVersions>();

        // SPEC 6 layer 5, and SPEC 9's degradation rule with it: Redis is registered only when a
        // connection string exists, and TwoLayerCache runs on L1 alone when it does not - or
        // when Redis is there and then goes away mid-request.
        services.AddMemoryCache();
        services.AddSingleton<IFolioCache, Caching.TwoLayerCache>();
        services.AddSingleton<IFeatureFlags, Configuration.ConfigurationFeatureFlags>();

        // ARCHITECTURE 13.1: the portfolio proving its own engineering. Read from the running
        // assemblies rather than a generated file, so it cannot be the one stale thing on a page
        // whose whole argument is that everything here is checked.
        services.AddSingleton<Architecture.IWebHostPaths, Architecture.RepositoryPaths>();
        services.AddSingleton<IArchitectureReport, Architecture.AssemblyArchitectureReport>();

        // Retrieval today, a language model later. The conversation aggregate owns the rules
        // either way, so the swap changes the prose and none of the guarantees.
        // Retrieval always. The model is layered on top of it only when a key exists, so an
        // unconfigured deployment gets a plainer assistant rather than a broken one.
        services.AddScoped<Assistant.GroundedResponder>();
        services.AddScoped<IToolExecutor, Folio.Application.Assistant.Tools.ToolExecutor>();
        services.AddScoped<IBookingService, Assistant.NoBookingService>();
        services.AddSingleton<Assistant.AnswerCache>();
        services.AddSingleton<Assistant.ModelBudget>();

        if (!string.IsNullOrWhiteSpace(configuration?.GetSection("Model")["ApiKey"]))
        {
            services.AddHttpClient<IAssistantResponder, Assistant.ModelResponder>().AddFolioResilience();
        }
        else
        {
            services.AddScoped<IAssistantResponder>(sp => sp.GetRequiredService<Assistant.GroundedResponder>());
        }

        // WebAuthn. The library does the signature checking; PasskeyCeremony owns only where the
        // challenge lives and that a registration challenge cannot complete a sign-in.
        services.AddScoped<IPasskeyCeremony, Passkeys.PasskeyCeremony>();
        services.AddSingleton<Fido2NetLib.IFido2>(sp =>
        {
            var passkeys = sp.GetRequiredService<IOptions<Passkeys.PasskeyOptions>>().Value;

            return new Fido2NetLib.Fido2(new Fido2NetLib.Fido2Configuration
            {
                ServerDomain = passkeys.ServerDomain,
                ServerName = passkeys.ServerName,
                Origins = passkeys.Origins.ToHashSet(StringComparer.Ordinal),
            });
        });
        services.AddScoped<IWorkItemContentRestorer, Content.WorkItemContentRestorer>();
        services.AddScoped<IPortfolioContentRestorer, Content.PortfolioContentRestorer>();
        services.AddScoped<IThemeContentRestorer, Content.ThemeContentRestorer>();
        services.AddScoped<ISiteMapSource, Persistence.SiteMapSource>();
        services.AddScoped<IBinnedWorkItems, Persistence.Repositories.BinnedWorkItems>();
        services.AddScoped<IToolRepository, ToolRepository>();
        services.AddScoped<ITagRepository, TagRepository>();
        services.AddScoped<IAuditLogReader, AuditLogReader>();
        services.AddScoped<ISlugRedirectStore, SlugRedirectStore>();
        // SPEC §18: exact matches from SQL, then meaning from an in-memory cosine corpus - when
        // an Embeddings section exists. Without one the provider says so and search is the scan.
        services.AddScoped<SqlSearchIndex>();
        services.AddScoped<ISearchIndex, SemanticSearchIndex>();
        services.AddSingleton<EmbeddingCorpus>();
        services.AddSingleton<QueryEmbeddingCache>();
        services.AddSingleton<EmbeddingBudget>();
        services.AddScoped<CorpusBuilder>();
        services.AddScoped<IOutboxMessageHandler, PublishedCorpusRefresher>();
        services.AddScoped<IOutboxMessageHandler, UnpublishedCorpusRefresher>();
        services.AddScoped<IOutboxMessageHandler, ArchivedCorpusRefresher>();
        services.AddScoped<IOutboxMessageHandler, DeletedCorpusRefresher>();

        if (!string.IsNullOrWhiteSpace(configuration?.GetSection("Embeddings")["ApiKey"]))
            services.AddHttpClient<IEmbeddingProvider, ModelEmbeddingProvider>().AddFolioResilience();
        else
            services.AddSingleton<IEmbeddingProvider, NoEmbeddingProvider>();
        services.AddScoped<IReferenceGuard, ReferenceGuard>();
        services.AddScoped<IUsageReader, UsageReader>();
        services.AddScoped<IUsageCounter, UsageReader>();
        services.AddScoped<ITaxonomyMerger, TaxonomyMerger>();
        services.AddScoped<IPortfolioCascade, PortfolioCascade>();
        services.AddScoped<IOutboxReader, OutboxReader>();
        services.AddScoped<IOutboxRetry, OutboxRetry>();
        services.AddSingleton<IPasswordHasher, IdentityPasswordHasher>();
        services.AddSingleton<IMediaStorage, LocalMediaStorage>();
        services.AddSingleton(sp =>
            sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<MediaStorageOptions>>().Value.LibraryLimitMegabytes is { } mb and > 0
                ? new Folio.Application.Media.MediaLibraryLimit(mb * 1024 * 1024)
                : Folio.Application.Media.MediaLibraryLimit.None);
        services.AddSingleton<IUploadStaging, LocalUploadStaging>();

        // The first real outbox subscribers: slug changes become permanent redirects.
        services.AddScoped<IOutboxMessageHandler, PortfolioSlugChangedHandler>();
        services.AddScoped<IOutboxMessageHandler, WorkItemSlugChangedHandler>();

        if (configuration is not null)
        {
            services.Configure<OutboxOptions>(configuration.GetSection("Outbox"));
            services.Configure<Publishing.ScheduledPublishingOptions>(configuration.GetSection("ScheduledPublishing"));
            services.Configure<Seo.IndexNowOptions>(configuration.GetSection("IndexNow"));
            services.Configure<Seo.LinkRotOptions>(configuration.GetSection("LinkCheck"));
            services.Configure<MediaStorageOptions>(configuration.GetSection("Media"));
            services.Configure<IdempotencyOptions>(configuration.GetSection("Idempotency"));
            services.Configure<Notifications.TelegramOptions>(configuration.GetSection("Telegram"));
            services.Configure<Notifications.OpsOptions>(configuration.GetSection("Ops"));
            services.Configure<Passkeys.PasskeyOptions>(configuration.GetSection("Passkeys"));
            services.Configure<Notifications.EmailOptions>(configuration.GetSection("Email"));
            services.Configure<Notifications.SmsOptions>(configuration.GetSection("Sms"));
            services.Configure<Notifications.WebPushOptions>(configuration.GetSection("WebPush"));
            services.Configure<Caching.CacheOptions>(configuration.GetSection("Cache"));
            services.Configure<Assistant.ModelOptions>(configuration.GetSection("Model"));
            services.Configure<EmbeddingOptions>(configuration.GetSection("Embeddings"));
            services.Configure<Moderation.ModerationOptions>(configuration.GetSection("Moderation"));
            services.Configure<Repositories.GitHubOptions>(configuration.GetSection("GitHub"));
            services.Configure<Copilot.CopilotOptions>(configuration.GetSection("Copilot"));
            services.Configure<Visits.VisitOptions>(configuration.GetSection("Visits"));
            services.Configure<Security.TurnstileOptions>(configuration.GetSection("Turnstile"));
            services.Configure<Caching.CloudflareOptions>(configuration.GetSection("Cloudflare"));

            var redis = configuration.GetSection("Cache")["RedisConnection"];
            if (!string.IsNullOrWhiteSpace(redis))
                services.AddStackExchangeRedisCache(o => o.Configuration = redis);
        }
        else
        {
            services.Configure<OutboxOptions>(_ => { });
            services.Configure<Publishing.ScheduledPublishingOptions>(_ => { });
            services.Configure<Seo.IndexNowOptions>(_ => { });
            services.Configure<Seo.LinkRotOptions>(_ => { });
            services.Configure<MediaStorageOptions>(_ => { });
            services.Configure<IdempotencyOptions>(_ => { });
            services.Configure<Notifications.TelegramOptions>(_ => { });
            services.Configure<Notifications.OpsOptions>(_ => { });
            services.Configure<Passkeys.PasskeyOptions>(_ => { });
            services.Configure<Notifications.EmailOptions>(_ => { });
            services.Configure<Notifications.SmsOptions>(_ => { });
            services.Configure<Notifications.WebPushOptions>(_ => { });
            services.Configure<Caching.CacheOptions>(_ => { });
            services.Configure<Assistant.ModelOptions>(_ => { });
            services.Configure<EmbeddingOptions>(_ => { });
            services.Configure<Moderation.ModerationOptions>(_ => { });
            services.Configure<Repositories.GitHubOptions>(_ => { });
            services.Configure<Copilot.CopilotOptions>(_ => { });
            services.Configure<Visits.VisitOptions>(_ => { });
            services.Configure<Security.TurnstileOptions>(_ => { });
            services.Configure<Caching.CloudflareOptions>(_ => { });
        }

        services.AddHostedService<OutboxDispatcher>();
        services.AddHostedService<IdempotencySweeper>();
        services.AddHostedService<Media.MediaUploadSweeper>();
        services.AddHostedService<Publishing.ScheduledPublisher>();
        services.AddHostedService<Seo.LinkRotChecker>();

        // Once at start: the media projection back in step with what the pieces hold, so a rule
        // added to it reaches the rows written before the rule.
        services.AddHostedService<Persistence.Projections.MediaReferenceReconciler>();
        services.AddHostedService<Visits.VisitTokenScrubber>();

        // Writes the "last seen" the requests only noted, once a minute and once more at shutdown.
        services.AddHostedService<Security.SessionActivityWriter>();

        // SPEC 23: the day's numbers, then the ninety-day window. One job, in that order.
        services.AddHostedService<Visits.VisitRollupJob>();

        // The resizer and the worker that feeds it. The queue is the database: an image asset
        // with no variants is the work item, so nothing is lost to a crash and nothing needs an
        // event of its own.
        services.AddSingleton<IImageVariants, Media.SkiaImageVariants>();
        services.AddHostedService<Media.MediaVariantWorker>();

        return services;
    }
}
