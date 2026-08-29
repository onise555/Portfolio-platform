using Folio.Domain.Common;

namespace Folio.Domain.Presentation;

public sealed record TypeScale
{
    private TypeScale(IReadOnlyList<int> sizesPx) => SizesPx = sizesPx;

    public IReadOnlyList<int> SizesPx { get; }

    public static Result<TypeScale> Create(IReadOnlyList<int> sizesPx)
    {
        if (sizesPx is not { Count: >= 5 and <= 10 })
            return Result<TypeScale>.Fail(new Error("typescale.count", "Type scale needs 5..10 sizes."));
        if (sizesPx.Any(s => s is < 10 or > 120))
            return Result<TypeScale>.Fail(new Error("typescale.range", "Type sizes must be 10..120 px."));
        for (var i = 1; i < sizesPx.Count; i++)
        {
            if (sizesPx[i] <= sizesPx[i - 1])
                return Result<TypeScale>.Fail(new Error("typescale.order", "Type sizes must strictly increase."));
        }
        return Result<TypeScale>.Ok(new TypeScale(sizesPx.ToList()));
    }
}
