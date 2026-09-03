using Folio.Application.Abstractions;
using Microsoft.Extensions.Logging;
using SkiaSharp;

namespace Folio.Infrastructure.Media;

/// <summary>
/// Resizes with Skia, the same engine Chrome uses to draw.
///
/// <para>Two formats per width: WebP for everything that can read it, which is every browser in
/// current use, and JPEG so a page never depends on that being true. AVIF is not produced — see
/// <see cref="IImageVariants"/> for why, and note that the domain enum still has a member for it,
/// so producing it later needs an encoder and nothing else.</para>
///
/// <para>Quality is 80 for both. Above that the file grows faster than the picture improves;
/// below it, a photograph of a screen — which is most of what a developer's portfolio holds —
/// starts to show it in the flat areas.</para>
///
/// <para>Every failure returns an empty list rather than throwing. An asset with no variants is
/// served at its original size, which is slow; an upload that fails because a resizer could not
/// read a file is broken. Degradation, not failure — the second of this project's principles.</para>
/// </summary>
public sealed class SkiaImageVariants : IImageVariants
{
    private const int Quality = 80;

    /// <summary>
    /// Skia decodes the whole image into memory, so a very large source is declined rather than
    /// attempted. The media cap is 20 MB; this is the point past which resizing costs more than
    /// serving the original would.
    /// </summary>
    private const long MaxSourceBytes = 20 * 1024 * 1024;

    private readonly ILogger<SkiaImageVariants> _logger;

    public SkiaImageVariants(ILogger<SkiaImageVariants> logger) => _logger = logger;

    public async Task<IReadOnlyList<GeneratedVariant>> Generate(Stream source, CancellationToken ct)
    {
        try
        {
            using var buffer = new MemoryStream();
            await source.CopyToAsync(buffer, ct);

            if (buffer.Length == 0 || buffer.Length > MaxSourceBytes)
            {
                _logger.LogInformation(
                    "No variants: the source is {Bytes} bytes, outside what is worth resizing.",
                    buffer.Length);
                return Array.Empty<GeneratedVariant>();
            }

            buffer.Position = 0;

            using var original = SKBitmap.Decode(buffer);

            if (original is null)
            {
                // Not an error: an SVG, a video, or a format Skia does not read. The caller stores
                // the original and the page serves it.
                _logger.LogInformation("No variants: the bytes are not an image Skia can decode.");
                return Array.Empty<GeneratedVariant>();
            }

            var variants = new List<GeneratedVariant>();

            foreach (var width in IImageVariants.Widths)
            {
                ct.ThrowIfCancellationRequested();

                // Never upscale. A 400-pixel logo asked for at 1600 would produce a bigger file
                // showing the same detail, which is the opposite of the point.
                if (width > original.Width) continue;

                var height = (int)Math.Round(original.Height * (width / (double)original.Width));
                if (height < 1) continue;

                using var resized = original.Resize(
                    new SKImageInfo(width, height), SKFilterQuality.High);

                if (resized is null) continue;

                using var image = SKImage.FromBitmap(resized);

                Add(variants, image, SKEncodedImageFormat.Webp, "WebP", "webp", width);
                Add(variants, image, SKEncodedImageFormat.Jpeg, "Jpeg", "jpg", width);
            }

            return variants;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "No variants: resizing did not complete.");
            return Array.Empty<GeneratedVariant>();
        }
    }

    private void Add(
        List<GeneratedVariant> into, SKImage image,
        SKEncodedImageFormat format, string name, string extension, int width)
    {
        using var encoded = image.Encode(format, Quality);

        // A format the build of Skia cannot encode returns null rather than throwing. Skipping it
        // leaves the other format for that width, which is what a fallback is for.
        if (encoded is null || encoded.Size == 0)
        {
            _logger.LogInformation("No {Format} at {Width}px: the encoder produced nothing.", name, width);
            return;
        }

        into.Add(new GeneratedVariant(name, width, extension, encoded.ToArray()));
    }
}
