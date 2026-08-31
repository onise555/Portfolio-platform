using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;
using Folio.Domain.Feedbacks;
using Folio.Domain.Media;
using Folio.Domain.Portfolios;
using Folio.Domain.Presentation;
using Folio.Domain.Sharing;
using Folio.Domain.Taxonomy;
using Folio.Domain.Users;
using Folio.Domain.Work;
using Folio.Domain.Work.Facets;

namespace Folio.Application.Tests;

public sealed class FakeUnitOfWork : IUnitOfWork
{
    public int Saves { get; private set; }

    public Task SaveChangesAsync(CancellationToken ct)
    {
        Saves++;
        return Task.CompletedTask;
    }
}

public sealed class FakeCurrentUser : ICurrentUser
{
    public Guid? UserId { get; set; }
}

public sealed class FakeUserRepository : IUserRepository
{
    public readonly Dictionary<UserId, User> Items = new();

    public Task<User?> GetById(UserId id, CancellationToken ct) =>
        Task.FromResult<User?>(Items.TryGetValue(id, out var u) ? u : null);

    public Task<IReadOnlyList<User>> List(CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<User>>(Items.Values.ToList());

    public Task<User?> GetByEmail(string email, CancellationToken ct) =>
        Task.FromResult(Items.Values.FirstOrDefault(u => u.Email.Value == email));

    public Task<bool> EmailExists(string email, CancellationToken ct) =>
        Task.FromResult(Items.Values.Any(u => u.Email.Value == email));

    public Task<bool> Any(CancellationToken ct) => Task.FromResult(Items.Count > 0);

    public void Add(User user) => Items[user.Id] = user;
    public void Remove(User user) => Items.Remove(user.Id);
}

public sealed class FakePortfolioRepository : IPortfolioRepository
{
    public readonly Dictionary<PortfolioId, Portfolio> Items = new();

    public Task<Portfolio?> GetById(PortfolioId id, CancellationToken ct) =>
        Task.FromResult<Portfolio?>(Items.TryGetValue(id, out var p) ? p : null);

    public Task<Portfolio?> GetBySlug(string slug, CancellationToken ct) =>
        Task.FromResult<Portfolio?>(Items.Values.FirstOrDefault(p => p.Slug.Value == slug));

    public Task<IReadOnlyList<Portfolio>> ListByOwner(UserId ownerId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<Portfolio>>(Items.Values.Where(p => p.OwnerId == ownerId).ToList());

    public Task<bool> SlugExists(string slug, CancellationToken ct) =>
        Task.FromResult(Items.Values.Any(p => p.Slug.Value == slug));

    public void Add(Portfolio portfolio) => Items[portfolio.Id] = portfolio;
    public void Remove(Portfolio portfolio) => Items.Remove(portfolio.Id);
}

public sealed class FakeWorkItemRepository : IWorkItemRepository
{
    public readonly Dictionary<WorkItemId, WorkItem> Items = new();

    public Task<WorkItem?> GetById(WorkItemId id, CancellationToken ct) =>
        Task.FromResult<WorkItem?>(Items.TryGetValue(id, out var w) ? w : null);

    public Task<WorkItem?> GetBySlug(PortfolioId portfolioId, string slug, CancellationToken ct) =>
        Task.FromResult<WorkItem?>(
            Items.Values.FirstOrDefault(w => w.PortfolioId == portfolioId && w.Slug.Value == slug));

    public Task<bool> SlugExists(PortfolioId portfolioId, string slug, CancellationToken ct) =>
        Task.FromResult(Items.Values.Any(w => w.PortfolioId == portfolioId && w.Slug.Value == slug));

    public Task<Page<WorkItemListRow>> ListByPortfolio(
        PortfolioId portfolioId, WorkFilter filter, bool publishedOnly, PageRequest page, CancellationToken ct)
    {
        var all = Filtered(portfolioId, filter, publishedOnly).ToList();
        var rows = all
            .OrderByDescending(w => w.PublishedAt)
            .Skip(page.Skip)
            .Take(page.Size)
            .Select(w => new WorkItemListRow(
                w.Id.Value,
                w.Facets.Select(f => f.Kind).ToList(),
                w.Disciplines.Select(d => d.Value).ToList(),
                w.Title, w.Summary, w.Slug.Value,
                w.CoverImage?.Value, w.State, w.PublishedAt, w.Period.Start, w.Period.End))
            .ToList();

        return Task.FromResult(new Page<WorkItemListRow>(rows, all.Count, page.Number, page.Size));
    }

    public Task<IReadOnlyList<WorkItem>> ListAll(
        PortfolioId portfolioId, bool publishedOnly, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<WorkItem>>(
            Filtered(portfolioId, WorkFilter.All, publishedOnly).ToList());

    /// <summary>
    /// Filtering goes through <see cref="WorkFilter.Matches"/>, the same method the domain
    /// states the semantics in. The real repository answers it in SQL through the projection
    /// tables; a fake that reimplemented the rules by hand could drift from both.
    /// </summary>
    private IEnumerable<WorkItem> Filtered(PortfolioId portfolioId, WorkFilter filter, bool publishedOnly) =>
        Items.Values.Where(w => w.PortfolioId == portfolioId
            && (!publishedOnly || w.State == PublicationState.Published)
            && filter.Matches(w));

    public void Add(WorkItem item) => Items[item.Id] = item;
    public void Remove(WorkItem item) => Items.Remove(item.Id);
}

public sealed class FakeFeedbackRepository : IFeedbackRepository
{
    public readonly Dictionary<FeedbackId, Feedback> Items = new();

    public Task<Feedback?> GetById(FeedbackId id, CancellationToken ct) =>
        Task.FromResult<Feedback?>(Items.TryGetValue(id, out var f) ? f : null);

    public Task<Page<Feedback>> ListByPortfolio(
        PortfolioId portfolioId, ModerationStatus? status, PageRequest page, CancellationToken ct)
    {
        var all = Items.Values
            .Where(f => f.PortfolioId == portfolioId && (status is null || f.Status == status))
            .ToList();
        return Task.FromResult(Paged(all, page));
    }

    public Task<Page<Feedback>> ListPublished(PortfolioId portfolioId, PageRequest page, CancellationToken ct)
    {
        var all = Items.Values
            .Where(f => f.PortfolioId == portfolioId
                        && f.Status == ModerationStatus.Published
                        && f.Kind != FeedbackKind.PrivateNote)
            .ToList();
        return Task.FromResult(Paged(all, page));
    }

    public Task<IReadOnlyList<Feedback>> ListAll(PortfolioId portfolioId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<Feedback>>(
            Items.Values.Where(f => f.PortfolioId == portfolioId).ToList());

    public Task<int> CountPending(PortfolioId portfolioId, CancellationToken ct) =>
        Task.FromResult(Items.Values.Count(
            f => f.PortfolioId == portfolioId && f.Status == ModerationStatus.Pending));

    private static Page<Feedback> Paged(List<Feedback> all, PageRequest page) =>
        new(all.OrderByDescending(f => f.SubmittedAt).Skip(page.Skip).Take(page.Size).ToList(),
            all.Count, page.Number, page.Size);

    public void Add(Feedback feedback) => Items[feedback.Id] = feedback;
    public void Remove(Feedback feedback) => Items.Remove(feedback.Id);
}

public sealed class FakeShareLinkRepository : IShareLinkRepository
{
    public readonly Dictionary<ShareLinkId, ShareLink> Items = new();

    public Task<ShareLink?> GetById(ShareLinkId id, CancellationToken ct) =>
        Task.FromResult<ShareLink?>(Items.TryGetValue(id, out var l) ? l : null);

    /// <summary>
    /// Hashes what it was given and compares hashes, exactly as the real repository does. A fake
    /// that compared plaintext would keep passing after the production lookup stopped working.
    /// </summary>
    public Task<ShareLink?> GetByToken(string token, CancellationToken ct)
    {
        var parsed = ShareToken.FromPlaintext(token);
        if (parsed.IsFailure) return Task.FromResult<ShareLink?>(null);
        return Task.FromResult(Items.Values.FirstOrDefault(l => l.Token == parsed.Value));
    }

    public Task<IReadOnlyList<ShareLink>> ListByPortfolio(PortfolioId portfolioId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<ShareLink>>(
            Items.Values.Where(l => l.PortfolioId == portfolioId).ToList());

    public void Add(ShareLink link) => Items[link.Id] = link;
    public void Remove(ShareLink link) => Items.Remove(link.Id);
}

public sealed class FakePresentationProfileRepository : IPresentationProfileRepository
{
    public readonly Dictionary<PresentationProfileId, PresentationProfile> Items = new();

    public Task<PresentationProfile?> GetById(PresentationProfileId id, CancellationToken ct) =>
        Task.FromResult<PresentationProfile?>(Items.TryGetValue(id, out var p) ? p : null);

    public Task<IReadOnlyList<PresentationProfile>> ListByPortfolio(
        PortfolioId portfolioId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<PresentationProfile>>(
            Items.Values.Where(p => p.PortfolioId == portfolioId).ToList());

    public void Add(PresentationProfile profile) => Items[profile.Id] = profile;
    public void Remove(PresentationProfile profile) => Items.Remove(profile.Id);
}

public sealed class FakeMediaAssetRepository : IMediaAssetRepository
{
    public readonly Dictionary<MediaId, MediaAsset> Items = new();

    public Task<MediaAsset?> GetById(MediaId id, CancellationToken ct) =>
        Task.FromResult<MediaAsset?>(Items.TryGetValue(id, out var m) ? m : null);

    public Task<Page<MediaAsset>> List(UserId ownerId, MediaKind? kind, PageRequest page, CancellationToken ct)
    {
        var all = Items.Values
            .Where(m => m.OwnerId == ownerId && (kind is null || m.Kind == kind))
            .ToList();
        return Task.FromResult(new Page<MediaAsset>(
            all.Skip(page.Skip).Take(page.Size).ToList(), all.Count, page.Number, page.Size));
    }

    public void Add(MediaAsset asset) => Items[asset.Id] = asset;
    public void Remove(MediaAsset asset) => Items.Remove(asset.Id);
}

public sealed class FakeThreadRepository : IThreadRepository
{
    public readonly Dictionary<ThreadId, Domain.Threads.Thread> Items = new();

    public Task<Domain.Threads.Thread?> GetById(ThreadId id, CancellationToken ct) =>
        Task.FromResult<Domain.Threads.Thread?>(Items.TryGetValue(id, out var t) ? t : null);

    public Task<IReadOnlyList<Domain.Threads.Thread>> ListByPortfolio(
        PortfolioId portfolioId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<Domain.Threads.Thread>>(
            Items.Values.Where(t => t.PortfolioId == portfolioId).OrderBy(t => t.Order).ToList());

    public void Add(Domain.Threads.Thread thread) => Items[thread.Id] = thread;
    public void Remove(Domain.Threads.Thread thread) => Items.Remove(thread.Id);
}

public sealed class FakeDisciplineRepository : IDisciplineRepository
{
    public readonly Dictionary<DisciplineId, Discipline> Items = new();

    public Task<Discipline?> GetById(DisciplineId id, CancellationToken ct) =>
        Task.FromResult<Discipline?>(Items.TryGetValue(id, out var d) ? d : null);

    public Task<IReadOnlyList<Discipline>> GetByIds(IReadOnlyList<DisciplineId> ids, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<Discipline>>(ids.Where(Items.ContainsKey).Select(id => Items[id]).ToList());

    public Task<IReadOnlyList<Discipline>> List(CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<Discipline>>(Items.Values.ToList());

    public Task<bool> NameExists(string name, CancellationToken ct) =>
        Task.FromResult(Items.Values.Any(d => d.Name == name));

    public Task<bool> SlugExists(string slug, CancellationToken ct) =>
        Task.FromResult(Items.Values.Any(d => d.Slug.Value == slug));

    public void Add(Discipline discipline) => Items[discipline.Id] = discipline;
    public void Remove(Discipline discipline) => Items.Remove(discipline.Id);
}

public sealed class FakeTechnologyRepository : ITechnologyRepository
{
    public readonly Dictionary<TechnologyId, Technology> Items = new();

    public Task<Technology?> GetById(TechnologyId id, CancellationToken ct) =>
        Task.FromResult<Technology?>(Items.TryGetValue(id, out var t) ? t : null);

    public Task<IReadOnlyList<Technology>> GetByIds(IReadOnlyList<TechnologyId> ids, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<Technology>>(ids.Where(Items.ContainsKey).Select(id => Items[id]).ToList());

    public Task<IReadOnlyList<Technology>> List(CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<Technology>>(Items.Values.ToList());

    public Task<bool> NameExists(string name, CancellationToken ct) =>
        Task.FromResult(Items.Values.Any(t => t.Name == name));

    public void Add(Technology technology) => Items[technology.Id] = technology;
    public void Remove(Technology technology) => Items.Remove(technology.Id);
}

public sealed class FakeToolRepository : IToolRepository
{
    public readonly Dictionary<ToolId, Tool> Items = new();

    public Task<Tool?> GetById(ToolId id, CancellationToken ct) =>
        Task.FromResult<Tool?>(Items.TryGetValue(id, out var t) ? t : null);

    public Task<IReadOnlyList<Tool>> List(CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<Tool>>(Items.Values.ToList());

    public Task<bool> NameExists(string name, CancellationToken ct) =>
        Task.FromResult(Items.Values.Any(t => t.Name == name));

    public void Add(Tool tool) => Items[tool.Id] = tool;
    public void Remove(Tool tool) => Items.Remove(tool.Id);
}

public sealed class FakeTagRepository : ITagRepository
{
    public readonly Dictionary<TagId, Tag> Items = new();

    public Task<Tag?> GetById(TagId id, CancellationToken ct) =>
        Task.FromResult<Tag?>(Items.TryGetValue(id, out var t) ? t : null);

    public Task<IReadOnlyList<Tag>> GetByIds(IReadOnlyList<TagId> ids, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<Tag>>(ids.Where(Items.ContainsKey).Select(id => Items[id]).ToList());

    public Task<IReadOnlyList<Tag>> List(CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<Tag>>(Items.Values.ToList());

    public Task<bool> SlugExists(string slug, CancellationToken ct) =>
        Task.FromResult(Items.Values.Any(t => t.Slug.Value == slug));

    public void Add(Tag tag) => Items[tag.Id] = tag;
    public void Remove(Tag tag) => Items.Remove(tag.Id);
}

public sealed class FakeSearchIndex : ISearchIndex
{
    public readonly List<SearchHitDto> Hits = new();

    public Task<Page<SearchHitDto>> Search(
        PortfolioId portfolioId, string term, PageRequest page, CancellationToken ct)
    {
        var matched = Hits
            .Where(h => h.Title.Contains(term, StringComparison.OrdinalIgnoreCase)
                        || h.Snippet.Contains(term, StringComparison.OrdinalIgnoreCase))
            .ToList();

        return Task.FromResult(new Page<SearchHitDto>(
            matched.Skip(page.Skip).Take(page.Size).ToList(), matched.Count, page.Number, page.Size));
    }
}

/// <summary>
/// A deterministic stand-in. Real hashing is slow by design, which is correct in production and
/// wasteful in a suite that signs in dozens of times.
/// </summary>
public sealed class FakePasswordHasher : IPasswordHasher
{
    private const string Prefix = "fake-hash-of-";

    public string Hash(string password) => Prefix + password.PadRight(20, '.');

    public PasswordVerification Verify(string hashedPassword, string providedPassword) =>
        hashedPassword == Hash(providedPassword)
            ? PasswordVerification.Success
            : PasswordVerification.Failed;
}

public sealed class FakeMediaStorage : IMediaStorage
{
    public readonly Dictionary<string, byte[]> Files = new();

    public async Task<Result<StoredFile>> Save(Stream content, string fileName, CancellationToken ct)
    {
        using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, ct);

        if (buffer.Length == 0)
            return Result<StoredFile>.Fail(new Error("media.empty", "The uploaded file is empty."));

        var key = $"test/{Guid.NewGuid():N}.png";
        Files[key] = buffer.ToArray();

        return Result<StoredFile>.Ok(new StoredFile(key, "image/png", buffer.Length, 1200, 630));
    }

    public Task<Stream?> Open(string storageKey, CancellationToken ct) =>
        Task.FromResult<Stream?>(Files.TryGetValue(storageKey, out var bytes) ? new MemoryStream(bytes) : null);

    public Task Delete(string storageKey, CancellationToken ct)
    {
        Files.Remove(storageKey);
        return Task.CompletedTask;
    }
}

/// <summary>Usage counts are set explicitly, so a test states the situation it means to check.</summary>
public sealed class FakeReferenceGuard : IReferenceGuard
{
    public readonly Dictionary<(ReferencedResource Resource, Guid Id), int> Usages = new();

    public Task<int> CountUsages(ReferencedResource resource, Guid id, CancellationToken ct) =>
        Task.FromResult(Usages.TryGetValue((resource, id), out var count) ? count : 0);
}

public sealed class FakeSlugRedirectStore : ISlugRedirectStore
{
    public readonly Dictionary<string, string> Portfolios = new();
    public readonly Dictionary<(string Scope, string Old), string> WorkItems = new();

    public Task<string?> ResolvePortfolio(string oldSlug, CancellationToken ct) =>
        Task.FromResult(Portfolios.TryGetValue(oldSlug, out var current) ? current : null);

    public Task<string?> ResolveWorkItem(string portfolioSlug, string oldSlug, CancellationToken ct) =>
        Task.FromResult(WorkItems.TryGetValue((portfolioSlug, oldSlug), out var current) ? current : null);
}
