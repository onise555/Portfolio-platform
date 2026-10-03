namespace Folio.Domain.Media;

/// <summary>
/// The pipeline's record on one asset: its outcome and what it produced.
///
/// <para>One value rather than three properties because the three are one fact. A status of
/// Ready with no variants, or Failed with a ladder, is a contradiction, and keeping them together
/// is what lets the asset refuse to be in that state. It is also what lets them share a column:
/// the variants were already a JSON document, and the outcome of the run that produced them
/// belongs in the same document rather than beside it.</para>
/// </summary>
public sealed record MediaRendition(
    MediaStatus Status, string? Reason, IReadOnlyList<MediaVariant> Variants)
{
    /// <summary>An image that has just arrived: nothing made yet, nothing wrong yet.</summary>
    public static MediaRendition Pending(IReadOnlyList<MediaVariant>? variants = null) =>
        variants is { Count: > 0 }
            ? new MediaRendition(MediaStatus.Ready, null, variants)
            : new MediaRendition(MediaStatus.Processing, null, Array.Empty<MediaVariant>());

    /// <summary>Anything the pipeline does not touch - a video - is servable the moment it is stored.</summary>
    public static MediaRendition Served(IReadOnlyList<MediaVariant>? variants = null) =>
        new(MediaStatus.Ready, null, variants ?? Array.Empty<MediaVariant>());
}
