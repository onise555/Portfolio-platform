using Folio.Application.Abstractions;
using Folio.Domain.Common;
using Folio.Domain.Media;
using Microsoft.EntityFrameworkCore;

namespace Folio.Infrastructure.Persistence.Repositories;

public sealed class MediaUploadRepository : IMediaUploadRepository
{
    private readonly FolioDbContext _db;

    public MediaUploadRepository(FolioDbContext db) => _db = db;

    public Task<MediaUpload?> GetById(MediaUploadId id, CancellationToken ct) =>
        _db.MediaUploads.FirstOrDefaultAsync(u => u.Id == id, ct);

    public async Task<IReadOnlyList<MediaUpload>> ListStartedBefore(DateTimeOffset cutoff, CancellationToken ct) =>
        await _db.MediaUploads.Where(u => u.StartedAt < cutoff).ToListAsync(ct);

    public void Add(MediaUpload upload) => _db.MediaUploads.Add(upload);
    public void Remove(MediaUpload upload) => _db.MediaUploads.Remove(upload);
}
