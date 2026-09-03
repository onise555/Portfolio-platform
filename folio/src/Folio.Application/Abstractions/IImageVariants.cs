namespace Folio.Application.Abstractions;

/// <summary>One resized encoding, ready to be stored and recorded against its asset.</summary>
/// <param name="Format">
/// The domain's own name for it — <c>WebP</c> or <c>Jpeg</c>. <c>Avif</c> exists in the enum and
/// is not produced: see <see cref="IImageVariants"/>.
/// </param>
/// <param name="Extension">The file extension the bytes should be stored under, without a dot.</param>
public sealed record GeneratedVariant(string Format, int Width, string Extension, byte[] Bytes);

/// <summary>
/// Turns one uploaded image into the sizes a page actually needs.
///
/// <para>ARCHITECTURE 10 asks for AVIF, WebP and a JPEG fallback at four widths. Three of those
/// four requirements are met; AVIF is not, deliberately. No .NET imaging library encodes AVIF
/// without a large native dependency, and WebP — which every browser in current use reads —
/// achieves most of the same saving. The enum keeps its <c>Avif</c> member so the decision can be
/// revisited without a migration.</para>
///
/// <para>Behind a port because the answer changes with deployment and because the domain must not
/// know what an encoder is. An implementation that cannot read the bytes returns nothing rather
/// than throwing: an image with no variants is served at full size, which is slow, and an upload
/// that fails because a resizer choked is broken.</para>
/// </summary>
public interface IImageVariants
{
    /// <summary>
    /// The widths a portfolio page asks for: a thumbnail in a grid, a card, a full-width figure,
    /// and one for a high-density display. A source narrower than a given width is not upscaled —
    /// enlarging an image invents detail and costs bytes to do it.
    /// </summary>
    static readonly int[] Widths = [400, 800, 1200, 1600];

    Task<IReadOnlyList<GeneratedVariant>> Generate(Stream source, CancellationToken ct);
}
