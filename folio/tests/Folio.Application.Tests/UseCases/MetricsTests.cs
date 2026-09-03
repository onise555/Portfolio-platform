using System.Diagnostics.Metrics;
using Folio.Application.Abstractions;
using Folio.Application.Behaviors;
using Folio.Application.Common;
using Folio.Domain.Common;
using Folio.TestKit;
using Microsoft.Extensions.Logging.Abstractions;

namespace Folio.Application.Tests;

/// <summary>
/// The metrics ARCHITECTURE 09 names, measured by listening to them rather than by looking at
/// the code that emits them.
///
/// <para>A test that asserts an instrument exists proves nothing: the failure mode here is not a
/// missing <c>Histogram</c>, it is a recording that never happens on the path that matters, or a
/// meter that is never registered with the exporter. So this subscribes a real
/// <see cref="MeterListener"/> - the same mechanism OpenTelemetry itself uses - runs a command
/// through the real decorator, and reads what actually arrived.</para>
/// </summary>
public static class MetricsTests
{
    private sealed record Measurement(string Instrument, double Value, string? UseCase, string? Outcome);

    private sealed record ProbeCommand(bool ShouldFail) : ICommand<bool>;

    private sealed class ProbeHandler : ICommandHandler<ProbeCommand, bool>
    {
        public Task<Result<bool>> Handle(ProbeCommand command, CancellationToken ct) =>
            Task.FromResult(command.ShouldFail
                ? Result<bool>.Fail(new Error("probe.rejected", "No."))
                : Result<bool>.Ok(true));
    }

    public static async Task Run()
    {
        Check.Section("Metrics / the four numbers that get read");

        var seen = new List<Measurement>();
        using var listener = new MeterListener();

        listener.InstrumentPublished = (instrument, l) =>
        {
            if (instrument.Meter.Name == FolioMetrics.MeterName) l.EnableMeasurementEvents(instrument);
        };

        listener.SetMeasurementEventCallback<double>((instrument, value, tags, _) =>
            seen.Add(new Measurement(instrument.Name, value, Tag(tags, "folio.use_case"), Tag(tags, "folio.outcome"))));

        listener.SetMeasurementEventCallback<long>((instrument, value, tags, _) =>
            seen.Add(new Measurement(instrument.Name, value, Tag(tags, "folio.layer"), Tag(tags, "folio.outcome"))));

        listener.Start();

        var decorated = new LoggingCommandHandler<ProbeCommand, bool>(
            new ProbeHandler(), NullLogger<LoggingCommandHandler<ProbeCommand, bool>>.Instance);

        await decorated.Handle(new ProbeCommand(ShouldFail: false), default);
        await decorated.Handle(new ProbeCommand(ShouldFail: true), default);

        var durations = seen.Where(m => m.Instrument == "folio.command.duration").ToList();

        Check.True(durations.Count == 2,
            $"every command through the decorator is timed and exported (got {durations.Count})");
        Check.True(durations.All(d => d.UseCase == nameof(ProbeCommand)),
            "tagged with the use case, so one slow handler can be told from another");
        Check.True(durations.Any(d => d.Outcome == "ok") && durations.Any(d => d.Outcome == "rejected"),
            "and with the outcome, so a rejection is not averaged in with a success");
        Check.True(durations.All(d => d.Value >= 0), "durations are not negative");

        // The rejected path is the one most likely to be dropped: an early return that skips the
        // recording leaves a histogram describing only the requests that went well.
        Check.True(durations.Count(d => d.Outcome == "rejected") == 1,
            "a rejected command is measured, not skipped");

        Check.Section("Metrics / cache and outbox");

        FolioMetrics.RecordCacheHit("local");
        FolioMetrics.RecordCacheHit("distributed");
        FolioMetrics.RecordCacheMiss();

        var lookups = seen.Where(m => m.Instrument == "folio.cache.lookups").ToList();

        Check.True(lookups.Count == 3, $"each lookup is counted once (got {lookups.Count})");
        Check.True(lookups.Count(l => l.Outcome == "hit") == 2 && lookups.Count(l => l.Outcome == "miss") == 1,
            "hits and misses are counted separately, because a ratio is two numbers");
        Check.True(lookups.Any(l => l.UseCase == "local") && lookups.Any(l => l.UseCase == "distributed"),
            "and the layer is recorded - an L2 hit costs a round trip an L1 hit does not");

        FolioMetrics.OutboxLagSeconds.Record(42);
        Check.True(seen.Any(m => m.Instrument == "folio.outbox.lag" && Math.Abs(m.Value - 42) < 0.001),
            "outbox lag is exported in seconds");

        // The instrument being recorded is worth nothing if the meter never reaches the exporter,
        // and that link is one string. Asserted here because the name is the whole contract.
        Check.True(FolioMetrics.MeterName == "Folio",
            "the meter name the exporter is told to collect is the one the instruments belong to");
    }

    private static string? Tag(ReadOnlySpan<KeyValuePair<string, object?>> tags, string name)
    {
        foreach (var tag in tags)
            if (tag.Key == name) return tag.Value?.ToString();

        return null;
    }
}
