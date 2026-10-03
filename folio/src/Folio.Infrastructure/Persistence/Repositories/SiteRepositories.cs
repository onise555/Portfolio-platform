using Folio.Application.Abstractions;
using Folio.Domain.Assistant;
using Folio.Domain.Common;
using Folio.Domain.Media;
using Folio.Domain.Notifications;
using Folio.Domain.Pages;
using Folio.Domain.Site;
using Microsoft.EntityFrameworkCore;

namespace Folio.Infrastructure.Persistence.Repositories;

/// <summary>
/// The management layer's reads. All of them are small and portfolio-scoped by nature, so none
/// pages: a site has one settings row, a handful of standing pages, and a redirect list that
/// stops being useful long before it stops fitting in memory.
/// </summary>
public sealed class SiteSettingsRepository : ISiteSettingsRepository
{
    private readonly FolioDbContext _db;

    public SiteSettingsRepository(FolioDbContext db) => _db = db;

    public Task<SiteSettings?> ForPortfolio(PortfolioId portfolioId, CancellationToken ct) =>
        _db.SiteSettings.FirstOrDefaultAsync(s => s.PortfolioId == portfolioId, ct);

    public void Add(SiteSettings settings) => _db.SiteSettings.Add(settings);
}

public sealed class PageRepository : IPageRepository
{
    private readonly FolioDbContext _db;

    public PageRepository(FolioDbContext db) => _db = db;

    public Task<Page?> GetById(PageId id, CancellationToken ct) =>
        _db.Pages.FirstOrDefaultAsync(p => p.Id == id, ct);

    public Task<Page?> GetBySlug(PortfolioId portfolioId, string slug, CancellationToken ct)
    {
        var parsed = Slug.Create(slug);
        if (parsed.IsFailure) return Task.FromResult<Page?>(null);

        return _db.Pages.AsNoTracking()
            .FirstOrDefaultAsync(p => p.PortfolioId == portfolioId && p.Slug == parsed.Value, ct);
    }

    public Task<bool> SlugExists(PortfolioId portfolioId, string slug, CancellationToken ct)
    {
        var parsed = Slug.Create(slug);
        if (parsed.IsFailure) return Task.FromResult(false);

        return _db.Pages.AnyAsync(p => p.PortfolioId == portfolioId && p.Slug == parsed.Value, ct);
    }

    /// <summary>
    /// Ordered the way a footer reads them. The blocks come with the row: a standing page is a
    /// few paragraphs, and splitting the read would cost a query to save nothing.
    /// </summary>
    public async Task<IReadOnlyList<Page>> ListByPortfolio(
        PortfolioId portfolioId, bool publishedOnly, CancellationToken ct)
    {
        var query = _db.Pages.AsNoTracking().Where(p => p.PortfolioId == portfolioId);

        if (publishedOnly) query = query.Where(p => p.State == Domain.Work.PublicationState.Published);

        return await query.OrderBy(p => p.Order).ThenBy(p => p.Title).ToListAsync(ct);
    }

    public void Add(Page page) => _db.Pages.Add(page);
    public void Remove(Page page) => _db.Pages.Remove(page);
}

public sealed class RedirectRepository : IRedirectRepository
{
    private readonly FolioDbContext _db;

    public RedirectRepository(FolioDbContext db) => _db = db;

    public Task<Redirect?> GetById(RedirectId id, CancellationToken ct) =>
        _db.Redirects.FirstOrDefaultAsync(r => r.Id == id, ct);

    /// <summary>
    /// Tracked, not no-tracking: every hit that resolves also increments the counter, so a read
    /// here is almost always followed by a write.
    /// </summary>
    public Task<Redirect?> ForPath(PortfolioId portfolioId, string fromPath, CancellationToken ct)
    {
        var path = Redirect.NormalisePath(fromPath) ?? string.Empty;

        return _db.Redirects.FirstOrDefaultAsync(
            r => r.PortfolioId == portfolioId && r.FromPath == path, ct);
    }

    public async Task<IReadOnlyList<Redirect>> ListByPortfolio(PortfolioId portfolioId, CancellationToken ct) =>
        await _db.Redirects.AsNoTracking()
            .Where(r => r.PortfolioId == portfolioId)
            .ToListAsync(ct);

    public void Add(Redirect redirect) => _db.Redirects.Add(redirect);
    public void Remove(Redirect redirect) => _db.Redirects.Remove(redirect);
}

public sealed class SpecPresetRepository : ISpecPresetRepository
{
    private readonly FolioDbContext _db;

    public SpecPresetRepository(FolioDbContext db) => _db = db;

    public Task<SpecPreset?> GetById(SpecPresetId id, CancellationToken ct) =>
        _db.SpecPresets.FirstOrDefaultAsync(p => p.Id == id, ct);

    public async Task<IReadOnlyList<SpecPreset>> ListByPortfolio(PortfolioId portfolioId, CancellationToken ct) =>
        await _db.SpecPresets.AsNoTracking()
            .Where(p => p.PortfolioId == portfolioId)
            .ToListAsync(ct);

    public void Add(SpecPreset preset) => _db.SpecPresets.Add(preset);
    public void Remove(SpecPreset preset) => _db.SpecPresets.Remove(preset);
}

public sealed class MediaCollectionRepository : IMediaCollectionRepository
{
    private readonly FolioDbContext _db;

    public MediaCollectionRepository(FolioDbContext db) => _db = db;

    public Task<MediaCollection?> GetById(MediaCollectionId id, CancellationToken ct) =>
        _db.MediaCollections.FirstOrDefaultAsync(c => c.Id == id, ct);

    public async Task<IReadOnlyList<MediaCollection>> ListByOwner(UserId ownerId, CancellationToken ct) =>
        await _db.MediaCollections.AsNoTracking()
            .Where(c => c.OwnerId == ownerId)
            .ToListAsync(ct);

    public void Add(MediaCollection collection) => _db.MediaCollections.Add(collection);
    public void Remove(MediaCollection collection) => _db.MediaCollections.Remove(collection);
}

public sealed class ConversationRepository : IConversationRepository
{
    private readonly FolioDbContext _db;

    public ConversationRepository(FolioDbContext db) => _db = db;

    public Task<Conversation?> GetById(ConversationId id, CancellationToken ct) =>
        _db.Conversations.FirstOrDefaultAsync(c => c.Id == id, ct);

    public async Task<IReadOnlyList<Conversation>> ListByPortfolio(PortfolioId portfolioId, int take, CancellationToken ct) =>
        await _db.Conversations
            .Where(c => c.PortfolioId == portfolioId)
            .OrderByDescending(c => c.LastActivityAt)
            .Take(take)
            .ToListAsync(ct);

    public void Add(Conversation conversation) => _db.Conversations.Add(conversation);
    public void Remove(Conversation conversation) => _db.Conversations.Remove(conversation);
}

public sealed class NotificationSettingsRepository : INotificationSettingsRepository
{
    private readonly FolioDbContext _db;

    public NotificationSettingsRepository(FolioDbContext db) => _db = db;

    public Task<NotificationSettings?> ForPortfolio(PortfolioId portfolioId, CancellationToken ct) =>
        _db.NotificationSettings.FirstOrDefaultAsync(s => s.PortfolioId == portfolioId, ct);

    public void Add(NotificationSettings settings) => _db.NotificationSettings.Add(settings);
}

public sealed class EmailSuppressionRepository : IEmailSuppressionRepository
{
    private readonly FolioDbContext _db;

    public EmailSuppressionRepository(FolioDbContext db) => _db = db;

    public Task<EmailSuppression?> ByAddress(string address, CancellationToken ct) =>
        _db.EmailSuppressions.FirstOrDefaultAsync(s => s.Address == address, ct);

    public async Task<IReadOnlyList<EmailSuppression>> List(CancellationToken ct) =>
        await _db.EmailSuppressions.AsNoTracking().ToListAsync(ct);

    public void Add(EmailSuppression suppression) => _db.EmailSuppressions.Add(suppression);
}
