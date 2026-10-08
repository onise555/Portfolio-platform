using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Domain.Common;
using Folio.Domain.Feedbacks;
using Microsoft.EntityFrameworkCore;

namespace Folio.Infrastructure.Persistence.Repositories;

public sealed class FeedbackRepository : IFeedbackRepository
{
    private readonly FolioDbContext _db;

    public FeedbackRepository(FolioDbContext db) => _db = db;

    public Task<Feedback?> GetById(FeedbackId id, CancellationToken ct) =>
        _db.Feedbacks.FirstOrDefaultAsync(f => f.Id == id, ct);

    public async Task<Page<Feedback>> ListByPortfolio(
        PortfolioId portfolioId, ModerationStatus? status, PageRequest page, CancellationToken ct,
        FeedbackKind? kind = null)
    {
        var query = _db.Feedbacks.AsNoTracking().Where(f => f.PortfolioId == portfolioId);
        if (status is { } value) query = query.Where(f => f.Status == value);
        if (kind is { } k) query = query.Where(f => f.Kind == k);
        return await Paged(query, page, ct);
    }

    public async Task<Page<Feedback>> ListPublished(
        PortfolioId portfolioId, PageRequest page, CancellationToken ct, WorkItemId? about = null)
    {
        var query = _db.Feedbacks.AsNoTracking()
            .Where(f => f.PortfolioId == portfolioId
                        && f.Status == ModerationStatus.Published
                        && f.Kind != FeedbackKind.PrivateNote);

        if (about is not { } piece) return await Paged(query, page, ct);

        // The target is a JSON column, so "about this piece" is answered over one portfolio's
        // published feedback in memory - bounded, and the same trade the reference guard makes.
        var matching = (await query.ToListAsync(ct))
            .Where(f => f.Target.WorkItemId == piece)
            .OrderByDescending(f => f.SubmittedAt)
            .ToList();

        return matching.Count == 0
            ? Page<Feedback>.Empty(page)
            : new Page<Feedback>(matching.Skip(page.Skip).Take(page.Size).ToList(), matching.Count, page.Number, page.Size);
    }

    public async Task<IReadOnlyList<Feedback>> ListAll(PortfolioId portfolioId, CancellationToken ct) =>
        await _db.Feedbacks.Where(f => f.PortfolioId == portfolioId).ToListAsync(ct);

    public Task<int> CountPending(PortfolioId portfolioId, CancellationToken ct) =>
        _db.Feedbacks.CountAsync(
            f => f.PortfolioId == portfolioId && f.Status == ModerationStatus.Pending, ct);

    private static async Task<Page<Feedback>> Paged(
        IQueryable<Feedback> query, PageRequest page, CancellationToken ct)
    {
        var total = await query.CountAsync(ct);
        if (total == 0) return Page<Feedback>.Empty(page);

        var items = await query
            .OrderByDescending(f => f.SubmittedAt)
            .Skip(page.Skip)
            .Take(page.Size)
            .ToListAsync(ct);

        return new Page<Feedback>(items, total, page.Number, page.Size);
    }

    public void Add(Feedback feedback) => _db.Feedbacks.Add(feedback);
    public void Remove(Feedback feedback) => _db.Feedbacks.Remove(feedback);
}
