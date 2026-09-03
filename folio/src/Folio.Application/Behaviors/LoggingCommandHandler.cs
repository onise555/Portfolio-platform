using System.Diagnostics;
using Folio.Application.Abstractions;
using Folio.Application.Common;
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

        // The architecture asks for use case, actor, duration and result code. The actor was the
        // one of the four that was missing, and it is the one that turns "something was rejected"
        // into "this account was rejected" when a log is read during an incident.
        var actor = CommandActor.Of(command) ?? "anonymous";
        var started = Stopwatch.GetTimestamp();

        try
        {
            var result = await _inner.Handle(command, ct);
            var elapsed = Stopwatch.GetElapsedTime(started);

            // The same measurement, exported rather than only written down. A log line answers
            // "why was this one slow"; a histogram answers "is it getting slower", and the
            // duration is already in hand either way.
            FolioMetrics.RecordCommand(name, result.IsSuccess, elapsed.TotalMilliseconds);

            if (result.IsFailure)
                _logger.LogWarning("{UseCase} by {Actor} rejected: {Code} ({ElapsedMs} ms)",
                    name, actor, result.Error.Code, (int)elapsed.TotalMilliseconds);
            else if (elapsed.TotalMilliseconds >= SlowMilliseconds)
                _logger.LogWarning("{UseCase} by {Actor} succeeded but took {ElapsedMs} ms",
                    name, actor, (int)elapsed.TotalMilliseconds);
            else
                _logger.LogDebug("{UseCase} by {Actor} succeeded ({ElapsedMs} ms)",
                    name, actor, (int)elapsed.TotalMilliseconds);

            return result;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            var elapsed = Stopwatch.GetElapsedTime(started);

            // Recorded on the way out as well. A use case that throws is the one most worth
            // having a duration for, and leaving it out would make the histogram quietly describe
            // only the requests that went well.
            FolioMetrics.RecordCommand(name, succeeded: false, elapsed.TotalMilliseconds);

            _logger.LogError(ex, "{UseCase} by {Actor} threw after {ElapsedMs} ms",
                name, actor, (int)elapsed.TotalMilliseconds);
            throw;
        }
    }
}
