using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Domain.Common;
using Folio.Domain.Media;
using Microsoft.EntityFrameworkCore;

namespace Folio.Infrastructure.Persistence.Repositories;

public sealed class MediaAssetRepository : IMediaAssetRepository
{
    private readonly FolioDbContext _db;

    public MediaAssetRepository(FolioDbContext db) => _db = db;

    public Task<MediaAsset?> GetById(MediaId id, CancellationToken ct) =>
        _db.MediaAssets.FirstOrDefaultAsync(m => m.Id == id, ct);

    public async Task<IReadOnlyList<MediaAsset>> GetByIds(IReadOnlyList<MediaId> ids, CancellationToken ct) =>
        await _db.MediaAssets.AsNoTracking().Where(m => ids.Contains(m.Id)).ToListAsync(ct);

    public async Task<Page<MediaAsset>> List(
        UserId ownerId, MediaKind? kind, PageRequest page, CancellationToken ct, string? text = null)
    {
        var query = _db.MediaAssets.AsNoTracking().Where(m => m.OwnerId == ownerId);
        if (kind is { } value) query = query.Where(m => m.Kind == value);
        if (!string.IsNullOrWhiteSpace(text))
        {
            var pattern = LikePattern.Contains(text.Trim());
            query = query.Where(m => EF.Functions.Like(m.StorageKey, pattern, LikePattern.Escaper)
                                     || (m.Title != null && EF.Functions.Like(m.Title, pattern, LikePattern.Escaper))
                                     || (m.OriginalFileName != null && EF.Functions.Like(m.OriginalFileName, pattern, LikePattern.Escaper))
                                     || (m.AltText != null && EF.Functions.Like(m.AltText, pattern, LikePattern.Escaper)));
        }

        var total = await query.CountAsync(ct);
        if (total == 0) return Page<MediaAsset>.Empty(page);

        var items = await query
            .OrderBy(m => m.StorageKey)
            .Skip(page.Skip)
            .Take(page.Size)
            .ToListAsync(ct);

        return new Page<MediaAsset>(items, total, page.Number, page.Size);
    }

    public void Add(MediaAsset asset) => _db.MediaAssets.Add(asset);
    public void Remove(MediaAsset asset) => _db.MediaAssets.Remove(asset);
}
