using Folio.Domain.Common;
using Folio.Domain.Content;
using Folio.Domain.Feedbacks;
using Folio.Domain.Media;
using Folio.Domain.Portfolios;
using Folio.Domain.Presentation;
using Folio.Domain.Sharing;
using Folio.Domain.Taxonomy;
using Folio.Domain.Users;
using Folio.Domain.Work;
using Folio.Infrastructure.Audit;
using Folio.Infrastructure.Outbox;
using Folio.Infrastructure.Seo;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Folio.Infrastructure.Persistence;

public sealed class FolioDbContext : DbContext
{
    public FolioDbContext(DbContextOptions<FolioDbContext> options) : base(options) { }

    public DbSet<User> Users => Set<User>();
    public DbSet<Portfolio> Portfolios => Set<Portfolio>();
    public DbSet<WorkItem> WorkItems => Set<WorkItem>();
    public DbSet<Feedback> Feedbacks => Set<Feedback>();
    public DbSet<ShareLink> ShareLinks => Set<ShareLink>();
    public DbSet<PresentationProfile> PresentationProfiles => Set<PresentationProfile>();
    public DbSet<MediaAsset> MediaAssets => Set<MediaAsset>();
    public DbSet<Technology> Technologies => Set<Technology>();
    public DbSet<Discipline> Disciplines => Set<Discipline>();
    public DbSet<Domain.Threads.Thread> Threads => Set<Domain.Threads.Thread>();
    public DbSet<ContentSnapshot> ContentSnapshots => Set<ContentSnapshot>();
    public DbSet<Tool> Tools => Set<Tool>();
    public DbSet<Tag> Tags => Set<Tag>();
    public DbSet<SlugRedirect> SlugRedirects => Set<SlugRedirect>();
    public DbSet<OutboxMessage> Outbox => Set<OutboxMessage>();
    public DbSet<AuditEntry> AuditLog => Set<AuditEntry>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<PortfolioId>().HaveConversion<PortfolioIdConverter>();
        configurationBuilder.Properties<WorkItemId>().HaveConversion<WorkItemIdConverter>();
        configurationBuilder.Properties<MediaId>().HaveConversion<MediaIdConverter>();
        configurationBuilder.Properties<FeedbackId>().HaveConversion<FeedbackIdConverter>();
        configurationBuilder.Properties<ShareLinkId>().HaveConversion<ShareLinkIdConverter>();
        configurationBuilder.Properties<UserId>().HaveConversion<UserIdConverter>();
        configurationBuilder.Properties<PresentationProfileId>().HaveConversion<PresentationProfileIdConverter>();
        configurationBuilder.Properties<DisciplineId>().HaveConversion<DisciplineIdConverter>();
        configurationBuilder.Properties<ThreadId>().HaveConversion<ThreadIdConverter>();
        configurationBuilder.Properties<SnapshotId>().HaveConversion<SnapshotIdConverter>();
        configurationBuilder.Properties<BlockId>().HaveConversion<BlockIdConverter>();
        configurationBuilder.Properties<TechnologyId>().HaveConversion<TechnologyIdConverter>();
        configurationBuilder.Properties<ToolId>().HaveConversion<ToolIdConverter>();
        configurationBuilder.Properties<TagId>().HaveConversion<TagIdConverter>();

        // SQLite has no date type: it stores DateTimeOffset as TEXT and refuses to ORDER BY
        // it. A sortable binary form keeps the dev/test provider honest, while SQL Server
        // keeps its native datetimeoffset column — readable in ad-hoc production queries.
        // Safe because every Folio timestamp originates from IDateTimeProvider.UtcNow.
        if (Database.ProviderName == "Microsoft.EntityFrameworkCore.Sqlite")
        {
            configurationBuilder.Properties<DateTimeOffset>()
                .HaveConversion<DateTimeOffsetToBinaryConverter>();
        }
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(FolioDbContext).Assembly);

        // Every aggregate root gets a concurrency token, added centrally so a new aggregate
        // cannot be introduced without one.
        //
        // The base-type guard survives the removal of the work item hierarchy: no aggregate has
        // derived types today, but the rule that only a root is stamped is what keeps a future
        // one from declaring the same column twice, which EF refuses to build a model for.
        foreach (var entity in modelBuilder.Model.GetEntityTypes())
        {
            if (entity.BaseType is not null) continue;
            if (!typeof(IHasDomainEvents).IsAssignableFrom(entity.ClrType)) continue;

            modelBuilder.Entity(entity.ClrType)
                .Property<Guid>(ConcurrencyStampInterceptor.PropertyName)
                .IsConcurrencyToken();

            // Added in the same loop as the concurrency stamp and for the same reason: a field
            // every aggregate must have is one no aggregate should have to remember.
            modelBuilder.Entity(entity.ClrType).Property<DateTimeOffset>(TimestampInterceptor.CreatedAt);
            modelBuilder.Entity(entity.ClrType).Property<DateTimeOffset>(TimestampInterceptor.UpdatedAt);
        }
    }
}
