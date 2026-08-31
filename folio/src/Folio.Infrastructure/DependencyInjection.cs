using Folio.Application.Abstractions;
using Folio.Domain.Common;
using Folio.Infrastructure.Audit;
using Folio.Infrastructure.Outbox;
using Folio.Infrastructure.Media;
using Folio.Infrastructure.Search;
using Folio.Infrastructure.Security;
using Folio.Infrastructure.Seo;
using Folio.Infrastructure.Persistence;
using Folio.Infrastructure.Persistence.Projections;
using Folio.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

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
                sp.GetRequiredService<AuditSaveChangesInterceptor>());
            configureDb(options);
        });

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
        services.AddScoped<IWorkItemContentRestorer, Content.WorkItemContentRestorer>();
        services.AddScoped<IPortfolioContentRestorer, Content.PortfolioContentRestorer>();
        services.AddScoped<IToolRepository, ToolRepository>();
        services.AddScoped<ITagRepository, TagRepository>();
        services.AddScoped<IAuditLogReader, AuditLogReader>();
        services.AddScoped<ISlugRedirectStore, SlugRedirectStore>();
        services.AddScoped<ISearchIndex, SqlSearchIndex>();
        services.AddScoped<IReferenceGuard, ReferenceGuard>();
        services.AddScoped<IOutboxReader, OutboxReader>();
        services.AddSingleton<IPasswordHasher, IdentityPasswordHasher>();
        services.AddSingleton<IMediaStorage, LocalMediaStorage>();

        // The first real outbox subscribers: slug changes become permanent redirects.
        services.AddScoped<IOutboxMessageHandler, PortfolioSlugChangedHandler>();
        services.AddScoped<IOutboxMessageHandler, WorkItemSlugChangedHandler>();

        if (configuration is not null)
        {
            services.Configure<OutboxOptions>(configuration.GetSection("Outbox"));
            services.Configure<MediaStorageOptions>(configuration.GetSection("Media"));
        }
        else
        {
            services.Configure<OutboxOptions>(_ => { });
            services.Configure<MediaStorageOptions>(_ => { });
        }

        services.AddHostedService<OutboxDispatcher>();

        return services;
    }
}
