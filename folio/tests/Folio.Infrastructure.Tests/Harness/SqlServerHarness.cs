using Folio.Infrastructure.Audit;
using Folio.Infrastructure.Outbox;
using Folio.Infrastructure.Persistence;
using Folio.Infrastructure.Persistence.Projections;
using Folio.TestKit;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Folio.Infrastructure.Tests;

/// <summary>
/// A real SQL Server database, created from the migrations and dropped afterwards.
///
/// <para>Two things only this can check. The first is the migrations themselves: the SQLite
/// harness calls <c>EnsureCreated</c>, which builds the schema from the model and never runs a
/// single migration - so until this existed, no test had ever executed the SQL that production
/// actually applies. The second is everything SQLite is too forgiving about: column types,
/// index widths, `datetimeoffset` precision, and the string comparisons that SQLite does
/// case-sensitively and SQL Server does not.</para>
///
/// <para>Skipped rather than failed when no server is reachable, and it says which - a suite
/// that silently passed on a missing database would be worse than one that never ran.</para>
/// </summary>
public sealed class SqlServerHarness : IAsyncDisposable
{
    private const string Master =
        @"Server=(localdb)\MSSQLLocalDB;Database=master;Integrated Security=true;TrustServerCertificate=true";

    private readonly string _database;
    private readonly string _connectionString;

    private SqlServerHarness(string database, string connectionString)
    {
        _database = database;
        _connectionString = connectionString;
    }

    /// <summary>
    /// Null when no server answers. The caller reports the skip; nothing here throws, because a
    /// developer without LocalDB should still get a green run of everything else.
    /// </summary>
    public static async Task<SqlServerHarness?> TryCreate(string database)
    {
        var connectionString =
            $@"Server=(localdb)\MSSQLLocalDB;Database={database};Integrated Security=true;TrustServerCertificate=true";

        try
        {
            await using var connection = new SqlConnection(Master);
            await connection.OpenAsync();

            await Execute(connection,
                $"IF DB_ID('{database}') IS NOT NULL BEGIN "
                + $"ALTER DATABASE [{database}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; "
                + $"DROP DATABASE [{database}]; END");

            await Execute(connection, $"CREATE DATABASE [{database}]");
        }
        catch (Exception ex) when (ex is SqlException or InvalidOperationException or PlatformNotSupportedException)
        {
            return null;
        }

        return new SqlServerHarness(database, connectionString);
    }

    public FolioDbContext NewContext()
    {
        var options = new DbContextOptionsBuilder<FolioDbContext>()
            .UseSqlServer(_connectionString,
                o => o.MigrationsAssembly(FolioDbContextFactory.SqlServerMigrations))
            .AddInterceptors(
                new ConcurrencyStampInterceptor(),
                new OutboxSaveChangesInterceptor(),
                new ProjectionSyncInterceptor(),
                new TimestampInterceptor(new FixedClock()),
                new AuditSaveChangesInterceptor(new HarnessUser(), new FixedClock()),

                // Registered here as well as in DI, or a budget test against this harness would
                // count nothing and pass for the wrong reason.
                new QueryCountingInterceptor())
            .Options;

        return new FolioDbContext(options);
    }

    /// <summary>One value straight out of SQL Server, bypassing EF and its converters.</summary>
    public async Task<object?> ScalarAsync(string sql)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();

        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        return await command.ExecuteScalarAsync();
    }

    public async ValueTask DisposeAsync()
    {
        // Pools hold connections open, and SQL Server will not drop a database that has any.
        SqlConnection.ClearAllPools();

        try
        {
            await using var connection = new SqlConnection(Master);
            await connection.OpenAsync();

            await Execute(connection,
                $"IF DB_ID('{_database}') IS NOT NULL BEGIN "
                + $"ALTER DATABASE [{_database}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; "
                + $"DROP DATABASE [{_database}]; END");
        }
        catch (SqlException)
        {
            // A leftover test database is untidy, not wrong, and the next run drops it anyway.
        }
    }

    private static async Task Execute(SqlConnection connection, string sql)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync();
    }
}
