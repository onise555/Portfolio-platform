using Folio.Infrastructure.Audit;
using Folio.Infrastructure.Outbox;
using Folio.Infrastructure.Persistence;
using Folio.Infrastructure.Persistence.Projections;
using Folio.TestKit;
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

    /// <summary>The clock the timestamps are stamped by; a test advances it to order its changes.</summary>
    public FixedClock Clock { get; } = new();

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
                new TimestampInterceptor(Clock),

                // For the same reason the counter is here, and it was missing for longer: the
                // audit log is registered in DI and was exercised by nothing. Every write in this
                // suite ran without it, so "the audit log works" was an untested claim about
                // production behaviour that no test could have contradicted.
                new AuditSaveChangesInterceptor(new HarnessUser(), new FixedClock()),

                // Registered here as well as in DI, or a budget test against this harness would
                // count nothing and pass for the wrong reason.
                new QueryCountingInterceptor())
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

/// <summary>
/// A known actor, so an audit row can be asserted to carry one. A null actor is a legitimate
/// production state - a background job has no user - but it is not the case worth pinning here.
/// </summary>
internal sealed class HarnessUser : Folio.Application.Abstractions.ICurrentUser
{
    public static readonly Guid Id = new("11111111-2222-3333-4444-555555555555");

    public Guid? UserId => Id;
}
