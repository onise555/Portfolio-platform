using Folio.Domain.Common;

namespace Folio.Domain.Composition;

public readonly record struct AspectRatio
{
    private AspectRatio(int width, int height)
    {
        Width = width;
        Height = height;
    }

    public int Width { get; }
    public int Height { get; }

    public static Result<AspectRatio> Create(int width, int height)
    {
        if (width is < 1 or > 32 || height is < 1 or > 32)
            return Result<AspectRatio>.Fail(new Error("aspect.out_of_range", "Aspect parts must be 1..32."));
        return Result<AspectRatio>.Ok(new AspectRatio(width, height));
    }
}
