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
/// runs - a visit is first-party, so there is no integration to switch off.
/// </summary>
public sealed class VisitOptions
{
    public VisitWeightsOptions Weights { get; set; } = new();

    public double HighIntentThreshold { get; set; } = EngagementWeights.DefaultHighIntentThreshold;
}

/// <summary>The weights and threshold, read per request from configuration.</summary>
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
