using Folio.Domain.Common;

namespace Folio.Domain.Work;

public sealed record RichTextBlock : ContentBlock
{
    public Markdown Body { get; }

    private RichTextBlock(BlockId id, int order, BlockStyle style, Markdown body)
        : base(id, order, style) => Body = body;

    public static Result<RichTextBlock> Create(int order, Markdown body, BlockStyle? style = null, BlockId? id = null)
    {
        if (order < 0) return Result<RichTextBlock>.Fail(BlockErrors.Order);
        return Result<RichTextBlock>.Ok(new RichTextBlock(id ?? BlockId.New(), order, style ?? BlockStyle.Default, body));
    }
}
