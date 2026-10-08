using Folio.Domain.Common;
using Folio.Domain.Composition;
using Folio.Domain.Work;

namespace Folio.Infrastructure.Persistence.Json;

public sealed record BlockStyleSnap(
    BlockVariant Variant, Emphasis Emphasis, bool FullBleed,
    MotionSnap? Motion, StyleSnap? Overrides, LensSnap? Lens = null);
public sealed record MetricSnap(string Label, string Value, string? Unit);
public sealed record BlockSnap(
    Guid Id, int Order, string Type, BlockStyleSnap Style,
    string? Markdown = null,
    Guid? MediaId = null, MediaLayout? MediaLayout = null, string? Caption = null,
    string? Language = null, string? Code = null, string? Highlight = null, bool ScrollReveal = false,
    string? Diagram = null, bool Interactive = false, IReadOnlyList<string>? Steps = null,
    Guid? Before = null, Guid? After = null, ComparisonMode? Mode = null,
    string? Title = null, string? Context = null, string? Choice = null, string? Tradeoff = null,
    IReadOnlyList<MetricSnap>? Metrics = null,
    string? Url = null, EmbedProvider? Provider = null);
/// <summary>
/// <paramref name="OgImage"/> is optional on the record so every row written before it existed
/// still reads back: an older JSON document simply has no such property and deserialises to null,
/// which is the same as "no page-specific picture, use the site default".
/// </summary>
public sealed record SeoSnap(string? MetaTitle, string? MetaDescription, Guid? OgImage = null);
public sealed record DateRangeSnap(DateOnly Start, DateOnly? End);

public static class ContentMap
{
    public static BlockStyleSnap From(BlockStyle s) =>
        new(s.Variant, s.Emphasis, s.FullBleed, CompositionMap.From(s.Motion),
            CompositionMap.From(s.Overrides), CompositionMap.From(s.Lens));

    public static BlockStyle To(BlockStyleSnap s) =>
        BlockStyle.Create(s.Variant, CompositionMap.To(s.Motion), s.Emphasis, s.FullBleed,
            CompositionMap.To(s.Overrides), CompositionMap.To(s.Lens)).Value;

    public static BlockSnap From(ContentBlock b)
    {
        var basis = new BlockSnap(b.Id.Value, b.Order, "?", From(b.Style));
        return b switch
        {
            RichTextBlock r => basis with { Type = "richtext", Markdown = r.Body.Value },
            MediaBlock m => basis with { Type = "media", MediaId = m.Media.Value, MediaLayout = m.Layout, Caption = m.Caption },
            CodeBlock c => basis with { Type = "code", Language = c.Language, Code = c.Code, Highlight = c.HighlightRange, ScrollReveal = c.ScrollReveal, Caption = c.Caption },
            DiagramBlock d => basis with { Type = "diagram", Diagram = d.Source, Interactive = d.Interactive, Steps = d.Steps, Caption = d.Caption },
            ComparisonBlock c => basis with { Type = "comparison", Before = c.Before.Value, After = c.After.Value, Mode = c.Mode, Caption = c.Caption },
            DecisionBlock d => basis with { Type = "decision", Title = d.Title, Context = d.Context, Choice = d.Choice, Tradeoff = d.Tradeoff },
            MetricsBlock m => basis with { Type = "metrics", Metrics = m.Metrics.Select(x => new MetricSnap(x.Label, x.Value, x.Unit)).ToList() },
            EmbedBlock e => basis with { Type = "embed", Url = e.Url.Value, Provider = e.Provider, Caption = e.Caption },
            _ => throw new InvalidOperationException($"Unknown block {b.GetType().Name}.")
        };
    }

    public static ContentBlock To(BlockSnap s)
    {
        var style = To(s.Style);
        var id = new BlockId(s.Id);
        return s.Type switch
        {
            "richtext" => RichTextBlock.Create(s.Order, Markdown.Create(s.Markdown).Value, style, id).Value,
            "media" => MediaBlock.Create(s.Order, new MediaId(s.MediaId!.Value), s.MediaLayout!.Value, s.Caption, style, id).Value,
            "code" => CodeBlock.Create(s.Order, s.Language!, s.Code!, s.Highlight, s.ScrollReveal, style, id, s.Caption).Value,
            "diagram" => DiagramBlock.Create(s.Order, s.Diagram!, s.Interactive, s.Steps, style, id, s.Caption).Value,
            "comparison" => ComparisonBlock.Create(s.Order, new MediaId(s.Before!.Value), new MediaId(s.After!.Value), s.Mode!.Value, style, id, s.Caption).Value,
            "decision" => DecisionBlock.Create(s.Order, s.Title!, s.Context!, s.Choice!, s.Tradeoff!, style, id).Value,
            "metrics" => MetricsBlock.Create(s.Order, s.Metrics!.Select(m => new Metric(m.Label, m.Value, m.Unit)).ToList(), style, id).Value,
            "embed" => EmbedBlock.Create(s.Order, WebUrl.Create(s.Url).Value, s.Provider!.Value, style, id, s.Caption).Value,
            _ => throw new InvalidOperationException($"Unknown block type '{s.Type}'.")
        };
    }

    public static SeoSnap From(SeoMetadata s) => new(s.MetaTitle, s.MetaDescription, s.OgImage?.Value);
    public static SeoMetadata To(SeoSnap s) => SeoMetadata.Create(
        s.MetaTitle, s.MetaDescription,
        s.OgImage is { } og ? new MediaId(og) : null).Value;

    public static DateRangeSnap From(DateRange r) => new(r.Start, r.End);
    public static DateRange To(DateRangeSnap s) => DateRange.Create(s.Start, s.End).Value;
}
