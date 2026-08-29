using Folio.Application.Common;
using Folio.Application.Contracts;

namespace Folio.Application.Abstractions;

public interface IAuditLogReader
{
    Task<Page<AuditEntryDto>> List(string? entityType, string? entityId, PageRequest page, CancellationToken ct);
}
