using Folio.Application.Abstractions;
using Folio.Domain.Visits;
using Microsoft.Extensions.Options;

namespace Folio.Infrastructure.Visits;

/// <summary>SPEC 4.2's five weights, as the <c>Visits:Weights</c> section. Defaults are the domain's.</summary>
public sealed class VisitWeightsOptions
{
    public double Dwell { get; set; } = EngagementWeights.Default.Dwell;
    public double CaseStudiesRead { get; set; } = EngagementWeights.Default.CaseStudiesRead;
    public double CvDownload { get; set; } = EngagementWeights.Default.CvDownload;
    public double RepeatVisit { get; set; } = EngagementWeights.Default.RepeatVisit;
    public double ChatEngaged { get; set; } = EngagementWeights.Default.ChatEngaged;
}

/// <summary>
/// The <c>Visits</c> section. ADR-25: absent, every value below is its default and the module
/// runs; <c>Enabled: false</c> switches the rollup and retention job off while ingestion keeps
/// accepting batches, so a deployment can pause the housekeeping without losing the day.
/// </summary>
public sealed class VisitOptions
{
    public bool Enabled { get; set; } = true;

    public VisitWeightsOptions Weights { get; set; } = new();

    public double HighIntentThreshold { get; set; } = EngagementWeights.DefaultHighIntentThreshold;

    /// <summary>How often the day's numbers are recomputed and the old raw rows removed.</summary>
    public TimeSpan RollupInterval { get; set; } = TimeSpan.FromHours(1);

    /// <summary>A pause after start, so a restart loop does not become a rollup loop.</summary>
    public TimeSpan StartDelay { get; set; } = TimeSpan.FromMinutes(1);

    /// <summary>SPEC 23: raw sessions and events live this long, then only the rollups remain.</summary>
    public int RetentionDays { get; set; } = 90;

    /// <summary>How often the live stream sends a comment so a proxy does not close an idle connection.</summary>
    public TimeSpan HeartbeatInterval { get; set; } = TimeSpan.FromSeconds(15);

    /// <summary>How many stale sessions one pass deletes before saving. Bounded so a first pass over a long backlog is many small transactions.</summary>
    public int RetentionBatchSize { get; set; } = 500;
}

/// <summary>The weights and threshold, read once per request from configuration.</summary>
public sealed class ConfiguredEngagementPolicy : IEngagementPolicy
{
    private readonly IOptionsMonitor<VisitOptions> _options;

    public ConfiguredEngagementPolicy(IOptionsMonitor<VisitOptions> options) => _options = options;

    public EngagementWeights Weights
    {
        get
        {
            var w = _options.CurrentValue.Weights;
            return new EngagementWeights(w.Dwell, w.CaseStudiesRead, w.CvDownload, w.RepeatVisit, w.ChatEngaged);
        }
    }

    public double HighIntentThreshold => _options.CurrentValue.HighIntentThreshold;
}
