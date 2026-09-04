using SkiaSharp;

namespace Folio.Infrastructure.Media;

/// <summary>
/// The twenty-odd characters a page draws while the real image is still arriving.
///
/// <para><c>MediaAsset.Placeholder</c> exists for this and nothing produced one: the field was
/// settable through the API and computed by no part of the system, so every image loaded against
/// blank space. That is the layout shift the field was added to prevent — ARCHITECTURE 10 lists
/// "blurhash or LQIP placeholder — CLS = 0 on load" among the pipeline's jobs.</para>
///
/// <para>BlurHash rather than a downscaled data URI, because the column is capped at two hundred
/// characters and a base64 thumbnail does not fit in that. A four-by-three hash is about
/// twenty-eight characters, decodes with a client library in any language, and describes the
/// image well enough that the placeholder and the photograph share a colour.</para>
///
/// <para>The algorithm is the published one, written out rather than taken as a dependency: it is
/// eighty lines of cosine basis and base83, and a package for that is a supply chain for that.</para>
/// </summary>
public static class BlurHash
{
    private const string Base83 =
        "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz#$%*+,-.:;=?@[]^_{|}~";

    /// <summary>
    /// Decoded down to this before the transform. The output is a blur, so detail beyond a
    /// thumbnail changes nothing about it and costs the whole image's worth of arithmetic.
    /// </summary>
    private const int SampleSize = 32;

    /// <summary>
    /// Four across, three down: the ratio most photographs are, and the size the reference
    /// implementation recommends. More components describe more and stop looking like a blur.
    /// </summary>
    public static string? Encode(SKBitmap source, int componentsX = 4, int componentsY = 3)
    {
        if (componentsX is < 1 or > 9 || componentsY is < 1 or > 9) return null;
        if (source.Width == 0 || source.Height == 0) return null;

        using var small = source.Resize(
            new SKImageInfo(SampleSize, SampleSize, SKColorType.Rgba8888, SKAlphaType.Unpremul),
            SKFilterQuality.Medium);

        if (small is null) return null;

        var factors = new double[componentsY * componentsX][];

        for (var y = 0; y < componentsY; y++)
        {
            for (var x = 0; x < componentsX; x++)
            {
                var normalisation = x == 0 && y == 0 ? 1.0 : 2.0;
                factors[y * componentsX + x] = Basis(small, x, y, normalisation);
            }
        }

        var dc = factors[0];
        var ac = factors.Skip(1).ToArray();

        var hash = new System.Text.StringBuilder();

        hash.Append(Encode83(componentsX - 1 + (componentsY - 1) * 9, 1));

        // One scale shared by every AC component, so each of them fits in two characters.
        var actualMax = ac.Length == 0 ? 0 : ac.Max(f => Math.Max(Math.Abs(f[0]), Math.Max(Math.Abs(f[1]), Math.Abs(f[2]))));
        var quantisedMax = ac.Length == 0 ? 0 : Math.Max(0, Math.Min(82, (int)Math.Floor(actualMax * 166 - 0.5)));
        var maximum = ac.Length == 0 ? 1.0 : (quantisedMax + 1) / 166.0;

        hash.Append(Encode83(quantisedMax, 1));
        hash.Append(Encode83(EncodeDc(dc), 4));

        foreach (var factor in ac) hash.Append(Encode83(EncodeAc(factor, maximum), 2));

        return hash.ToString();
    }

    private static double[] Basis(SKBitmap bitmap, int componentX, int componentY, double normalisation)
    {
        double r = 0, g = 0, b = 0;

        for (var y = 0; y < bitmap.Height; y++)
        {
            for (var x = 0; x < bitmap.Width; x++)
            {
                var basis = Math.Cos(Math.PI * componentX * x / bitmap.Width)
                            * Math.Cos(Math.PI * componentY * y / bitmap.Height);

                var pixel = bitmap.GetPixel(x, y);

                r += basis * Linear(pixel.Red);
                g += basis * Linear(pixel.Green);
                b += basis * Linear(pixel.Blue);
            }
        }

        var scale = normalisation / (bitmap.Width * bitmap.Height);
        return [r * scale, g * scale, b * scale];
    }

    /// <summary>sRGB is stored gamma-encoded; averaging it directly would darken the result.</summary>
    private static double Linear(byte value)
    {
        var v = value / 255.0;
        return v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
    }

    private static int Srgb(double value)
    {
        var v = Math.Max(0, Math.Min(1, value));
        var s = v <= 0.0031308 ? v * 12.92 : 1.055 * Math.Pow(v, 1 / 2.4) - 0.055;
        return (int)Math.Round(s * 255 + 0.5);
    }

    private static int EncodeDc(double[] factor) =>
        (Srgb(factor[0]) << 16) + (Srgb(factor[1]) << 8) + Srgb(factor[2]);

    private static int EncodeAc(double[] factor, double maximum)
    {
        var r = Quantise(factor[0], maximum);
        var g = Quantise(factor[1], maximum);
        var b = Quantise(factor[2], maximum);

        return r * 19 * 19 + g * 19 + b;
    }

    /// <summary>
    /// A square-root curve rather than a linear one: the values cluster near zero, and spending
    /// the nineteen steps evenly across the range would put almost all of them where nothing is.
    /// </summary>
    private static int Quantise(double value, double maximum)
    {
        var signed = Math.Sign(value) * Math.Pow(Math.Abs(value) / maximum, 0.5);
        return Math.Max(0, Math.Min(18, (int)Math.Floor(signed * 9 + 9.5)));
    }

    private static string Encode83(int value, int length)
    {
        var result = new char[length];

        for (var i = 1; i <= length; i++)
        {
            var digit = value / (int)Math.Pow(83, length - i) % 83;
            result[i - 1] = Base83[digit];
        }

        return new string(result);
    }
}
