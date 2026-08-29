using Folio.Domain.Common;

namespace Folio.Domain.Composition;

public sealed record MotionSpec
{
    private static readonly HashSet<AnimatableProperty> ReducedSafeProperties = new()
    {
        AnimatableProperty.Opacity, AnimatableProperty.Brightness, AnimatableProperty.Saturate
    };

    private MotionSpec(
        MotionTrigger trigger, IReadOnlyList<MotionTrack> tracks,
        StaggerSpec? stagger, ScrollBinding? scroll, MotionSpec? reducedMotionFallback)
    {
        Trigger = trigger;
        Tracks = tracks;
        Stagger = stagger;
        Scroll = scroll;
        ReducedMotionFallback = reducedMotionFallback;
    }

    public MotionTrigger Trigger { get; }
    public IReadOnlyList<MotionTrack> Tracks { get; }
    public StaggerSpec? Stagger { get; }
    public ScrollBinding? Scroll { get; }
    public MotionSpec? ReducedMotionFallback { get; }

    public bool IsReducedMotionSafe => Tracks.All(t => ReducedSafeProperties.Contains(t.Property));

    public static Result<MotionSpec> Create(
        MotionTrigger trigger, IReadOnlyList<MotionTrack> tracks,
        StaggerSpec? stagger = null, ScrollBinding? scroll = null, MotionSpec? reducedMotionFallback = null)
    {
        if (tracks is not { Count: > 0 })
            return Result<MotionSpec>.Fail(new Error("motion.no_tracks", "A motion spec needs at least one track."));

        if (tracks.Select(t => t.Property).Distinct().Count() != tracks.Count)
            return Result<MotionSpec>.Fail(new Error("motion.duplicate_property",
                "Two tracks cannot animate the same property."));

        if (trigger == MotionTrigger.OnScrollProgress && scroll is null)
            return Result<MotionSpec>.Fail(new Error("motion.scroll_required",
                "OnScrollProgress requires a scroll binding."));

        if (trigger is not (MotionTrigger.OnScrollProgress or MotionTrigger.OnScrollEnter) && scroll is not null)
            return Result<MotionSpec>.Fail(new Error("motion.scroll_unexpected",
                "Scroll binding is only valid for scroll triggers."));

        var candidate = new MotionSpec(trigger, tracks.ToList(), stagger, scroll, reducedMotionFallback);

        if (candidate.IsReducedMotionSafe)
        {
            if (reducedMotionFallback is not null)
                return Result<MotionSpec>.Fail(new Error("motion.fallback_redundant",
                    "A reduced-motion-safe spec must not declare a fallback."));
            return Result<MotionSpec>.Ok(candidate);
        }

        if (reducedMotionFallback is null)
            return Result<MotionSpec>.Fail(new Error("motion.fallback_required",
                "Motion-heavy specs must declare a reduced-motion fallback."));

        if (!reducedMotionFallback.IsReducedMotionSafe)
            return Result<MotionSpec>.Fail(new Error("motion.fallback_not_safe",
                "The reduced-motion fallback must itself be reduced-motion safe."));

        return Result<MotionSpec>.Ok(candidate);
    }
}
