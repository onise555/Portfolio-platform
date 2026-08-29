using Folio.Domain.Common;

namespace Folio.Domain.Feedbacks;

public readonly record struct Rating
{
    private Rating(int value) => Value = value;

    public int Value { get; }

    public static Result<Rating> Create(int value)
    {
        if (value is < 1 or > 5)
            return Result<Rating>.Fail(new Error("feedback.rating_range", "Rating must be between 1 and 5."));
        return Result<Rating>.Ok(new Rating(value));
    }
}
