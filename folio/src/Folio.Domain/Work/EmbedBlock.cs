using Folio.Domain.Common;

namespace Folio.Domain.Work;

public sealed record EmbedBlock : ContentBlock
{
    public WebUrl Url { get; }
    public EmbedProvider Provider { get; }

    /// <summary>A line under the block, as a media block has - optional, at most 300 characters.</summary>
    public string? Caption { get; }

    private EmbedBlock(BlockId id, int order, BlockStyle style, WebUrl url, EmbedProvider provider, string? caption = null)
        : base(id, order, style)
    {
        Caption = caption;
        Url = url;
        Provider = provider;
    }

    public static Result<EmbedBlock> Create(int order, WebUrl url, EmbedProvider provider, BlockStyle? style = null, BlockId? id = null,
        string? caption = null)
    {
        if (order < 0) return Result<EmbedBlock>.Fail(BlockErrors.Order);
        var captioned = BlockErrors.Caption(caption);
        if (captioned.IsFailure) return Result<EmbedBlock>.Fail(captioned.Error);
        return Result<EmbedBlock>.Ok(new EmbedBlock(id ?? BlockId.New(), order, style ?? BlockStyle.Default, url, provider,
            BlockErrors.Clean(caption)));
    }
}
