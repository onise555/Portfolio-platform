using Folio.Domain.Common;

namespace Folio.Domain.Composition;

public sealed record CardSpec
{
    private CardSpec(
        CardShell shell, AspectRatio aspect, MediaFit mediaFit, IReadOnlyList<CardSlot> slots,
        MotionSpec? enter, MotionSpec? hover, MotionSpec? press, Sizing sizing, int? titleFontStep)
    {
        Shell = shell;
        Aspect = aspect;
        MediaFit = mediaFit;
        Slots = slots;
        Enter = enter;
        Hover = hover;
        Press = press;
        Sizing = sizing;
        TitleFontStep = titleFontStep;
    }

    public CardShell Shell { get; }
    public AspectRatio Aspect { get; }
    public MediaFit MediaFit { get; }
    public IReadOnlyList<CardSlot> Slots { get; }
    public MotionSpec? Enter { get; }
    public MotionSpec? Hover { get; }
    public MotionSpec? Press { get; }
    public Sizing Sizing { get; }
    public int? TitleFontStep { get; }

    public static Result<CardSpec> Create(
        CardShell shell, AspectRatio aspect, MediaFit mediaFit, IReadOnlyList<CardSlot> slots,
        Sizing sizing, MotionSpec? enter = null, MotionSpec? hover = null, MotionSpec? press = null,
        int? titleFontStep = null)
    {
        if (titleFontStep is < 0 or > StyleSpec.MaxFontStep)
            return Result<CardSpec>.Fail(new Error("card.font_step",
                $"Card title font step must be 0..{StyleSpec.MaxFontStep}."));

        if (slots is not { Count: > 0 })
            return Result<CardSpec>.Fail(new Error("card.slots_empty", "A card needs at least one slot."));
        if (slots.Distinct().Count() != slots.Count)
            return Result<CardSpec>.Fail(new Error("card.slots_duplicate", "Card slots must be unique."));
        if (!slots.Contains(CardSlot.Title))
            return Result<CardSpec>.Fail(new Error("card.title_required", "A card must include the Title slot."));

        if (enter is not null &&
            enter.Trigger is not (MotionTrigger.OnLoad or MotionTrigger.OnInView or MotionTrigger.OnScrollEnter))
            return Result<CardSpec>.Fail(new Error("card.enter_trigger",
                "Enter motion must use OnLoad, OnInView or OnScrollEnter."));
        if (hover is not null && hover.Trigger != MotionTrigger.OnHover)
            return Result<CardSpec>.Fail(new Error("card.hover_trigger", "Hover motion must use the OnHover trigger."));
        if (press is not null && press.Trigger != MotionTrigger.OnPress)
            return Result<CardSpec>.Fail(new Error("card.press_trigger", "Press motion must use the OnPress trigger."));

        return Result<CardSpec>.Ok(new CardSpec(shell, aspect, mediaFit, slots.ToList(), enter, hover, press, sizing, titleFontStep));
    }
}
