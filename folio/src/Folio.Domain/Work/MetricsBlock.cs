using Folio.Domain.Common;

namespace Folio.Domain.Work;

public sealed record Metric(string Label, string Value, string? Unit);

public sealed record MetricsBlock : ContentBlock
{
    public IReadOnlyList<Metric> Metrics { get; }

    private MetricsBlock(BlockId id, int order, BlockStyle style, IReadOnlyList<Metric> metrics)
        : base(id, order, style) => Metrics = metrics;

    public static Result<MetricsBlock> Create(int order, IReadOnlyList<Metric> metrics, BlockStyle? style = null, BlockId? id = null)
    {
        if (order < 0) return Result<MetricsBlock>.Fail(BlockErrors.Order);
        if (metrics is not { Count: >= 1 and <= 8 })
            return Result<MetricsBlock>.Fail(new Error("block.metrics_count", "Metrics block needs 1..8 metrics."));
        if (metrics.Any(m => string.IsNullOrWhiteSpace(m.Label) || string.IsNullOrWhiteSpace(m.Value)))
            return Result<MetricsBlock>.Fail(new Error("block.metrics_fields", "Metric label and value are required."));
        return Result<MetricsBlock>.Ok(new MetricsBlock(id ?? BlockId.New(), order, style ?? BlockStyle.Default, metrics.ToList()));
    }
}
