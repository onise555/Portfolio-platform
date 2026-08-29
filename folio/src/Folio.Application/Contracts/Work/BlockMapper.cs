using Folio.Domain.Common;
using Folio.Domain.Work;

namespace Folio.Application.Contracts;

public static class BlockMapper
{
    public static Result<ContentBlock> ToDomain(int order, BlockDto dto)
    {
        switch (dto.Type.Trim().ToLowerInvariant())
        {
            case "richtext":
            {
                var md = Domain.Common.Markdown.Create(dto.Markdown);
                if (md.IsFailure) return Result<ContentBlock>.Fail(md.Error);
                return Widen(RichTextBlock.Create(order, md.Value));
            }
            case "media":
            {
                if (dto.MediaId is null)
                    return Result<ContentBlock>.Fail(new Error("block.media_required", "Media id is required."));
                var layout = ParseEnum<MediaLayout>(dto.MediaLayout ?? "Inline", "block.media_layout");
                if (layout.IsFailure) return Result<ContentBlock>.Fail(layout.Error);
                return Widen(MediaBlock.Create(order, new MediaId(dto.MediaId.Value), layout.Value, dto.Caption));
            }
            case "code":
                return Widen(CodeBlock.Create(order, dto.Language ?? string.Empty, dto.Code ?? string.Empty,
                    dto.HighlightRange, dto.ScrollReveal));
            case "diagram":
                return Widen(DiagramBlock.Create(order, dto.DiagramSource ?? string.Empty, dto.Interactive, dto.Steps));
            case "comparison":
            {
                if (dto.BeforeMediaId is null || dto.AfterMediaId is null)
                    return Result<ContentBlock>.Fail(new Error("block.media_required",
                        "Before and after media are required."));
                var mode = ParseEnum<ComparisonMode>(dto.ComparisonMode ?? "Slider", "block.comparison_mode");
                if (mode.IsFailure) return Result<ContentBlock>.Fail(mode.Error);
                return Widen(ComparisonBlock.Create(order,
                    new MediaId(dto.BeforeMediaId.Value), new MediaId(dto.AfterMediaId.Value), mode.Value));
            }
            case "decision":
                return Widen(DecisionBlock.Create(order, dto.Title ?? string.Empty, dto.Context ?? string.Empty,
                    dto.Choice ?? string.Empty, dto.Tradeoff ?? string.Empty));
            case "metrics":
            {
                var metrics = (dto.Metrics ?? Array.Empty<MetricDto>())
                    .Select(m => new Metric(m.Label, m.Value, m.Unit)).ToList();
                return Widen(MetricsBlock.Create(order, metrics));
            }
            case "embed":
            {
                var url = WebUrl.Create(dto.Url);
                if (url.IsFailure) return Result<ContentBlock>.Fail(url.Error);
                var provider = ParseEnum<EmbedProvider>(dto.EmbedProvider ?? "Other", "block.embed_provider");
                if (provider.IsFailure) return Result<ContentBlock>.Fail(provider.Error);
                return Widen(EmbedBlock.Create(order, url.Value, provider.Value));
            }
            default:
                return Result<ContentBlock>.Fail(new Error("block.unknown_type", $"Unknown block type '{dto.Type}'."));
        }
    }

    public static BlockDto FromDomain(ContentBlock block) => block switch
    {
        RichTextBlock b => new BlockDto("richText", Markdown: b.Body.Value),
        MediaBlock b => new BlockDto("media", MediaId: b.Media.Value,
            MediaLayout: b.Layout.ToString(), Caption: b.Caption),
        CodeBlock b => new BlockDto("code", Language: b.Language, Code: b.Code,
            HighlightRange: b.HighlightRange, ScrollReveal: b.ScrollReveal),
        DiagramBlock b => new BlockDto("diagram", DiagramSource: b.Source,
            Interactive: b.Interactive, Steps: b.Steps),
        ComparisonBlock b => new BlockDto("comparison", BeforeMediaId: b.Before.Value,
            AfterMediaId: b.After.Value, ComparisonMode: b.Mode.ToString()),
        DecisionBlock b => new BlockDto("decision", Title: b.Title, Context: b.Context,
            Choice: b.Choice, Tradeoff: b.Tradeoff),
        MetricsBlock b => new BlockDto("metrics",
            Metrics: b.Metrics.Select(m => new MetricDto(m.Label, m.Value, m.Unit)).ToList()),
        EmbedBlock b => new BlockDto("embed", Url: b.Url.Value, EmbedProvider: b.Provider.ToString()),
        _ => new BlockDto("unknown")
    };

    private static Result<ContentBlock> Widen<T>(Result<T> result) where T : ContentBlock =>
        result.IsFailure ? Result<ContentBlock>.Fail(result.Error) : Result<ContentBlock>.Ok(result.Value);

    private static Result<T> ParseEnum<T>(string value, string errorCode) where T : struct, Enum =>
        Enum.TryParse<T>(value, ignoreCase: true, out var parsed)
            ? Result<T>.Ok(parsed)
            : Result<T>.Fail(new Error(errorCode, $"Invalid value '{value}' for {typeof(T).Name}."));
}
