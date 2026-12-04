using Folio.Domain.Common;

namespace Folio.Domain.Presentation;

public sealed record ThemePalette
{
    private ThemePalette(Color background, Color surface, Color text, Color mutedText, Color accent, Color border)
    {
        Background = background;
        Surface = surface;
        Text = text;
        MutedText = mutedText;
        Accent = accent;
        Border = border;
    }

    public Color Background { get; }
    public Color Surface { get; }
    public Color Text { get; }
    public Color MutedText { get; }
    public Color Accent { get; }
    public Color Border { get; }

    /// <summary>The ink a label is written in on a filled accent when white reads worse (the site's near-black).</summary>
    public static readonly Color LabelInk = Color.FromHex("#0B0C10").Value;

    /// <summary>White, the other label a filled accent may carry.</summary>
    public static readonly Color LabelWhite = Color.FromHex("#FFFFFF").Value;

    /// <summary>
    /// The contrast of a label on a filled accent: the better of near-black and white, which is
    /// the one the site writes there. Most accents reach 4.5:1 with one of them; a mid-grey band
    /// reaches it with neither.
    /// </summary>
    public double AccentLabelContrast =>
        Math.Max(Color.ContrastRatio(Accent, LabelInk), Color.ContrastRatio(Accent, LabelWhite));

    public static Result<ThemePalette> Create(
        Color background, Color surface, Color text, Color mutedText, Color accent, Color border)
    {
        if (Color.ContrastRatio(background, text) < 4.5)
            return Result<ThemePalette>.Fail(new Error("palette.text_contrast",
                "Text on background must reach 4.5:1 (WCAG AA)."));
        if (Color.ContrastRatio(surface, text) < 4.5)
            return Result<ThemePalette>.Fail(new Error("palette.surface_contrast",
                "Text on surface must reach 4.5:1 (WCAG AA)."));
        if (Color.ContrastRatio(background, mutedText) < 3.0)
            return Result<ThemePalette>.Fail(new Error("palette.muted_contrast",
                "Muted text on background must reach 3:1."));
        if (Color.ContrastRatio(background, accent) < 3.0)
            return Result<ThemePalette>.Fail(new Error("palette.accent_contrast",
                "Accent on background must reach 3:1."));
        return Result<ThemePalette>.Ok(new ThemePalette(background, surface, text, mutedText, accent, border));
    }
}
