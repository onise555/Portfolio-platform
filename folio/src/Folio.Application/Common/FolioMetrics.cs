using System.Diagnostics.Metrics;

namespace Folio.Application.Common;

/// <summary>
/// The four numbers ARCHITECTURE 09 says will actually be read, as opposed to the hundreds a
/// default dashboard offers.
///
/// <para>Three are here. The fourth - 4xx/5xx by status code - is already emitted by the
/// built-in ASP.NET Core instrumentation as <c>http.server.request.duration</c> tagged with
/// <c>http.response.status_code</c>, and re-counting it by hand would produce a second number
/// that disagrees with the first the moment one of them is wrong.</para>
///
/// <para>A static <see cref="System.Diagnostics.Metrics.Meter"/> rather than an injected one.
/// The instruments are used from a decorator, a background service and a cache - three places
/// with three different lifetimes - and threading a dependency through all of them to reach
/// something the runtime already treats as a process-wide singleton buys nothing. It is the
/// shape the BCL documents for exactly this case.</para>
///
/// <para>Recording is free when nothing is listening: an instrument with no subscriber returns
/// immediately, which is why these can sit on the hot path unconditionally rather than behind
/// the same "is telemetry configured" check the exporter uses.</para>
/// </summary>
public static class FolioMetrics
{
    public const string MeterName = "Folio";

    private static readonly Meter Meter = new(MeterName, "1.0.0");

    /// <summary>
    /// How long a use case took, tagged with its name and whether it succeeded.
    ///
    /// <para>Recorded for every command rather than only for publishing. ARCHITECTURE names
    /// publish duration because publishing is the slow one - it writes a snapshot, raises events
    /// and invalidates caches - but the instrument that answers "how long does publishing take"
    /// also answers it for the other hundred-odd use cases at the same cost, and a histogram that
    /// only knows about one of them cannot be asked what changed when publishing gets slower.</para>
    /// </summary>
    public static readonly Histogram<double> CommandDuration = Meter.CreateHistogram<double>(
        "folio.command.duration", unit: "ms",
        description: "How long a command took, by use case and outcome.");

    /// <summary>
    /// How far behind the outbox is, in seconds: the age of the oldest message still waiting.
    ///
    /// <para>Age rather than depth. A queue of two thousand messages that drains in a second is
    /// healthy and a queue of one that has been stuck for an hour is not, and only one of those
    /// two numbers can tell them apart. This is the metric that says whether the cache evictions,
    /// the snapshots and eventually the outbound mail are actually happening.</para>
    ///
    /// <para>Reported by the dispatcher on each pass rather than by a gauge callback, so it costs
    /// nothing extra: the dispatcher has already queried for the pending batch.</para>
    /// </summary>
    public static readonly Histogram<double> OutboxLagSeconds = Meter.CreateHistogram<double>(
        "folio.outbox.lag", unit: "s",
        description: "Age of the oldest unprocessed outbox message when the dispatcher last looked.");

    /// <summary>
    /// Cache lookups, tagged <c>hit</c> or <c>miss</c> and by which layer answered.
    ///
    /// <para>A ratio is two counters, not one gauge - a pre-divided ratio cannot be re-aggregated
    /// across instances or re-windowed after the fact, and both of those are things somebody
    /// looking at a dashboard does immediately.</para>
    /// </summary>
    public static readonly Counter<long> CacheLookups = Meter.CreateCounter<long>(
        "folio.cache.lookups",
        description: "Cache lookups by outcome and layer.");

    /// <summary>
    /// Messages that have stopped retrying.
    ///
    /// <para>ARCHITECTURE 18, item 29. A parked message is a delivery that will not happen until a
    /// person intervenes, and until this existed the only trace of one was a log line among
    /// thousands. A counter is what an alert can be hung on: parked is not a rate to watch, it is
    /// a number that should be zero.</para>
    /// </summary>
    public static readonly Counter<long> OutboxParked = Meter.CreateCounter<long>(
        "folio.outbox.parked",
        description: "Outbox messages that gave up, by event type.");

    public static void RecordParked(string eventType) =>
        OutboxParked.Add(1, new KeyValuePair<string, object?>("folio.event_type", eventType));

    public static void RecordCommand(string useCase, bool succeeded, double milliseconds) =>
        CommandDuration.Record(milliseconds,
            new KeyValuePair<string, object?>("folio.use_case", useCase),
            new KeyValuePair<string, object?>("folio.outcome", succeeded ? "ok" : "rejected"));

    public static void RecordCacheHit(string layer) =>
        CacheLookups.Add(1,
            new KeyValuePair<string, object?>("folio.outcome", "hit"),
            new KeyValuePair<string, object?>("folio.layer", layer));

    public static void RecordCacheMiss() =>
        CacheLookups.Add(1,
            new KeyValuePair<string, object?>("folio.outcome", "miss"),
            new KeyValuePair<string, object?>("folio.layer", "none"));
}
