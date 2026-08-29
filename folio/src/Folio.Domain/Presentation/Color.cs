using System.Globalization;
using Folio.Domain.Common;

namespace Folio.Domain.Presentation;

public readonly record struct Color
{
    private Color(byte r, byte g, byte b)
    {
        R = r;
        G = g;
        B = b;
    }

    public byte R { get; }
    public byte G { get; }
    public byte B { get; }

    public static Result<Color> FromHex(string? hex)
    {
        var s = hex?.Trim().TrimStart('#') ?? string.Empty;
        if (s.Length != 6 || !int.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var v))
            return Result<Color>.Fail(new Error("color.hex", "Color must be a #RRGGBB hex value."));
        return Result<Color>.Ok(new Color((byte)(v >> 16), (byte)((v >> 8) & 0xFF), (byte)(v & 0xFF)));
    }

    public double Luminance
    {
        get
        {
            static double Lin(byte c)
            {
                var s = c / 255.0;
                return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
            }
            return 0.2126 * Lin(R) + 0.7152 * Lin(G) + 0.0722 * Lin(B);
        }
    }

    public static double ContrastRatio(Color a, Color b)
    {
        var l1 = Math.Max(a.Luminance, b.Luminance);
        var l2 = Math.Min(a.Luminance, b.Luminance);
        return (l1 + 0.05) / (l2 + 0.05);
    }
}
