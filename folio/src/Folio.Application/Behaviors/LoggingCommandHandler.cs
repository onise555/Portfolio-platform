using System.Diagnostics;
using Folio.Application.Abstractions;
using Folio.Domain.Common;
using Microsoft.Extensions.Logging;

namespace Folio.Application.Behaviors;

/// <summary>
/// The cross-cutting layer a hand-rolled dispatcher does not get for free. Every command is
/// timed and its outcome recorded once, in one place — so "which use case is slow" and "what
/// failed and why" are log queries rather than investigations.
///
/// Failures log at Warning, not Error: a rejected invariant is the system working correctly.
/// </summary>
public sealed class LoggingCommandHandler<TCommand, TResult> : ICommandHandler<TCommand, TResult>
    where TCommand : ICommand<TResult>
{
    private const int SlowMilliseconds = 500;

    private readonly ICommandHandler<TCommand, TResult> _inner;
    private readonly ILogger<LoggingCommandHandler<TCommand, TResult>> _logger;

    public LoggingCommandHandler(
        ICommandHandler<TCommand, TResult> inner,
        ILogger<LoggingCommandHandler<TCommand, TResult>> logger)
    {
        _inner = inner;
        _logger = logger;
    }

    public async Task<Result<TResult>> Handle(TCommand command, CancellationToken ct)
    {
        var name = typeof(TCommand).Name;
        var started = Stopwatch.GetTimestamp();

        try
        {
            var result = await _inner.Handle(command, ct);
            var elapsed = Stopwatch.GetElapsedTime(started);

            if (result.IsFailure)
                _logger.LogWarning("{UseCase} rejected: {Code} ({ElapsedMs} ms)",
                    name, result.Error.Code, (int)elapsed.TotalMilliseconds);
            else if (elapsed.TotalMilliseconds >= SlowMilliseconds)
                _logger.LogWarning("{UseCase} succeeded but took {ElapsedMs} ms",
                    name, (int)elapsed.TotalMilliseconds);
            else
                _logger.LogDebug("{UseCase} succeeded ({ElapsedMs} ms)",
                    name, (int)elapsed.TotalMilliseconds);

            return result;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "{UseCase} threw after {ElapsedMs} ms",
                name, (int)Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            throw;
        }
    }
}
