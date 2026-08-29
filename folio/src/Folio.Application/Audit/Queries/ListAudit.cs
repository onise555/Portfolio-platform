using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;

namespace Folio.Application.Audit;

public sealed record ListAuditQuery(Guid ActorId, string? EntityType, string? EntityId, int? Page, int? Size)
    : IQuery<Page<AuditEntryDto>>;

public sealed class ListAuditHandler : IQueryHandler<ListAuditQuery, Page<AuditEntryDto>>
{
    private readonly IAuditLogReader _audit;
    private readonly IUserRepository _users;

    public ListAuditHandler(IAuditLogReader audit, IUserRepository users)
    {
        _audit = audit;
        _users = users;
    }

    public async Task<Result<Page<AuditEntryDto>>> Handle(ListAuditQuery q, CancellationToken ct)
    {
        // The trail spans every account, so reading it is an instance-level action.
        var admin = await UserAccess.RequireActiveAdministrator(_users, q.ActorId, ct);
        if (admin.IsFailure) return Result<Page<AuditEntryDto>>.Fail(admin.Error);

        return Result<Page<AuditEntryDto>>.Ok(
            await _audit.List(q.EntityType, q.EntityId, PageRequest.Of(q.Page, q.Size), ct));
    }
}
