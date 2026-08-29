using Folio.Domain.Composition;

namespace Folio.TestKit.Fixtures;

/// <summary>Valid composition building blocks shared across suites.</summary>
public static class MotionFixtures
{
    public static Duration Ms(int milliseconds) => Duration.Create(milliseconds).Value;

    public static Keyframe Kf(decimal at, decimal value) => Keyframe.Create(at, value).Value;

    public static MotionTrack Track(AnimatableProperty property) =>
        MotionTrack.Create(property, new[] { Kf(0m, 0m), Kf(1m, 1m) }, Ms(240), Delay.None).Value;

    /// <summary>A reduced-motion-safe spec: opacity only, no fallback required.</summary>
    public static MotionSpec SafeFade() =>
        MotionSpec.Create(MotionTrigger.OnInView, new[] { Track(AnimatableProperty.Opacity) }).Value;

    public static MotionSpec Hover() =>
        MotionSpec.Create(MotionTrigger.OnHover, new[] { Track(AnimatableProperty.Opacity) }).Value;
}
