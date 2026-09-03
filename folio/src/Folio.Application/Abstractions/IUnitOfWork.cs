namespace Folio.Application.Abstractions;

public interface IUnitOfWork
{
    Task SaveChangesAsync(CancellationToken ct);

    /// <summary>
    /// True when a transaction is already open. The transaction decorator joins rather than
    /// nests: a nested transaction that commits while the outer one later rolls back is the
    /// worst of both worlds.
    /// </summary>
    bool HasActiveTransaction { get; }

    Task BeginTransaction(CancellationToken ct);
    Task CommitTransaction(CancellationToken ct);
    Task RollbackTransaction(CancellationToken ct);
}
