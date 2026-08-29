using System.Diagnostics;
using Folio.Application.Abstractions;
using Folio.Domain.Common;
using Microsoft.Extensions.Logging;

namespace Folio.Application.Behaviors;

public sealed class LoggingQueryHandler<TQuery, TResult> : IQueryHandler<TQuery, TResult>
    where TQuery : IQuery<TResult>
{
    private const int SlowMilliseconds = 300;

    private readonly IQueryHandler<TQuery, TResult> _inner;
    private readonly ILogger<LoggingQueryHandler<TQuery, TResult>> _logger;

    public LoggingQueryHandler(
        IQueryHandler<TQuery, TResult> inner,
        ILogger<LoggingQueryHandler<TQuery, TResult>> logger)
    {
        _inner = inner;
        _logger = logger;
    }

    public async Task<Result<TResult>> Handle(TQuery query, CancellationToken ct)
    {
        var name = typeof(TQuery).Name;
        var started = Stopwatch.GetTimestamp();

        var result = await _inner.Handle(query, ct);
        var elapsed = Stopwatch.GetElapsedTime(started);

        // A read that crosses the budget is the earliest signal of a missing index.
        if (elapsed.TotalMilliseconds >= SlowMilliseconds)
            _logger.LogWarning("{Query} took {ElapsedMs} ms — over the read budget",
                name, (int)elapsed.TotalMilliseconds);

        return result;
    }
}
