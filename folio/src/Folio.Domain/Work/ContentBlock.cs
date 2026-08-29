using Folio.Domain.Common;

namespace Folio.Domain.Work;

public abstract record ContentBlock(BlockId Id, int Order, BlockStyle Style);

internal static class BlockErrors
{
    public static readonly Error Order = new("block.order", "Block order cannot be negative.");
}
