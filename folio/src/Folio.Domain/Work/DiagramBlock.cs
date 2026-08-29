using Folio.Domain.Common;

namespace Folio.Domain.Work;

public sealed record DiagramBlock : ContentBlock
{
    public string Source { get; }
    public bool Interactive { get; }
    public IReadOnlyList<string> Steps { get; }

    private DiagramBlock(BlockId id, int order, BlockStyle style, string source, bool interactive, IReadOnlyList<string> steps)
        : base(id, order, style)
    {
        Source = source;
        Interactive = interactive;
        Steps = steps;
    }

    public static Result<DiagramBlock> Create(int order, string source, bool interactive,
        IReadOnlyList<string>? steps = null, BlockStyle? style = null, BlockId? id = null)
    {
        if (order < 0) return Result<DiagramBlock>.Fail(BlockErrors.Order);
        if (string.IsNullOrWhiteSpace(source))
            return Result<DiagramBlock>.Fail(new Error("block.diagram_source", "Diagram source is required."));
        var stepList = steps ?? Array.Empty<string>();
        if (stepList.Any(string.IsNullOrWhiteSpace))
            return Result<DiagramBlock>.Fail(new Error("block.steps_empty", "Diagram steps cannot be blank."));
        return Result<DiagramBlock>.Ok(new DiagramBlock(id ?? BlockId.New(), order, style ?? BlockStyle.Default,
            source, interactive, stepList.ToList()));
    }
}
