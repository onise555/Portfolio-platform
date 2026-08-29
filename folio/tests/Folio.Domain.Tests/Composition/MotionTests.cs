using Folio.Domain.Composition;
using Folio.TestKit;
using Folio.TestKit.Fixtures;

namespace Folio.Domain.Tests;

public static class MotionTests
{
    public static void Run()
    {
        Check.Section("Composition / Motion");

        Check.Fails(Duration.Create(5), "duration.out_of_range", "sub-16ms duration rejected");
        Check.Fails(Easing.Custom(new[] { 1.2m, 0m, 0.5m, 1m }), "easing.bezier_x_range", "bezier x outside [0,1] rejected");
        Check.Fails(Easing.Custom(new[] { 0.4m, 0m, 0.2m }), "easing.bezier_length", "3-value bezier rejected");
        Check.Fails(SpringSpec.Create(0m, 100m, 10m), "easing.spring_params", "zero-mass spring rejected");
        Check.Fails(Keyframe.Create(1.5m, 0m), "keyframe.progress_range", "keyframe progress > 1 rejected");

        Check.Fails(
            MotionTrack.Create(AnimatableProperty.Opacity, new[] { MotionFixtures.Kf(0m, 0m) },
                MotionFixtures.Ms(240), Delay.None),
            "track.too_few_keyframes", "single-keyframe track rejected");
        Check.Fails(
            MotionTrack.Create(AnimatableProperty.Opacity,
                new[] { MotionFixtures.Kf(0.2m, 0m), MotionFixtures.Kf(1m, 1m) },
                MotionFixtures.Ms(240), Delay.None),
            "track.progress_bounds", "track not starting at 0 rejected");
        Check.Fails(
            MotionTrack.Create(AnimatableProperty.Opacity,
                new[] { MotionFixtures.Kf(0m, 0m), MotionFixtures.Kf(0.5m, 1m), MotionFixtures.Kf(0.5m, 0m), MotionFixtures.Kf(1m, 1m) },
                MotionFixtures.Ms(240), Delay.None),
            "track.progress_order", "non-increasing keyframes rejected");

        Check.Fails(ScrollBinding.Create(0.8m, 0.2m, true, false, false), "scroll.offsets", "inverted scroll offsets rejected");
        Check.Fails(ScrollBinding.Create(0m, 1m, true, false, true), "scroll.scrub_snap", "scrub+snap combination rejected");

        Check.Fails(MotionSpec.Create(MotionTrigger.OnLoad, Array.Empty<MotionTrack>()),
            "motion.no_tracks", "empty motion spec rejected");
        Check.Fails(
            MotionSpec.Create(MotionTrigger.OnLoad,
                new[] { MotionFixtures.Track(AnimatableProperty.Opacity), MotionFixtures.Track(AnimatableProperty.Opacity) }),
            "motion.duplicate_property", "duplicate property tracks rejected");
        Check.Fails(MotionSpec.Create(MotionTrigger.OnScrollProgress, new[] { MotionFixtures.Track(AnimatableProperty.Opacity) }),
            "motion.scroll_required", "scroll-progress without binding rejected");
        Check.Fails(
            MotionSpec.Create(MotionTrigger.OnLoad, new[] { MotionFixtures.Track(AnimatableProperty.Opacity) },
                scroll: ScrollBinding.Create(0m, 1m, true, false, false).Value),
            "motion.scroll_unexpected", "scroll binding on non-scroll trigger rejected");

        Check.Fails(MotionSpec.Create(MotionTrigger.OnInView, new[] { MotionFixtures.Track(AnimatableProperty.TranslateY) }),
            "motion.fallback_required", "motion-heavy spec without fallback rejected");
        Check.Fails(
            MotionSpec.Create(MotionTrigger.OnInView, new[] { MotionFixtures.Track(AnimatableProperty.TranslateY) },
                reducedMotionFallback: MotionSpec.Create(MotionTrigger.OnInView,
                    new[] { MotionFixtures.Track(AnimatableProperty.TranslateX) },
                    reducedMotionFallback: MotionFixtures.SafeFade()).Value),
            "motion.fallback_not_safe", "motion-heavy fallback rejected");
        Check.Fails(
            MotionSpec.Create(MotionTrigger.OnInView, new[] { MotionFixtures.Track(AnimatableProperty.Opacity) },
                reducedMotionFallback: MotionFixtures.SafeFade()),
            "motion.fallback_redundant", "fallback on already-safe spec rejected");
        Check.Ok(
            MotionSpec.Create(MotionTrigger.OnInView, new[] { MotionFixtures.Track(AnimatableProperty.TranslateY) },
                reducedMotionFallback: MotionFixtures.SafeFade()),
            "motion-heavy spec with safe fallback accepted");
    }
}
