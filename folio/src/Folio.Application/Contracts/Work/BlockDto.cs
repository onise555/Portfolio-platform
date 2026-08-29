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
    string? Url = null, string? EmbedProvider = null);
