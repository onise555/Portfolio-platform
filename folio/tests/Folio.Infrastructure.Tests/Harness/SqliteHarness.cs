using Folio.Infrastructure.Outbox;
using Folio.Infrastructure.Persistence;
using Folio.TestKit;
using Folio.Infrastructure.Persistence.Projections;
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
                new OutboxSaveChangesInterceptor(),
                new ProjectionSyncInterceptor(),
                new TimestampInterceptor(new FixedClock()))
            .Options;
        return new FolioDbContext(options);
    }

    /// <summary>
    /// One value straight out of SQLite, bypassing EF entirely.
    ///
    /// <para>An assertion about the shape of a stored payload has to read the stored bytes.
    /// Going back through the model would re-run the same converter that wrote them, so the
    /// test would agree with itself no matter what shape had actually been written.</para>
    /// </summary>
    public async Task<string?> ScalarAsync(string sql)
    {
        await using var command = _connection.CreateCommand();
        command.CommandText = sql;
        return await command.ExecuteScalarAsync() as string;
    }

    public void Dispose() => _connection.Dispose();
}
