using Folio.Application.Abstractions;
using Folio.Domain.Common;
using Folio.Domain.Media;
using Folio.Domain.Site;

namespace Folio.Application.Tests;

// The management layer's ports, in memory. `Page` is qualified throughout: the pagination type
// of the same name lives in this namespace, and the aggregate is the one meant here.

public sealed class FakeSiteSettingsRepository : ISiteSettingsRepository
{
    public readonly Dictionary<PortfolioId, SiteSettings> Items = new();

    public Task<SiteSettings?> ForPortfolio(PortfolioId portfolioId, CancellationToken ct) =>
        Task.FromResult<SiteSettings?>(Items.TryGetValue(portfolioId, out var s) ? s : null);

    public void Add(SiteSettings settings) => Items[settings.PortfolioId] = settings;
}

public sealed class FakePageRepository : IPageRepository
{
    public readonly Dictionary<PageId, Domain.Pages.Page> Items = new();

    public Task<Domain.Pages.Page?> GetById(PageId id, CancellationToken ct) =>
        Task.FromResult<Domain.Pages.Page?>(Items.TryGetValue(id, out var p) ? p : null);

    public Task<Domain.Pages.Page?> GetBySlug(PortfolioId portfolioId, string slug, CancellationToken ct) =>
        Task.FromResult(Items.Values.FirstOrDefault(
            p => p.PortfolioId == portfolioId
                 && string.Equals(p.Slug.Value, slug, StringComparison.OrdinalIgnoreCase)));

    public Task<bool> SlugExists(PortfolioId portfolioId, string slug, CancellationToken ct) =>
        Task.FromResult(Items.Values.Any(
            p => p.PortfolioId == portfolioId
                 && string.Equals(p.Slug.Value, slug, StringComparison.OrdinalIgnoreCase)));

    public Task<IReadOnlyList<Domain.Pages.Page>> ListByPortfolio(
        PortfolioId portfolioId, bool publishedOnly, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<Domain.Pages.Page>>(Items.Values
            .Where(p => p.PortfolioId == portfolioId
                        && (!publishedOnly || p.State == Domain.Work.PublicationState.Published))
            .OrderBy(p => p.Order)
            .ThenBy(p => p.Title, StringComparer.Ordinal)
            .ToList());

    public void Add(Domain.Pages.Page page) => Items[page.Id] = page;
    public void Remove(Domain.Pages.Page page) => Items.Remove(page.Id);
}

public sealed class FakeRedirectRepository : IRedirectRepository
{
    public readonly Dictionary<RedirectId, Redirect> Items = new();

    public Task<Redirect?> GetById(RedirectId id, CancellationToken ct) =>
        Task.FromResult<Redirect?>(Items.TryGetValue(id, out var r) ? r : null);

    /// <summary>
    /// Matches on the stored path exactly, which is the point: the caller is expected to have
    /// normalised. A fake that was lenient here would hide the bug the real query would have.
    /// </summary>
    public Task<Redirect?> ForPath(PortfolioId portfolioId, string fromPath, CancellationToken ct) =>
        Task.FromResult(Items.Values.FirstOrDefault(
            r => r.PortfolioId == portfolioId && string.Equals(r.FromPath, fromPath, StringComparison.Ordinal)));

    public Task<IReadOnlyList<Redirect>> ListByPortfolio(PortfolioId portfolioId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<Redirect>>(
            Items.Values.Where(r => r.PortfolioId == portfolioId).ToList());

    public void Add(Redirect redirect) => Items[redirect.Id] = redirect;
    public void Remove(Redirect redirect) => Items.Remove(redirect.Id);
}

public sealed class FakeSpecPresetRepository : ISpecPresetRepository
{
    public readonly Dictionary<SpecPresetId, SpecPreset> Items = new();

    public Task<SpecPreset?> GetById(SpecPresetId id, CancellationToken ct) =>
        Task.FromResult<SpecPreset?>(Items.TryGetValue(id, out var p) ? p : null);

    public Task<IReadOnlyList<SpecPreset>> ListByPortfolio(PortfolioId portfolioId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<SpecPreset>>(
            Items.Values.Where(p => p.PortfolioId == portfolioId).ToList());

    public void Add(SpecPreset preset) => Items[preset.Id] = preset;
    public void Remove(SpecPreset preset) => Items.Remove(preset.Id);
}

public sealed class FakeMediaUploadRepository : IMediaUploadRepository
{
    public readonly Dictionary<MediaUploadId, MediaUpload> Items = new();

    public Task<MediaUpload?> GetById(MediaUploadId id, CancellationToken ct) =>
        Task.FromResult<MediaUpload?>(Items.TryGetValue(id, out var u) ? u : null);

    public Task<IReadOnlyList<MediaUpload>> ListStartedBefore(DateTimeOffset cutoff, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<MediaUpload>>(Items.Values.Where(u => u.StartedAt < cutoff).ToList());

    public void Add(MediaUpload upload) => Items[upload.Id] = upload;
    public void Remove(MediaUpload upload) => Items.Remove(upload.Id);
}

/// <summary>The parts in memory; Assemble concatenates them in index order.</summary>
public sealed class FakeUploadStaging : IUploadStaging
{
    public readonly Dictionary<(Guid Upload, int Index), byte[]> Parts = new();
    public readonly HashSet<Guid> Discarded = new();

    public async Task SavePart(Guid uploadId, int index, Stream content, CancellationToken ct)
    {
        using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, ct);
        Parts[(uploadId, index)] = buffer.ToArray();
    }

    public Task<Stream> Assemble(Guid uploadId, int partCount, CancellationToken ct)
    {
        var whole = new MemoryStream();
        for (var i = 0; i < partCount; i++) whole.Write(Parts[(uploadId, i)]);
        whole.Position = 0;
        return Task.FromResult<Stream>(whole);
    }

    public Task Discard(Guid uploadId, CancellationToken ct)
    {
        Discarded.Add(uploadId);
        foreach (var key in Parts.Keys.Where(k => k.Upload == uploadId).ToList()) Parts.Remove(key);
        return Task.CompletedTask;
    }
}

public sealed class FakeMediaCollectionRepository : IMediaCollectionRepository
{
    public readonly Dictionary<MediaCollectionId, MediaCollection> Items = new();

    public Task<MediaCollection?> GetById(MediaCollectionId id, CancellationToken ct) =>
        Task.FromResult<MediaCollection?>(Items.TryGetValue(id, out var c) ? c : null);

    public Task<IReadOnlyList<MediaCollection>> ListByOwner(UserId ownerId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<MediaCollection>>(
            Items.Values.Where(c => c.OwnerId == ownerId).ToList());

    public void Add(MediaCollection collection) => Items[collection.Id] = collection;
    public void Remove(MediaCollection collection) => Items.Remove(collection.Id);
}

/// <summary>
/// The cascade, against the in-memory repositories.
///
/// <para>It actually removes rather than pretending to. A fake that returned without doing
/// anything would let every "and everything under it went too" assertion pass on a handler that
/// deleted one row - which is the exact defect this port was introduced to close.</para>
/// </summary>
public sealed class FakePortfolioCascade : IPortfolioCascade
{
    private readonly TestWorld _world;

    public FakePortfolioCascade(TestWorld world) => _world = world;

    public Task Erase(PortfolioId portfolioId, CancellationToken ct)
    {
        Drop(_world.Work.Items, w => w.Value.PortfolioId == portfolioId);
        Drop(_world.Feedback.Items, f => f.Value.PortfolioId == portfolioId);
        Drop(_world.Links.Items, l => l.Value.PortfolioId == portfolioId);
        Drop(_world.Themes.Items, t => t.Value.PortfolioId == portfolioId);
        Drop(_world.Threads.Items, t => t.Value.PortfolioId == portfolioId);
        Drop(_world.Pages.Items, p => p.Value.PortfolioId == portfolioId);
        Drop(_world.SiteRedirects.Items, r => r.Value.PortfolioId == portfolioId);
        Drop(_world.Presets.Items, p => p.Value.PortfolioId == portfolioId);
        Drop(_world.Settings.Items, x => x.Value.PortfolioId == portfolioId);

        return Task.CompletedTask;
    }

    private static void Drop<TKey, TValue>(
        Dictionary<TKey, TValue> items, Func<KeyValuePair<TKey, TValue>, bool> mine)
        where TKey : notnull
    {
        foreach (var key in items.Where(mine).Select(pair => pair.Key).ToList())
            items.Remove(key);
    }
}
