using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Folio.Infrastructure.Audit;

public sealed class AuditLogReader : IAuditLogReader
{
    private readonly FolioDbContext _db;

    public AuditLogReader(FolioDbContext db) => _db = db;

    public async Task<Page<AuditEntryDto>> List(
        string? entityType, string? entityId, PageRequest page, CancellationToken ct)
    {
        // Visit rows written before sessions left the trail are not read either: the list is
        // the record of changes people made, and a beacon is not one.
        var query = _db.AuditLog.AsNoTracking().Where(a => a.EntityType != nameof(Domain.Visits.VisitSession));

        if (!string.IsNullOrWhiteSpace(entityType)) query = query.Where(a => a.EntityType == entityType);
        if (!string.IsNullOrWhiteSpace(entityId)) query = query.Where(a => a.EntityId == entityId);

        var total = await query.CountAsync(ct);
        if (total == 0) return Page<AuditEntryDto>.Empty(page);

        var rows = await query
            .OrderByDescending(a => a.Sequence)
            .Skip(page.Skip)
            .Take(page.Size)
            .Select(a => new AuditEntryDto(a.Sequence, a.ActorId, a.Action, a.EntityType,
                a.EntityId, a.ChangedProperties, a.At))
            .ToListAsync(ct);

        return new Page<AuditEntryDto>(rows, total, page.Number, page.Size);
    }
}
