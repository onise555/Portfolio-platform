using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Assistant;
using Folio.Domain.Common;
using Folio.Domain.Feedbacks;
using Folio.Domain.Media;
using Folio.Domain.Portfolios;
using Folio.Domain.Presentation;
using Folio.Domain.Sharing;
using Folio.Domain.Taxonomy;
using Folio.Domain.Users;
using Folio.Domain.Work;

namespace Folio.Application.Tests;

public sealed class FakeUnitOfWork : IUnitOfWork
{
    /// <summary>
    /// Counted rather than merely tracked, so a test can assert that a command opened exactly one
    /// transaction - which is the whole claim the transaction behavior makes.
    /// </summary>
    public int TransactionsOpened { get; private set; }

    public int Committed { get; private set; }
    public int RolledBack { get; private set; }

    public bool HasActiveTransaction { get; private set; }

    public Task BeginTransaction(CancellationToken ct)
    {
        TransactionsOpened++;
        HasActiveTransaction = true;
        return Task.CompletedTask;
    }

    public Task CommitTransaction(CancellationToken ct)
    {
        Committed++;
        HasActiveTransaction = false;
        return Task.CompletedTask;
    }

    public Task RollbackTransaction(CancellationToken ct)
    {
        RolledBack++;
        HasActiveTransaction = false;
        return Task.CompletedTask;
    }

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
    /// <summary>
    /// Matched on the real bytes, as the production repository ultimately does. A fake that
    /// compared base64 strings would keep passing after the real lookup started failing.
    /// </summary>
    public Task<Folio.Domain.Users.User?> ByPasskey(byte[] credentialId, CancellationToken ct) =>
        Task.FromResult(Items.Values.FirstOrDefault(u => u.FindPasskey(credentialId) is not null));

    public readonly Dictionary<UserId, User> Items = new();

    public Task<User?> GetById(UserId id, CancellationToken ct) =>
        Task.FromResult<User?>(Items.TryGetValue(id, out var u) ? u : null);

    public Task<IReadOnlyList<User>> List(CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<User>>(Items.Values.ToList());

    public Task<User?> GetByEmail(string email, CancellationToken ct) =>
        Task.FromResult(Items.Values.FirstOrDefault(u => u.Email.Value == email));

    public Task<bool> EmailExists(string email, CancellationToken ct) =>
        Task.FromResult(Items.Values.Any(u => u.Email.Value == email));

    public Task<User?> ByEmailConfirmation(string digest, CancellationToken ct) =>
        Task.FromResult(Items.Values.FirstOrDefault(u => u.EmailConfirmationDigest == digest));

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

    public Task<IReadOnlyList<Portfolio>> ListCollaboratingOn(UserId user, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<Portfolio>>(Items.Values.Where(p => p.IsCollaborator(user)).ToList());

    public Task<bool> SlugExists(string slug, CancellationToken ct) =>
        Task.FromResult(Items.Values.Any(p => p.Slug.Value == slug));

    public void Add(Portfolio portfolio) => Items[portfolio.Id] = portfolio;
    public void Remove(Portfolio portfolio) => Items.Remove(portfolio.Id);
}

public sealed class FakeWorkItemRepository : IWorkItemRepository
{
    /// <summary>
    /// Threads the fake cannot see, so a test that wants a shared throughline sets it here. The
    /// counting is otherwise the same shape the SQL version produces.
    /// </summary>
    public readonly Dictionary<(WorkItemId Source, WorkItemId Other), int> SharedThreads = new();

    public Task<(IReadOnlyList<WorkItem> Items, bool HasMore)> ListAfter(
        PortfolioId portfolioId, WorkFilter filter, Folio.Application.Common.WorkCursor? after,
        int size, CancellationToken ct)
    {
        // The same ordering and the same one-extra-row trick the SQL version uses, so a test
        // against the fake exercises the real paging shape rather than a simpler one.
        var ordered = Items.Values
            .Where(w => w.PortfolioId == portfolioId && w.State == Domain.Work.PublicationState.Published)
            .Where(w => filter.Matches(w))
            .OrderByDescending(w => w.PublishedAt)
            .ThenByDescending(w => w.Slug.Value, StringComparer.Ordinal)
            .ToList();

        if (after is not null)
            ordered = ordered
                .Where(w => w.PublishedAt < after.PublishedAt
                            || (w.PublishedAt == after.PublishedAt
                                && string.CompareOrdinal(w.Slug.Value, after.Slug) < 0))
                .ToList();

        var page = ordered.Take(size + 1).ToList();

        return Task.FromResult(page.Count > size
            ? ((IReadOnlyList<WorkItem>)page.Take(size).ToList(), true)
            : (page, false));
    }

    public Task<IReadOnlyList<RelatedCandidate>> FindRelated(
        PortfolioId portfolioId, WorkItemId sourceId, CancellationToken ct)
    {
        var source = Items.TryGetValue(sourceId, out var s) ? s : null;
        if (source is null) return Task.FromResult<IReadOnlyList<RelatedCandidate>>(Array.Empty<RelatedCandidate>());

        var sourceTech = source.Facets.OfType<Domain.Work.Facets.CodeFacet>()
            .SelectMany(f => f.TechStack).ToHashSet();
        var sourceTags = source.Tags.ToHashSet();

        var result = Items.Values
            .Where(w => w.PortfolioId == portfolioId
                        && w.Id != sourceId
                        && w.State == Domain.Work.PublicationState.Published)
            .Select(w => new RelatedCandidate(
                w.Id, w.Title, w.Slug.Value, w.Summary,
                w.Disciplines.ToList(),
                SharedThreads.GetValueOrDefault((sourceId, w.Id)),
                w.Facets.OfType<Domain.Work.Facets.CodeFacet>()
                    .SelectMany(f => f.TechStack).Count(t => sourceTech.Contains(t)),
                w.Tags.Count(t => sourceTags.Contains(t)),
                w.PublishedAt))
            .ToList();

        return Task.FromResult<IReadOnlyList<RelatedCandidate>>(result);
    }

    public readonly Dictionary<WorkItemId, WorkItem> Items = new();

    public Task<WorkItem?> GetById(WorkItemId id, CancellationToken ct) =>
        Task.FromResult<WorkItem?>(Items.TryGetValue(id, out var w) ? w : null);

    public Task<WorkItem?> GetBySlug(PortfolioId portfolioId, string slug, CancellationToken ct) =>
        Task.FromResult<WorkItem?>(
            Items.Values.FirstOrDefault(w => w.PortfolioId == portfolioId && w.Slug.Value == slug));

    public Task<bool> SlugExists(PortfolioId portfolioId, string slug, CancellationToken ct) =>
        Task.FromResult(Items.Values.Any(w => w.PortfolioId == portfolioId && w.Slug.Value == slug));

    public Task<Page<WorkItemListRow>> ListByPortfolio(
        PortfolioId portfolioId, WorkFilter filter, bool publishedOnly, PageRequest page, CancellationToken ct,
        WorkListNarrowing? narrowing = null)
    {
        var all = Filtered(portfolioId, filter, publishedOnly)
            .Where(w => narrowing?.State is not { } state || w.State == state)
            .Where(w => string.IsNullOrWhiteSpace(narrowing?.Text)
                        || w.Title.Contains(narrowing.Text.Trim(), StringComparison.OrdinalIgnoreCase)
                        || w.Summary.Contains(narrowing.Text.Trim(), StringComparison.OrdinalIgnoreCase))
            .ToList();
        var rows = all
            .OrderByDescending(w => w.PublishedAt)
            .Skip(page.Skip)
            .Take(page.Size)
            .Select(w => new WorkItemListRow(
                w.Id.Value,
                w.Facets.Select(f => f.Kind).ToList(),
                w.Disciplines.Select(d => d.Value).ToList(),
                w.Title, w.Summary, w.Slug.Value,
                w.CoverImage?.Value, null, w.State, w.PublishedAt, w.Period.Start, w.Period.End,
                w.PrimaryLanguage, ScheduledPublishAt: w.ScheduledPublishAt, Seo: w.Seo,
                Translations: w.Translations.ToList()))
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
            // The bin is not the list, as the real store's query filter has it.
            && w.DeletedAt == null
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
        PortfolioId portfolioId, ModerationStatus? status, PageRequest page, CancellationToken ct,
        FeedbackKind? kind = null)
    {
        var all = Items.Values
            .Where(f => f.PortfolioId == portfolioId && (status is null || f.Status == status)
                        && (kind is null || f.Kind == kind))
            .ToList();
        return Task.FromResult(Paged(all, page));
    }

    public Task<Page<Feedback>> ListPublished(PortfolioId portfolioId, PageRequest page, CancellationToken ct,
        WorkItemId? about = null)
    {
        var all = Items.Values
            .Where(f => f.PortfolioId == portfolioId
                        && f.Status == ModerationStatus.Published
                        && f.Kind != FeedbackKind.PrivateNote
                        && (about is null || f.Target.WorkItemId == about))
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
    public Task<int> CountCreatedSince(PortfolioId portfolioId, DateTimeOffset since, CancellationToken ct) =>
        Task.FromResult(Items.Values.Count(l => l.PortfolioId == portfolioId && l.CreatedAt >= since && !l.IsPreview));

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
            Items.Values.Where(l => l.PortfolioId == portfolioId && !l.IsPreview).ToList());

    public Task<IReadOnlyList<ShareLink>> ListAllForDeletion(PortfolioId portfolioId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<ShareLink>>(
            Items.Values.Where(l => l.PortfolioId == portfolioId).ToList());

    public void Add(ShareLink link) => Items[link.Id] = link;
    public void Remove(ShareLink link) => Items.Remove(link.Id);

    public readonly List<ShareLinkView> Views = new();

    public void AddView(ShareLinkView view) => Views.Add(view);

    public Task<IReadOnlyList<ShareLinkView>> ListViews(ShareLinkId id, int take, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<ShareLinkView>>(
            Views.Where(v => v.ShareLinkId == id).OrderByDescending(v => v.OpenedAt).Take(take).ToList());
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

    public Task<IReadOnlyList<PresentationProfile>> ListAllForDeletion(PortfolioId portfolioId, CancellationToken ct) =>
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

    public Task<IReadOnlyList<MediaAsset>> GetByIds(IReadOnlyList<MediaId> ids, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<MediaAsset>>(ids.Where(Items.ContainsKey).Select(id => Items[id]).ToList());

    public Task<Page<MediaAsset>> List(UserId ownerId, MediaKind? kind, PageRequest page, CancellationToken ct, string? text = null)
    {
        var all = Items.Values
            .Where(m => m.OwnerId == ownerId && (kind is null || m.Kind == kind))
            .Where(m => string.IsNullOrWhiteSpace(text)
                        || new[] { m.StorageKey, m.Title, m.OriginalFileName, m.AltText }
                            .Any(f => f?.Contains(text.Trim(), StringComparison.OrdinalIgnoreCase) == true))
            .ToList();
        return Task.FromResult(new Page<MediaAsset>(
            all.Skip(page.Skip).Take(page.Size).ToList(), all.Count, page.Number, page.Size));
    }

    public Task<IReadOnlyList<MediaWeight>> Weigh(UserId ownerId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<MediaWeight>>(Items.Values.Where(m => m.OwnerId == ownerId)
            .Select(m => new MediaWeight(m.Id, m.Kind, m.Bytes ?? 0)).ToList());

    /// <summary>A test world has no columns, so a test says when a file came in.</summary>
    public readonly Dictionary<MediaId, DateTimeOffset> Uploaded = new();

    public Task<IReadOnlyDictionary<MediaId, DateTimeOffset>> UploadedAt(IReadOnlyCollection<MediaId> ids, CancellationToken ct) =>
        Task.FromResult<IReadOnlyDictionary<MediaId, DateTimeOffset>>(
            ids.Where(Uploaded.ContainsKey).ToDictionary(id => id, id => Uploaded[id]));

    public void Add(MediaAsset asset) => Items[asset.Id] = asset;
    public void Remove(MediaAsset asset) => Items.Remove(asset.Id);
}

public sealed class FakeThreadRepository : IThreadRepository
{
    public readonly Dictionary<ThreadId, Domain.Threads.Thread> Items = new();

    public Task<Domain.Threads.Thread?> GetById(ThreadId id, CancellationToken ct) =>
        Task.FromResult<Domain.Threads.Thread?>(Items.TryGetValue(id, out var t) ? t : null);

    public Task<Domain.Threads.Thread?> GetBySlug(PortfolioId portfolioId, string slug, CancellationToken ct) =>
        Task.FromResult(Items.Values.FirstOrDefault(
            t => t.PortfolioId == portfolioId
                 && string.Equals(t.Slug.Value, slug, StringComparison.Ordinal)));

    // Ordinal, like the real query. A fake that matched case-insensitively would hide a
    // collision the database would allow and the handler would not.
    public Task<bool> SlugExists(
        PortfolioId portfolioId, string slug, ThreadId? excluding, CancellationToken ct) =>
        Task.FromResult(Items.Values.Any(
            t => t.PortfolioId == portfolioId
                 && string.Equals(t.Slug.Value, slug, StringComparison.Ordinal)
                 && (excluding is null || t.Id != excluding)));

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

    public Task<bool> SlugExists(string slug, CancellationToken ct) =>
        Task.FromResult(Items.Values.Any(t => t.Slug.Value == slug));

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

    public Task<bool> SlugExists(string slug, CancellationToken ct) =>
        Task.FromResult(Items.Values.Any(t => t.Slug.Value == slug));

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

/// <summary>
/// Remembers what it was asked to remember, and forgets on Evict. Real enough to catch a handler
/// that caches under a key it does not vary by - which is the bug this fake exists to make
/// findable, since GetStructuredDataHandler had no test of any kind before it was written.
/// </summary>
/// <summary>
/// The bin, in memory. There is no query filter here to see past, so this reads the same
/// dictionary the ordinary repository does - which is exactly right: the filter is a database
/// concern, and what these tests check is the decision to look in the bin at all.
/// </summary>
public sealed class FakeBinnedWorkItems : IBinnedWorkItems
{
    private readonly FakeWorkItemRepository _work;

    public FakeBinnedWorkItems(FakeWorkItemRepository work) => _work = work;

    public Task<WorkItem?> GetById(WorkItemId id, CancellationToken ct) =>
        Task.FromResult(_work.Items.TryGetValue(id, out var item) ? item : null);

    public Task<WorkItem?> GetBySlug(PortfolioId portfolioId, string slug, CancellationToken ct) =>
        Task.FromResult(_work.Items.Values.FirstOrDefault(w =>
            w.PortfolioId == portfolioId && w.Slug.Value == slug && w.DeletedAt != null));

    public Task<IReadOnlyList<WorkItem>> ListForPortfolio(PortfolioId portfolioId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<WorkItem>>(_work.Items.Values
            .Where(w => w.PortfolioId == portfolioId && w.DeletedAt != null)
            .OrderByDescending(w => w.DeletedAt)
            .ToList());
}

public sealed class FakeCache : IFolioCache
{
    public readonly Dictionary<string, object> Entries = new(StringComparer.Ordinal);

    public async Task<T?> GetOrCreate<T>(string key, Func<CancellationToken, Task<T>> factory, CancellationToken ct)
        where T : class
    {
        if (Entries.TryGetValue(key, out var hit)) return (T)hit;

        var made = await factory(ct);
        if (made is not null) Entries[key] = made;
        return made;
    }

    public Task Evict(string key, CancellationToken ct)
    {
        Entries.Remove(key);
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

    public Task<IReadOnlyList<Folio.Application.Contracts.SystemRedirectDto>> List(string portfolioSlug, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<Folio.Application.Contracts.SystemRedirectDto>>(
            Portfolios.Where(p => p.Value == portfolioSlug)
                .Select(p => new Folio.Application.Contracts.SystemRedirectDto("Portfolio", p.Key, p.Value, DateTimeOffset.UnixEpoch))
                .Concat(WorkItems.Where(w => w.Key.Scope == portfolioSlug)
                    .Select(w => new Folio.Application.Contracts.SystemRedirectDto(
                        "WorkItem", $"/work/{w.Key.Old}", $"/work/{w.Value}", DateTimeOffset.UnixEpoch)))
                .ToList());
}

/// <summary>
/// The sitemap's own read, faked over the in-memory portfolios and work items.
///
/// <para>Shadow timestamps are columns EF owns and a test world has no columns, so
/// <see cref="PortfolioChangedAt"/> and <see cref="Items"/> stand in for them: a test says what
/// it means to have happened. An item nobody has edited reports its publication date, which is
/// the honest default and the one the real source produces too.</para>
/// </summary>
public sealed class FakeSiteMapSource : ISiteMapSource
{
    private readonly FakePortfolioRepository _portfolios;
    private readonly FakeWorkItemRepository _work;

    public FakeSiteMapSource(FakePortfolioRepository portfolios, FakeWorkItemRepository work)
    {
        _portfolios = portfolios;
        _work = work;
    }

    public DateTimeOffset PortfolioChangedAt { get; set; }
    public Dictionary<WorkItemId, DateTimeOffset> Items { get; } = new();

    public async Task<SiteMapPage?> ForSlug(string portfolioSlug, CancellationToken ct)
    {
        var portfolio = await _portfolios.GetBySlug(portfolioSlug, ct);
        if (portfolio is null || portfolio.State != PublicationState.Published) return null;

        var items = _work.Items.Values
            .Where(w => w.PortfolioId == portfolio.Id && w.State == PublicationState.Published)
            .Select(w => new SiteMapItem(
                w.Slug.Value,
                w.PublishedAt,
                Items.TryGetValue(w.Id, out var at) ? at : w.PublishedAt ?? PortfolioChangedAt,
                w.PrimaryLanguage,
                w.Translations.Select(t => t.Language).ToList()))
            .ToList();

        return new SiteMapPage(portfolio.Slug.Value, portfolio.PublishedAt, PortfolioChangedAt, items);
    }
}

/// <summary>A request that named no version, which is every request these suites make.</summary>
public sealed class NoPreconditions : IRequestPreconditions
{
    public string? ExpectedVersion { get; set; }
}

/// <summary>
/// Versions for the in-memory world.
///
/// <para><c>Of</c> answers a fixed value rather than null: null means "cannot report a version",
/// which the handler refuses on purpose, and a fake that returned it would turn every conditional
/// write in these suites into a refusal for a reason that has nothing to do with the use case.
/// </para>
/// </summary>
public sealed class FakeEntityVersions : IEntityVersions
{
    public const string Version = "\"in-memory\"";

    public Task<string?> Current(EntityKind kind, Guid id, CancellationToken ct) =>
        Task.FromResult<string?>(Version);

    public string? Of(object aggregate) => Version;
}

public sealed class FakeConversationRepository : IConversationRepository
{
    public readonly Dictionary<ConversationId, Conversation> Items = new();

    public Task<Conversation?> GetById(ConversationId id, CancellationToken ct) =>
        Task.FromResult<Conversation?>(Items.TryGetValue(id, out var c) ? c : null);

    public Task<IReadOnlyList<Conversation>> ListByPortfolio(PortfolioId portfolioId, int take, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<Conversation>>(Items.Values
            .Where(c => c.PortfolioId == portfolioId)
            .OrderByDescending(c => c.LastActivityAt)
            .Take(take)
            .ToList());

    public void Add(Conversation conversation) => Items[conversation.Id] = conversation;
    public void Remove(Conversation conversation) => Items.Remove(conversation.Id);
}

/// <summary>Answers with whatever the test scripted for the message, so the use case is tested and not the prose.</summary>
public sealed class ScriptedResponder : IAssistantResponder
{
    public Func<string, AssistantReply> Script { get; set; } = m => new AssistantReply($"You said: {m}", null, []);

    public Task<Result<AssistantReply>> Respond(Conversation conversation, string message, CancellationToken ct) =>
        Task.FromResult(Result<AssistantReply>.Ok(Script(message)));
}

public sealed class RecordingToolExecutor : IToolExecutor
{
    public readonly List<PendingAction> Ran = new();
    public Result<ToolOutcome>? Next { get; set; }

    public Task<Result<ToolOutcome>> Execute(Conversation conversation, PendingAction action, CancellationToken ct)
    {
        Ran.Add(action);
        return Task.FromResult(Next ?? Result<ToolOutcome>.Ok(new ToolOutcome(action.Tool, $"ran {action.Tool}", "/somewhere")));
    }
}

public sealed class NoBooking : IBookingService
{
    public Task<Result<string>> Book(PortfolioId portfolioId, string? slot, string? name, string? email, CancellationToken ct) =>
        Task.FromResult(Result<string>.Fail(new Error("booking.unavailable", "No calendar.")));
}

public sealed class CannedHandler<TCommand, TResult> : ICommandHandler<TCommand, TResult> where TCommand : ICommand<TResult>
{
    private readonly Func<TCommand, Result<TResult>> _answer;
    public readonly List<TCommand> Received = new();
    public CannedHandler(Func<TCommand, Result<TResult>> answer) => _answer = answer;
    public Task<Result<TResult>> Handle(TCommand command, CancellationToken ct)
    {
        Received.Add(command);
        return Task.FromResult(_answer(command));
    }
}

/// <summary>A moderator that answers what the test says: spam when the body says so, otherwise fine, or nothing at all.</summary>
public sealed class ScriptedModerator : IFeedbackModerator
{
    public bool Available { get; set; } = true;
    public bool Answers { get; set; } = true;
    public int Calls { get; private set; }

    public bool IsAvailable => Available;

    public Task<ModerationVerdict?> Screen(Feedback feedback, CancellationToken ct)
    {
        Calls++;
        if (!Answers) return Task.FromResult<ModerationVerdict?>(null);
        var body = feedback.Body.Value;
        var verdict = body.Contains("buy", StringComparison.OrdinalIgnoreCase)
            ? new ModerationVerdict(ScreeningVerdict.Reject, "Advertising, not feedback.")
            : body.Contains("lawyer", StringComparison.OrdinalIgnoreCase)
                ? new ModerationVerdict(ScreeningVerdict.Escalate, "Mentions legal action; a person should read it.")
                : new ModerationVerdict(ScreeningVerdict.Publish, "An ordinary note from a visitor.");
        return Task.FromResult<ModerationVerdict?>(verdict);
    }
}

public sealed class FakeSignInSessionRepository : ISignInSessionRepository
{
    public readonly List<Folio.Domain.Users.SignInSession> Items = new();

    public Task<Folio.Domain.Users.SignInSession?> GetById(SignInSessionId id, CancellationToken ct) =>
        Task.FromResult(Items.FirstOrDefault(s => s.Id == id));

    public Task<IReadOnlyList<Folio.Domain.Users.SignInSession>> ListRecent(
        UserId userId, DateTimeOffset since, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<Folio.Domain.Users.SignInSession>>(Items
            .Where(s => s.UserId == userId && s.EndedAt == null && s.LastSeenAt > since)
            .OrderByDescending(s => s.LastSeenAt)
            .ToList());

    public Task<bool> AnySince(UserId userId, DateTimeOffset since, CancellationToken ct) =>
        Task.FromResult(Items.Any(s => s.UserId == userId && s.LastSeenAt > since));

    public Task<bool> KnowsDevice(UserId userId, string deviceDigest, DateTimeOffset since, CancellationToken ct) =>
        Task.FromResult(Items.Any(s => s.UserId == userId && s.DeviceDigest == deviceDigest && s.LastSeenAt > since));

    /// <summary>The cookie check's read; no use case asks for it, so these suites never reach it.</summary>
    public Task<(Folio.Domain.Users.SignInSession Session, Folio.Domain.Users.User Account)?> GetWithAccount(
        SignInSessionId id, CancellationToken ct) =>
        Task.FromResult<(Folio.Domain.Users.SignInSession, Folio.Domain.Users.User)?>(null);

    /// <summary>The aggregate's own rule, at the moment the statement would have run.</summary>
    public Task Touch(SignInSessionId id, DateTimeOffset now, CancellationToken ct)
    {
        Items.FirstOrDefault(s => s.Id == id)?.Touch(new Folio.TestKit.FixedClock { UtcNow = now });
        return Task.CompletedTask;
    }

    public Task<int> EndOnDevice(UserId userId, string deviceDigest, DateTimeOffset at, CancellationToken ct)
    {
        var open = Items.Where(s => s.UserId == userId && s.DeviceDigest == deviceDigest && s.EndedAt == null).ToList();
        foreach (var s in open) s.End(new Folio.TestKit.FixedClock { UtcNow = at });
        return Task.FromResult(open.Count);
    }

    public Task<int> Forget(UserId userId, DateTimeOffset? before, CancellationToken ct) =>
        Task.FromResult(Items.RemoveAll(s => s.UserId == userId && (before == null || s.LastSeenAt < before)));

    public void Add(Folio.Domain.Users.SignInSession session) => Items.Add(session);
}
