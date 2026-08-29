using Folio.Infrastructure.Outbox;
using Folio.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Folio.Infrastructure.Tests;

/// <summary>
/// One shared in-memory SQLite connection: the schema lives as long as the connection,
/// while each NewContext() gives a fresh change tracker — that is what makes a real
/// round-trip assertion possible (save with one context, read with another).
/// </summary>
public sealed class SqliteHarness : IDisposable
{
    private readonly SqliteConnection _connection;

    public SqliteHarness()
    {
        _connection = new SqliteConnection("Filename=:memory:");
        _connection.Open();

        using var db = NewContext();
        db.Database.EnsureCreated();
    }

    public FolioDbContext NewContext()
    {
        var options = new DbContextOptionsBuilder<FolioDbContext>()
            .UseSqlite(_connection)
            .AddInterceptors(
                new ConcurrencyStampInterceptor(),
                new OutboxSaveChangesInterceptor())
            .Options;
        return new FolioDbContext(options);
    }

    public void Dispose() => _connection.Dispose();
}
