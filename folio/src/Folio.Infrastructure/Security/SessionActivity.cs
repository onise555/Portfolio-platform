using System.Collections.Concurrent;
using Folio.Application.Abstractions;
using Folio.Domain.Common;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Folio.Infrastructure.Security;

/// <summary>
/// The in-memory half of <see cref="ISessionActivity"/>: the latest moment each session was seen,
/// waiting to be written. One entry per session however many requests it made, so the work a
/// flush does is bounded by how many browsers are signed in, not by how busy they were.
/// </summary>
public sealed class SessionActivity : ISessionActivity
{
    private readonly ConcurrentDictionary<SignInSessionId, DateTimeOffset> _pending = new();

    public void Seen(SignInSessionId sessionId, DateTimeOffset at) =>
        _pending.AddOrUpdate(sessionId, at, (_, earlier) => at > earlier ? at : earlier);

    /// <summary>Takes everything noted so far, leaving the buffer empty for what comes next.</summary>
    public IReadOnlyList<KeyValuePair<SignInSessionId, DateTimeOffset>> Drain()
    {
        var taken = new List<KeyValuePair<SignInSessionId, DateTimeOffset>>();

        foreach (var id in _pending.Keys)
            if (_pending.TryRemove(id, out var at))
                taken.Add(new(id, at));

        return taken;
    }
}

/// <summary>
/// Writes what <see cref="SessionActivity"/> noted, every <see cref="Interval"/>, and once more on
/// the way down so a deploy does not lose the last minute.
/// </summary>
public sealed class SessionActivityWriter : BackgroundService
{
    /// <summary>Well inside the five minutes "last seen" is kept to, so nothing it shows is late by more than that.</summary>
    public static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);

    private readonly SessionActivity _activity;
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<SessionActivityWriter> _logger;

    public SessionActivityWriter(SessionActivity activity, IServiceScopeFactory scopes, ILogger<SessionActivityWriter> logger)
    {
        _activity = activity;
        _scopes = scopes;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(Interval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }

            await Flush(CancellationToken.None);
        }

        // The last minute, written on the way down rather than dropped with the process.
        await Flush(CancellationToken.None);
    }

    /// <summary>Writes every noted moment; returns how many sessions it touched.</summary>
    public async Task<int> Flush(CancellationToken ct)
    {
        var seen = _activity.Drain();
        if (seen.Count == 0) return 0;

        try
        {
            using var scope = _scopes.CreateScope();
            var sessions = scope.ServiceProvider.GetRequiredService<ISignInSessionRepository>();

            foreach (var (id, at) in seen)
                await sessions.Touch(id, at, ct);

            return seen.Count;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Bookkeeping, not a duty: a database that is down now costs the screen a minute of
            // "last seen", and the next request from each session notes it again.
            _logger.LogWarning(ex, "{Count} session(s) were not marked as seen; they will be on their next request.", seen.Count);
            return 0;
        }
    }
}
