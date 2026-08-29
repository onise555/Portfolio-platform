using Folio.Domain.Common;

namespace Folio.Domain.Composition;

public sealed record MotionTrack
{
    private MotionTrack(AnimatableProperty property, IReadOnlyList<Keyframe> keyframes, Duration duration, Delay delay)
    {
        Property = property;
        Keyframes = keyframes;
        Duration = duration;
        Delay = delay;
    }

    public AnimatableProperty Property { get; }
    public IReadOnlyList<Keyframe> Keyframes { get; }
    public Duration Duration { get; }
    public Delay Delay { get; }

    public static Result<MotionTrack> Create(
        AnimatableProperty property, IReadOnlyList<Keyframe> keyframes, Duration duration, Delay delay)
    {
        if (keyframes is not { Count: >= 2 })
            return Result<MotionTrack>.Fail(new Error("track.too_few_keyframes",
                "A track needs at least 2 keyframes to interpolate."));

        if (keyframes[0].AtProgress != 0m || keyframes[^1].AtProgress != 1m)
            return Result<MotionTrack>.Fail(new Error("track.progress_bounds",
                "A track must start at progress 0 and end at progress 1."));

        for (var i = 1; i < keyframes.Count; i++)
        {
            if (keyframes[i].AtProgress <= keyframes[i - 1].AtProgress)
                return Result<MotionTrack>.Fail(new Error("track.progress_order",
                    "Keyframe progress values must be strictly increasing."));
        }

        return Result<MotionTrack>.Ok(new MotionTrack(property, keyframes.ToList(), duration, delay));
    }
}
