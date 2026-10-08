using Folio.Domain.Common;

namespace Folio.Domain.Work;

public sealed record DiagramBlock : ContentBlock
{
    public string Source { get; }
    public bool Interactive { get; }
    public IReadOnlyList<string> Steps { get; }

    /// <summary>A line under the block, as a media block has - optional, at most 300 characters.</summary>
    public string? Caption { get; }

    private DiagramBlock(BlockId id, int order, BlockStyle style, string source, bool interactive, IReadOnlyList<string> steps,
        string? caption = null)
        : base(id, order, style)
    {
        Caption = caption;
        Source = source;
        Interactive = interactive;
        Steps = steps;
    }

    public static Result<DiagramBlock> Create(int order, string source, bool interactive,
        IReadOnlyList<string>? steps = null, BlockStyle? style = null, BlockId? id = null, string? caption = null)
    {
        if (order < 0) return Result<DiagramBlock>.Fail(BlockErrors.Order);
        var captioned = BlockErrors.Caption(caption);
        if (captioned.IsFailure) return Result<DiagramBlock>.Fail(captioned.Error);
        if (string.IsNullOrWhiteSpace(source))
            return Result<DiagramBlock>.Fail(new Error("block.diagram_source", "Diagram source is required."));
        var stepList = steps ?? Array.Empty<string>();
        if (stepList.Any(string.IsNullOrWhiteSpace))
            return Result<DiagramBlock>.Fail(new Error("block.steps_empty", "Diagram steps cannot be blank."));
        return Result<DiagramBlock>.Ok(new DiagramBlock(id ?? BlockId.New(), order, style ?? BlockStyle.Default,
            source, interactive, stepList.ToList(), BlockErrors.Clean(caption)));
    }
}
