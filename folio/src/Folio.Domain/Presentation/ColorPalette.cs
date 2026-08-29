using System.Globalization;
using Folio.Domain.Common;

namespace Folio.Domain.Presentation;

public sealed record ColorPalette
{
    public const double MinTextContrast = 4.5;
    public const double MinAccentContrast = 3.0;

    private ColorPalette(Color background, Color text, Color accent)
    {
        Background = background;
        Text = text;
        Accent = accent;
    }

    public Color Background { get; }
    public Color Text { get; }
    public Color Accent { get; }

    public static Result<ColorPalette> Create(Color background, Color text, Color accent)
    {
        if (Color.ContrastRatio(background, text) < MinTextContrast)
            return Result<ColorPalette>.Fail(new Error("palette.text_contrast",
                $"Text contrast must be at least {MinTextContrast}:1 (WCAG AA)."));
        if (Color.ContrastRatio(background, accent) < MinAccentContrast)
            return Result<ColorPalette>.Fail(new Error("palette.accent_contrast",
                $"Accent contrast must be at least {MinAccentContrast}:1 (WCAG AA, large/UI)."));
        return Result<ColorPalette>.Ok(new ColorPalette(background, text, accent));
    }
}
