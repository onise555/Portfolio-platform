namespace Folio.Application.Common;

/// <summary>
/// A page request that cannot be abused. Callers may ask for a bigger page; they cannot ask
/// for an unbounded one, which is the difference between a slow endpoint and an outage.
/// </summary>
public sealed record PageRequest
{
    public const int DefaultSize = 20;
    public const int MaxSize = 100;

    private PageRequest(int number, int size)
    {
        Number = number;
        Size = size;
    }

    public int Number { get; }
    public int Size { get; }
    public int Skip => (Number - 1) * Size;

    public static readonly PageRequest Default = new(1, DefaultSize);

    public static PageRequest Of(int? number, int? size) =>
        new(Math.Max(1, number ?? 1), Math.Clamp(size ?? DefaultSize, 1, MaxSize));
}

public sealed record Page<T>(IReadOnlyList<T> Items, int TotalCount, int PageNumber, int PageSize)
{
    public int TotalPages => PageSize <= 0 ? 0 : (int)Math.Ceiling(TotalCount / (double)PageSize);
    public bool HasNext => PageNumber < TotalPages;
    public bool HasPrevious => PageNumber > 1;

    public Page<TOut> Map<TOut>(Func<T, TOut> selector) =>
        new(Items.Select(selector).ToList(), TotalCount, PageNumber, PageSize);

    public static Page<T> Empty(PageRequest request) =>
        new(Array.Empty<T>(), 0, request.Number, request.Size);
}
