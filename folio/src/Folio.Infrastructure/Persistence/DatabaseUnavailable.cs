using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Folio.Infrastructure.Persistence;

/// <summary>
/// What a database that is not there looks like, by provider.
///
/// <para>SPEC 9's degradation matrix gives the DB row one answer - 503 with a retry-after - and
/// the API's exception handler is where that answer is written. What it cannot know is which
/// exceptions mean "the database is down" rather than "the query is wrong": that is a fact about
/// SQLite and SQL Server, so it lives here, next to the providers, and the handler asks.</para>
///
/// <para>The list is deliberately narrow. A connectivity failure is one a retry can fix; a
/// constraint violation or a bad column is not, and answering 503 to those would invite a client
/// to retry a request that will fail the same way forever while the real fault reads as an
/// outage in the logs.</para>
/// </summary>
public static class DatabaseUnavailable
{
    /// <summary>
    /// SQLite's result codes for "could not get to the file": busy, locked, an I/O error, cannot
    /// open, and not a database - the last being what a half-restored or truncated file reports.
    /// </summary>
    private static readonly HashSet<int> SqliteCodes = new() { 5, 6, 10, 14, 26 };

    /// <summary>
    /// SQL Server's error numbers for a connection that could not be made or did not survive:
    /// timeouts, the network paths, the named-pipe and TCP failures, the login-time database
    /// states, and Azure's throttling and unavailability numbers. <c>IsTransient</c> covers most
    /// of them on a current client; the list is what it covered before, and what it misses.
    /// </summary>
    private static readonly HashSet<int> SqlServerNumbers = new()
    {
        -2, -1, 2, 53, 40, 64, 121, 233, 1232, 4060, 10053, 10054, 10060, 10061, 11001,
        40197, 40501, 40613, 49918, 49919, 49920,
    };

    /// <summary>
    /// True when the exception, or anything it wraps, is the database being unreachable.
    /// </summary>
    public static bool Matches(Exception? exception)
    {
        for (var e = exception; e is not null; e = e.InnerException)
        {
            switch (e)
            {
                case SqliteException sqlite when SqliteCodes.Contains(sqlite.SqliteErrorCode):
                case SqlException sql when sql.IsTransient || SqlServerNumbers.Contains(sql.Number):
                // On Linux the managed network layer reports a server it could not reach as number
                // 0 at severity 20 ("TCP Provider, error: 40"), not as the Windows socket errors
                // above, and IsTransient says no. Number 0 is an error the client raised itself,
                // and severity 20 and up ends the connection: together, the server was not there.
                case SqlException { Number: 0, Class: >= 20 }:
                case TimeoutException:
                    return true;

                case AggregateException aggregate when aggregate.InnerExceptions.Any(Matches):
                    return true;

                // EF wraps a failed save and a failed retry; the cause is underneath, and the loop
                // reaches it. Named here so the intent is visible, not because it changes the walk.
                case DbUpdateException:
                    continue;
            }
        }

        return false;
    }
}
