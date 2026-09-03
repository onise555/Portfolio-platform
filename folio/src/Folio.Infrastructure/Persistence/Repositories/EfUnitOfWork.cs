using Folio.Application.Abstractions;
using Microsoft.EntityFrameworkCore.Storage;

namespace Folio.Infrastructure.Persistence.Repositories;

public sealed class EfUnitOfWork : IUnitOfWork
{
    private readonly FolioDbContext _db;
    private IDbContextTransaction? _transaction;

    public EfUnitOfWork(FolioDbContext db) => _db = db;

    public Task SaveChangesAsync(CancellationToken ct) => _db.SaveChangesAsync(ct);

    /// <summary>
    /// Counts a transaction this class opened <em>and</em> one the context already had - a test
    /// harness or an outer command may own it. Either way the decorator must join rather than
    /// nest.
    /// </summary>
    public bool HasActiveTransaction =>
        _transaction is not null || _db.Database.CurrentTransaction is not null;

    public async Task BeginTransaction(CancellationToken ct) =>
        _transaction = await _db.Database.BeginTransactionAsync(ct);

    public async Task CommitTransaction(CancellationToken ct)
    {
        if (_transaction is null) return;

        try
        {
            await _transaction.CommitAsync(ct);
        }
        finally
        {
            // Disposed whatever happened, and the field cleared with it. A transaction object
            // left behind would make HasActiveTransaction lie to the next command on this scope.
            await _transaction.DisposeAsync();
            _transaction = null;
        }
    }

    public async Task RollbackTransaction(CancellationToken ct)
    {
        if (_transaction is null) return;

        try
        {
            await _transaction.RollbackAsync(ct);
        }
        finally
        {
            await _transaction.DisposeAsync();
            _transaction = null;
        }
    }
}
