using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Folio.Infrastructure.Persistence;

/// <summary>
/// Counts the SQL commands actually executed, so a per-route budget can be a test.
///
/// <para>ARCHITECTURE 06 sets budgets - two queries for a case study, three for any write - and
/// then says the thing that makes them real: <em>a budget is only a budget when it is a test</em>.
/// Counted here rather than measured with a profiler, because an N+1 that only a profiler can
/// find is an N+1 that reaches production first.</para>
///
/// <para>An <see cref="AsyncLocal{T}"/> rather than a field: one interceptor instance serves
/// every request in the process, and a shared counter would report the whole application's
/// traffic to whichever request happened to read it.</para>
/// </summary>
public sealed class QueryCountingInterceptor : DbCommandInterceptor
{
    private static readonly AsyncLocal<Counter?> Current = new();

    /// <summary>
    /// Starts counting for the current logical call, and returns the counter to read afterwards.
    /// Counting is off until somebody asks: the interceptor is always registered, and doing
    /// nothing is what it does on a request nobody is measuring.
    /// </summary>
    public static Counter Begin()
    {
        var counter = new Counter();
        Current.Value = counter;
        return counter;
    }

    public static void End() => Current.Value = null;

    public override InterceptionResult<DbDataReader> ReaderExecuting(
        DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result)
    {
        Current.Value?.Add(command.CommandText);
        return result;
    }

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
        CancellationToken cancellationToken = default)
    {
        Current.Value?.Add(command.CommandText);
        return ValueTask.FromResult(result);
    }

    public override InterceptionResult<int> NonQueryExecuting(
        DbCommand command, CommandEventData eventData, InterceptionResult<int> result)
    {
        Current.Value?.Add(command.CommandText);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        Current.Value?.Add(command.CommandText);
        return ValueTask.FromResult(result);
    }

    public override InterceptionResult<object> ScalarExecuting(
        DbCommand command, CommandEventData eventData, InterceptionResult<object> result)
    {
        Current.Value?.Add(command.CommandText);
        return result;
    }

    public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<object> result,
        CancellationToken cancellationToken = default)
    {
        Current.Value?.Add(command.CommandText);
        return ValueTask.FromResult(result);
    }

    /// <summary>
    /// What ran, and how much of it. The statements are kept because a failing budget is useless
    /// without them: "this route ran nine queries" sends somebody hunting, and "it ran the same
    /// SELECT eight times" is the answer.
    /// </summary>
    public sealed class Counter
    {
        private readonly List<string> _statements = [];
        private readonly object _gate = new();

        public int Count
        {
            get { lock (_gate) return _statements.Count; }
        }

        public IReadOnlyList<string> Statements
        {
            get { lock (_gate) return _statements.ToList(); }
        }

        internal void Add(string sql)
        {
            // Collapsed to one line so a failure message is readable in a terminal.
            var normalised = string.Join(' ', sql.Split(
                new[] { '\n', '\r', '\t' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

            lock (_gate) _statements.Add(normalised.Length > 160 ? normalised[..160] + "…" : normalised);
        }
    }
}
