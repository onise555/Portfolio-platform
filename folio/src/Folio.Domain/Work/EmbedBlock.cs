using Folio.Domain.Common;

namespace Folio.Domain.Work;

public sealed record EmbedBlock : ContentBlock
{
    public WebUrl Url { get; }
    public EmbedProvider Provider { get; }

    private EmbedBlock(BlockId id, int order, BlockStyle style, WebUrl url, EmbedProvider provider)
        : base(id, order, style)
    {
        Url = url;
        Provider = provider;
    }

    public static Result<EmbedBlock> Create(int order, WebUrl url, EmbedProvider provider, BlockStyle? style = null, BlockId? id = null)
    {
        if (order < 0) return Result<EmbedBlock>.Fail(BlockErrors.Order);
        return Result<EmbedBlock>.Ok(new EmbedBlock(id ?? BlockId.New(), order, style ?? BlockStyle.Default, url, provider));
    }
}
