using Folio.Application.Abstractions;
using Folio.Infrastructure.Media;
using Folio.TestKit;
using Microsoft.Extensions.Logging.Abstractions;
using SkiaSharp;

namespace Folio.Infrastructure.Tests;

/// <summary>
/// The resizer, run over real bytes.
///
/// <para>A fake would have proved that the worker calls something. What matters here is that the
/// something works: that a wide image comes back at the widths a page asks for, that a narrow one
/// is not enlarged to fill them, and that a file which is not an image is declined rather than
/// throwing into an upload.</para>
/// </summary>
public static class ImageVariantTests
{
    public static async Task Run()
    {
        Check.Section("Media / one image becomes the sizes a page needs");

        var resizer = new SkiaImageVariants(NullLogger<SkiaImageVariants>.Instance);

        // 2000px wide: wider than every requested width, so all four should come back.
        await using var wide = new MemoryStream(Png(2000, 1200));
        var variants = await resizer.Generate(wide, default);

        Check.True(variants.Count == 8,
            $"four widths in two formats ({variants.Count} variants)");

        Check.True(variants.Select(v => v.Width).Distinct().OrderBy(w => w)
                .SequenceEqual(new[] { 400, 800, 1200, 1600 }),
            "at the widths ARCHITECTURE 10 asks for");

        Check.True(variants.Count(v => v.Format == "WebP") == 4
                   && variants.Count(v => v.Format == "Jpeg") == 4,
            "WebP for the browsers that read it, JPEG so the page never depends on that");

        Check.True(variants.All(v => v.Bytes.Length > 0),
            "and every one of them has bytes - a variant with no file is worse than none");

        // The saving is the entire point of the feature, so it is asserted rather than assumed.
        var original = Png(2000, 1200).Length;
        var largest = variants.Where(v => v.Width == 1600).Max(v => v.Bytes.Length);

        Check.True(largest < original,
            $"the 1600px copy is smaller than the 2000px original ({largest} vs {original} bytes)");

        // Never upscale: a 500px source has no business being served at 1600.
        await using var narrow = new MemoryStream(Png(500, 500));
        var small = await resizer.Generate(narrow, default);

        Check.True(small.Count == 2 && small.All(v => v.Width == 400),
            $"a 500px source yields only the 400px pair ({small.Count} variants) - "
            + "enlarging invents detail and charges bytes for it");

        // Not an image. This is the path that must not throw, because it runs during an upload.
        await using var nonsense = new MemoryStream("this is not a picture"u8.ToArray());
        var none = await resizer.Generate(nonsense, default);

        Check.True(none.Count == 0,
            "bytes that are not an image produce nothing, and do not throw");

        await using var empty = new MemoryStream();
        Check.True((await resizer.Generate(empty, default)).Count == 0,
            "and neither does an empty stream");

        Check.Section("Media / the placeholder a page draws while the image arrives");

        // MediaAsset.Placeholder existed, was settable through the API, and was computed by
        // nothing - so in practice it was always null and every image loaded against blank space,
        // which is the layout shift the field was added to prevent.

        using var blue = SKBitmap.Decode(Solid(SKColors.MidnightBlue));
        using var orange = SKBitmap.Decode(Solid(SKColors.Orange));

        var blueHash = BlurHash.Encode(blue);
        var orangeHash = BlurHash.Encode(orange);

        Check.True(blueHash is not null && orangeHash is not null, "a hash is produced");
        Check.True(blueHash!.Length is >= 20 and <= 40,
            $"of the length a 4x3 hash is - {blueHash.Length} characters, well inside the 200 the column allows");

        // The whole value of the thing: the placeholder and the picture share a colour. Two
        // different images must not hash the same, or the blur says nothing about either.
        Check.True(blueHash != orangeHash,
            "and a blue image and an orange one do not hash alike");

        // Character set, because a hash outside base83 is one no client library can decode.
        const string base83 = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz#$%*+,-.:;=?@[]^_{|}~";
        Check.True(blueHash.All(c => base83.Contains(c, StringComparison.Ordinal)),
            "written in base83, which is what makes it decodable by a standard client");

        // Deterministic: the same bytes must give the same hash, or a re-run rewrites every row.
        using var blueAgain = SKBitmap.Decode(Solid(SKColors.MidnightBlue));
        Check.True(BlurHash.Encode(blueAgain) == blueHash,
            "and the same image always hashes the same");
    }

    /// <summary>
    /// A real PNG, drawn rather than embedded: a gradient with a diagonal, so it has detail to
    /// lose and the encoders have something to compress. A flat colour would encode to almost
    /// nothing and prove nothing about resizing.
    /// </summary>
    private static byte[] Png(int width, int height)
    {
        using var bitmap = new SKBitmap(width, height);
        using var canvas = new SKCanvas(bitmap);

        using var gradient = new SKPaint
        {
            Shader = SKShader.CreateLinearGradient(
                new SKPoint(0, 0), new SKPoint(width, height),
                new[] { SKColors.MidnightBlue, SKColors.Orange },
                null, SKShaderTileMode.Clamp),
        };

        canvas.DrawRect(0, 0, width, height, gradient);

        using var line = new SKPaint { Color = SKColors.White, StrokeWidth = width / 40f };
        canvas.DrawLine(0, height, width, 0, line);

        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);

        return data.ToArray();
    }

    /// <summary>A flat colour, which is all this particular assertion needs.</summary>
    private static byte[] Solid(SKColor colour)
    {
        using var bitmap = new SKBitmap(64, 64);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(colour);

        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);

        return data.ToArray();
    }
}