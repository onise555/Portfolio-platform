using Folio.Domain.Common;
using Folio.Domain.Composition;

namespace Folio.Domain.Work;

public sealed record BlockStyle
{
    private BlockStyle(BlockVariant variant, MotionSpec? motion, Emphasis emphasis, bool fullBleed, StyleSpec? overrides)
    {
        Variant = variant;
        Motion = motion;
        Emphasis = emphasis;
        FullBleed = fullBleed;
        Overrides = overrides;
    }

    public BlockVariant Variant { get; }
    public MotionSpec? Motion { get; }
    public Emphasis Emphasis { get; }
    public bool FullBleed { get; }
    public StyleSpec? Overrides { get; }

    public static readonly BlockStyle Default = new(BlockVariant.Default, null, Emphasis.Normal, false, null);

    public static Result<BlockStyle> Create(BlockVariant variant, MotionSpec? motion, Emphasis emphasis, bool fullBleed, StyleSpec? overrides = null)
    {
        if (motion is not null && motion.Trigger is MotionTrigger.OnHover or MotionTrigger.OnPress)
            return Result<BlockStyle>.Fail(new Error("block.style_trigger",
                "Block-level motion cannot use hover/press triggers."));
        return Result<BlockStyle>.Ok(new BlockStyle(variant, motion, emphasis, fullBleed, overrides));
    }
}
