using Folio.Domain.Common;
using Folio.Domain.Composition;

namespace Folio.Domain.Presentation;

public sealed record MotionTokens
{
    private MotionTokens(Duration small, Duration medium, Duration large, Easing easing, MotionIntensity intensity)
    {
        Small = small;
        Medium = medium;
        Large = large;
        Easing = easing;
        Intensity = intensity;
    }

    public Duration Small { get; }
    public Duration Medium { get; }
    public Duration Large { get; }
    public Easing Easing { get; }
    public MotionIntensity Intensity { get; }

    public static Result<MotionTokens> Create(
        Duration small, Duration medium, Duration large, Easing easing, MotionIntensity intensity)
    {
        if (small.Milliseconds >= medium.Milliseconds || medium.Milliseconds >= large.Milliseconds)
            return Result<MotionTokens>.Fail(new Error("motiontokens.order",
                "Durations must satisfy small < medium < large."));
        return Result<MotionTokens>.Ok(new MotionTokens(small, medium, large, easing, intensity));
    }
}
