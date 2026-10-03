namespace Folio.Domain.Visits;

/// <summary>
/// SPEC 4.2's five weights. Configuration decides the numbers; the domain decides what they
/// multiply, so the formula cannot drift between the place it is documented and the place it runs.
///
/// <para>The defaults are chosen so that the visitor the specification describes - eight minutes,
/// three case studies, the CV taken - lands well over the default threshold, and the visitor
/// ARCHITECTURE 14 describes - a recruiter spending two to four minutes - lands well under it.</para>
/// </summary>
public sealed record EngagementWeights(
    /// <summary>Per minute of dwell across every page.</summary>
    double Dwell,
    /// <summary>Per distinct case study opened.</summary>
    double CaseStudiesRead,
    /// <summary>Once, when the CV was taken.</summary>
    double CvDownload,
    /// <summary>Once, when the browser said it had been here before.</summary>
    double RepeatVisit,
    /// <summary>Once, when the assistant was spoken to.</summary>
    double ChatEngaged)
{
    public static readonly EngagementWeights Default = new(
        Dwell: 1.0, CaseStudiesRead: 3.0, CvDownload: 10.0, RepeatVisit: 5.0, ChatEngaged: 4.0);

    /// <summary>Eight minutes and one case study alone do not reach it; eight minutes, three case studies and the CV do.</summary>
    public const double DefaultHighIntentThreshold = 20.0;
}

/// <summary>
/// The score itself: <c>w1·dwell + w2·caseStudiesRead + w3·cvDownload + w4·repeatVisit +
/// w5·chatEngaged</c>, exactly as SPEC 4.2 writes it.
/// </summary>
public static class EngagementScore
{
    public static double Compute(
        EngagementWeights weights, int totalDwellMs, int caseStudiesRead,
        bool cvDownloaded, bool repeatVisit, bool chatEngaged)
    {
        var minutes = totalDwellMs / 60_000.0;

        var score = weights.Dwell * minutes
                    + weights.CaseStudiesRead * caseStudiesRead
                    + (cvDownloaded ? weights.CvDownload : 0)
                    + (repeatVisit ? weights.RepeatVisit : 0)
                    + (chatEngaged ? weights.ChatEngaged : 0);

        // Two decimals: the score is shown on a dashboard and compared to a threshold, and
        // neither needs the fifteenth digit of a minute.
        return Math.Round(score, 2);
    }
}
