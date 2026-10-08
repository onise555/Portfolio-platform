using Folio.Domain.Common;
using Folio.Domain.Work;

namespace Folio.Application.Contracts;

public static class BlockMapper
{
    /// <summary>
    /// One block, from the wire.
    ///
    /// <para><paramref name="existing"/> is the style the block already had, when this is a
    /// whole-list replace of blocks that already exist. It is carried over whenever the payload
    /// sends no style of its own, exactly as a section's layout and motion are: an editor that
    /// re-sends the list to fix a caption has no reason to carry the design with it, and losing
    /// the design to an omission is the failure that would be discovered on the page rather than
    /// in the response.</para>
    /// </summary>
    public static Result<ContentBlock> ToDomain(
        int order, BlockDto? dto, Domain.Work.BlockStyle? existing = null)
    {
        // The append path hands one block straight here without going through Mapping.All, so the
        // null guard that covers every list has to be repeated for the one. BlockDto is declared
        // non-nullable on the request and System.Text.Json does not enforce it: {"block":null}
        // reached the switch below and threw, which the caller saw as a 500.
        if (dto is null)
            return Result<ContentBlock>.Fail(new Error("block.missing",
                "The request carries no block."));

        // Carried through, so replacing the whole list keeps each block's identity. Without it
        // every save re-minted every id, and a thread anchored to one pointed at nothing - the
        // domain factories all take this parameter for exactly that reason.
        BlockId? id = dto.Id is { } given ? new BlockId(given) : null;

        // The same shape, and the same reason: every one of those factories also takes a style
        // and every caller had to default it, because BlockDto carried none. So a block could be
        // given a variant, an emphasis, a motion or an audience only by a domain test.
        var style = existing;
        if (dto.Style is not null)
        {
            var mapped = CompositionMapper.ToDomain(dto.Style);
            if (mapped.IsFailure) return Result<ContentBlock>.Fail(mapped.Error);
            style = mapped.Value;
        }

        // Present but hollow: {"block":{}} deserialises into a BlockDto whose Type is null,
        // because the record declares it non-nullable and System.Text.Json does not enforce that.
        // The switch below then dereferenced it and the caller saw a 500. Naming the kinds is the
        // difference between a message a client can act on and a trace id.
        if (string.IsNullOrWhiteSpace(dto.Type))
            return Result<ContentBlock>.Fail(new Error("block.type_required",
                "The block does not say what kind it is. One of: RichText, Media, Code, Diagram, "
                + "Comparison, Decision, Metrics, Embed."));

        switch (dto.Type.Trim().ToLowerInvariant())
        {
            case "richtext":
                {
                    var md = Domain.Common.Markdown.Create(dto.Markdown);
                    if (md.IsFailure) return Result<ContentBlock>.Fail(md.Error);
                    return Widen(RichTextBlock.Create(order, md.Value, style: style, id: id));
                }
            case "media":
                {
                    if (dto.MediaId is null)
                        return Result<ContentBlock>.Fail(new Error("block.media_required", "Media id is required."));
                    var layout = ParseEnum<MediaLayout>(dto.MediaLayout ?? "Inline", "block.media_layout");
                    if (layout.IsFailure) return Result<ContentBlock>.Fail(layout.Error);
                    return Widen(MediaBlock.Create(order, new MediaId(dto.MediaId.Value), layout.Value, dto.Caption, style: style, id: id));
                }
            case "code":
                return Widen(CodeBlock.Create(order, dto.Language ?? string.Empty, dto.Code ?? string.Empty,
                    dto.HighlightRange, dto.ScrollReveal, style: style, id: id, caption: dto.Caption));
            case "diagram":
                return Widen(DiagramBlock.Create(order, dto.DiagramSource ?? string.Empty, dto.Interactive, dto.Steps, style: style, id: id,
                    caption: dto.Caption));
            case "comparison":
                {
                    if (dto.BeforeMediaId is null || dto.AfterMediaId is null)
                        return Result<ContentBlock>.Fail(new Error("block.media_required",
                            "Before and after media are required."));
                    var mode = ParseEnum<ComparisonMode>(dto.ComparisonMode ?? "Slider", "block.comparison_mode");
                    if (mode.IsFailure) return Result<ContentBlock>.Fail(mode.Error);
                    return Widen(ComparisonBlock.Create(order,
                        new MediaId(dto.BeforeMediaId.Value), new MediaId(dto.AfterMediaId.Value), mode.Value,
                        style: style, id: id, caption: dto.Caption));
                }
            case "decision":
                return Widen(DecisionBlock.Create(order, dto.Title ?? string.Empty, dto.Context ?? string.Empty,
                    dto.Choice ?? string.Empty, dto.Tradeoff ?? string.Empty, style: style, id: id));
            case "metrics":
                {
                    var metrics = (dto.Metrics ?? Array.Empty<MetricDto>())
                        .Select(m => new Metric(m.Label, m.Value, m.Unit)).ToList();
                    return Widen(MetricsBlock.Create(order, metrics, style: style, id: id));
                }
            case "embed":
                {
                    var url = WebUrl.Create(dto.Url);
                    if (url.IsFailure) return Result<ContentBlock>.Fail(url.Error);
                    var provider = ParseEnum<EmbedProvider>(dto.EmbedProvider ?? "Other", "block.embed_provider");
                    if (provider.IsFailure) return Result<ContentBlock>.Fail(provider.Error);
                    return Widen(EmbedBlock.Create(order, url.Value, provider.Value, style: style, id: id, caption: dto.Caption));
                }
            default:
                return Result<ContentBlock>.Fail(new Error("block.unknown_type", $"Unknown block type '{dto.Type}'."));
        }
    }

    public static BlockDto FromDomain(ContentBlock block) => block switch
    {
        RichTextBlock b => new BlockDto("RichText", Markdown: b.Body.Value, Id: b.Id.Value, Style: CompositionMapper.FromDomain(b.Style)),
        MediaBlock b => new BlockDto("Media", MediaId: b.Media.Value,
            MediaLayout: b.Layout.ToString(), Caption: b.Caption, Id: b.Id.Value, Style: CompositionMapper.FromDomain(b.Style)),
        CodeBlock b => new BlockDto("Code", Language: b.Language, Code: b.Code,
            HighlightRange: b.HighlightRange, ScrollReveal: b.ScrollReveal, Caption: b.Caption, Id: b.Id.Value, Style: CompositionMapper.FromDomain(b.Style)),
        DiagramBlock b => new BlockDto("Diagram", DiagramSource: b.Source,
            Interactive: b.Interactive, Steps: b.Steps, Caption: b.Caption, Id: b.Id.Value, Style: CompositionMapper.FromDomain(b.Style)),
        ComparisonBlock b => new BlockDto("Comparison", BeforeMediaId: b.Before.Value,
            AfterMediaId: b.After.Value, ComparisonMode: b.Mode.ToString(), Caption: b.Caption, Id: b.Id.Value, Style: CompositionMapper.FromDomain(b.Style)),
        DecisionBlock b => new BlockDto("Decision", Title: b.Title, Context: b.Context,
            Choice: b.Choice, Tradeoff: b.Tradeoff, Id: b.Id.Value, Style: CompositionMapper.FromDomain(b.Style)),
        MetricsBlock b => new BlockDto("Metrics",
            Metrics: b.Metrics.Select(m => new MetricDto(m.Label, m.Value, m.Unit)).ToList(),
            Id: b.Id.Value, Style: CompositionMapper.FromDomain(b.Style)),
        EmbedBlock b => new BlockDto("Embed", Url: b.Url.Value, EmbedProvider: b.Provider.ToString(),
            Caption: b.Caption, Id: b.Id.Value, Style: CompositionMapper.FromDomain(b.Style)),
        _ => new BlockDto("Unknown")
    };

    private static Result<ContentBlock> Widen<T>(Result<T> result) where T : ContentBlock =>
        result.IsFailure ? Result<ContentBlock>.Fail(result.Error) : Result<ContentBlock>.Ok(result.Value);

    private static Result<T> ParseEnum<T>(string value, string errorCode) where T : struct, Enum =>
        Enum.TryParse<T>(value, ignoreCase: true, out var parsed)
            ? Result<T>.Ok(parsed)
            : Result<T>.Fail(new Error(errorCode, $"Invalid value '{value}' for {typeof(T).Name}."));
}
