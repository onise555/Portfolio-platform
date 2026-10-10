using Folio.TestKit;

namespace Folio.Application.Tests;

/// <summary>All in-memory ports plus a fixed clock, shared by the use-case suites.</summary>
public sealed class TestWorld
{
    public FixedClock Clock { get; } = new();

    /// <summary>
    /// No caller here names a version, so every conditional check passes and these suites stay
    /// about the use case. The conditional write itself is proved over HTTP, where a real ETag
    /// can be read and a stale one presented.
    /// </summary>
    public NoPreconditions Preconditions { get; } = new();

    public FakeEntityVersions Versions { get; } = new();

    public FakeUnitOfWork Uow { get; } = new();
    public FakeUserRepository Users { get; } = new();
    public FakeSignInSessionRepository Sessions { get; } = new();
    public FakePortfolioRepository Portfolios { get; } = new();
    public FakeWorkItemRepository Work { get; } = new();
    public FakeFeedbackRepository Feedback { get; } = new();
    public FakeShareLinkRepository Links { get; } = new();
    public FakePresentationProfileRepository Themes { get; } = new();
    public FakeMediaAssetRepository Media { get; } = new();
    public FakeTechnologyRepository Technologies { get; } = new();
    public FakeDisciplineRepository Disciplines { get; } = new();

    public FakeThreadRepository Threads { get; } = new();
    public FakeToolRepository Tools { get; } = new();
    public FakeTagRepository Tags { get; } = new();
    public FakeSearchIndex Search { get; } = new();
    public FakePasswordHasher Hasher { get; } = new();
    public FakeMediaStorage Storage { get; } = new();
    public FakeCache Cache { get; } = new();

    /// <summary>Built from the repository it reads, the way the real one is.</summary>
    public FakeBinnedWorkItems Binned => _binned ??= new FakeBinnedWorkItems(Work);

    private FakeBinnedWorkItems? _binned;

    /// <summary>Built from the two repositories it reads, the way the real source is.</summary>
    public FakeSiteMapSource Timestamps => _sitemap ??= new FakeSiteMapSource(Portfolios, Work);

    private FakeSiteMapSource? _sitemap;
    public FakeReferenceGuard Guard { get; } = new();
    public FakeSlugRedirectStore Redirects { get; } = new();

    public FakePortfolioCascade Cascade => new(this);

    // The management layer. `SiteRedirects` and not `Redirects`: the store above rewrites a
    // renamed work item's old slug, which is a different thing from an owner-authored redirect.
    public FakeSiteSettingsRepository Settings { get; } = new();
    public FakePageRepository Pages { get; } = new();
    public FakeConversationRepository Conversations { get; } = new();
    public FakeRedirectRepository SiteRedirects { get; } = new();
    public FakeSpecPresetRepository Presets { get; } = new();
    public FakeMediaCollectionRepository Collections { get; } = new();
    public FakeMediaUploadRepository Uploads { get; } = new();
    public FakeUploadStaging Staging { get; } = new();

    // SPEC 4: visits, their rollups, the weights that score them and the feed they pulse into.
    public FakeVisitSessionRepository Visits { get; } = new();
    public FakeVisitRollupRepository Rollups { get; } = new();
    public FakeEngagementPolicy Engagement { get; } = new();
    public FakeVisitStream Pulses { get; } = new();
}
