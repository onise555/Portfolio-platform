using Folio.Domain.Common;

namespace Folio.Domain.Work;

public sealed record DecisionBlock : ContentBlock
{
    public string Title { get; }
    public string Context { get; }
    public string Choice { get; }
    public string Tradeoff { get; }

    private DecisionBlock(BlockId id, int order, BlockStyle style, string title, string context, string choice, string tradeoff)
        : base(id, order, style)
    {
        Title = title;
        Context = context;
        Choice = choice;
        Tradeoff = tradeoff;
    }

    public static Result<DecisionBlock> Create(int order, string title, string context, string choice, string tradeoff, BlockStyle? style = null, BlockId? id = null)
    {
        if (order < 0) return Result<DecisionBlock>.Fail(BlockErrors.Order);
        var fields = new[] { title, context, choice, tradeoff };
        if (fields.Any(string.IsNullOrWhiteSpace) || fields.Any(f => f.Length > 2000))
            return Result<DecisionBlock>.Fail(new Error("block.decision_fields",
                "All decision fields are required (max 2000 chars each)."));
        return Result<DecisionBlock>.Ok(new DecisionBlock(id ?? BlockId.New(), order, style ?? BlockStyle.Default,
            title.Trim(), context.Trim(), choice.Trim(), tradeoff.Trim()));
    }
}
