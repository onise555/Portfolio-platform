namespace Folio.Application.Contracts;

public sealed record MetricDto(string Label, string Value, string? Unit);

/// <summary>
/// One wire shape for all eight block types: the editor sends a JSON array and the server
/// assigns order from position, so reordering is a re-send rather than a separate protocol.
/// </summary>
public sealed record BlockDto(
    string Type,
    string? Markdown = null,
    Guid? MediaId = null, string? MediaLayout = null, string? Caption = null,
    string? Language = null, string? Code = null, string? HighlightRange = null, bool ScrollReveal = false,
    string? DiagramSource = null, bool Interactive = false, IReadOnlyList<string>? Steps = null,
    Guid? BeforeMediaId = null, Guid? AfterMediaId = null, string? ComparisonMode = null,
    string? Title = null, string? Context = null, string? Choice = null, string? Tradeoff = null,
    IReadOnlyList<MetricDto>? Metrics = null,
    string? Url = null, string? EmbedProvider = null,

    /// <summary>
    /// The block's own identity, on the way out and optionally on the way back in.
    ///
    /// <para>It was missing in both directions and each absence cost something. A client
    /// could read a case study's blocks and never learn which was which, so
    /// <c>DELETE /work/{id}/blocks/{blockId}</c> named an id the API had never given out and
    /// could not be called by anyone. And a whole-list replace re-created every block with a
    /// fresh id, which silently broke any thread evidence anchored to one - the domain
    /// factories all take an optional id for exactly this reason, and nothing passed it.</para>
    ///
    /// <para>Optional, because a caller appending a block has no id to offer. Last in the
    /// list rather than first, so no existing positional construction moves.</para>
    /// </summary>
    Guid? Id = null,

    /// <summary>
    /// How the block looks, and who it is for.
    ///
    /// <para>Absent everywhere until now, in both directions, and that absence was the whole of
    /// the block composition system: every domain factory takes a <c>BlockStyle</c> and every
    /// caller had to default it, because there was nothing on the wire to build one from. The
    /// variant, the emphasis, full bleed, per-block motion, style overrides and the audience lens
    /// were all written, all stored, and all unreachable.</para>
    ///
    /// <para>Null means the block keeps the style it already has, rather than being reset to the
    /// default - a payload that edits a caption must not silently strip the design off the block
    /// it is editing. Sending an explicit default is how a style is deliberately cleared.</para>
    /// </summary>
    BlockStyleDto? Style = null);
