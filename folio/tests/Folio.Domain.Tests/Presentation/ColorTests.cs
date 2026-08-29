using Folio.Domain.Presentation;
using Folio.TestKit;

namespace Folio.Domain.Tests;

public static class ColorTests
{
    public static void Run()
    {
        Check.Section("Presentation / WCAG");

        var white = Color.FromHex("#FFFFFF").Value;
        var black = Color.FromHex("#000000").Value;

        var ratio = Color.ContrastRatio(white, black);
        Check.True(Math.Abs(ratio - 21.0) < 0.01, $"black on white contrast is 21:1 (got {ratio:F2})");

        Check.Fails(Color.FromHex("#12345"), "color.hex", "5-digit hex rejected");

        var gray767676 = Color.FromHex("#767676").Value;
        var gray777777 = Color.FromHex("#777777").Value;
        var accentOk = Color.FromHex("#949494").Value;
        var accentBad = Color.FromHex("#A0A0A0").Value;

        Check.Ok(ColorPalette.Create(white, gray767676, accentOk), "#767676 text on white passes AA (4.54:1)");
        Check.Fails(ColorPalette.Create(white, gray777777, accentOk),
            "palette.text_contrast", "#777777 text on white fails AA (4.48:1)");
        Check.Fails(ColorPalette.Create(white, black, accentBad),
            "palette.accent_contrast", "#A0A0A0 accent on white fails 3:1");
    }
}
