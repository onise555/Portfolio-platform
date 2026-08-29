using Folio.Domain.Common;

namespace Folio.Domain.Feedbacks;

public sealed record FeedbackBody
{
    public const int MinLength = 10;
    public const int MaxLength = 2000;

    private FeedbackBody(string value) => Value = value;

    public string Value { get; }

    public static Result<FeedbackBody> Create(string? raw)
    {
        var s = raw?.Trim() ?? string.Empty;
        if (s.Length is < MinLength or > MaxLength)
            return Result<FeedbackBody>.Fail(new Error("feedback.body_length",
                $"Feedback must be {MinLength}..{MaxLength} characters."));
        return Result<FeedbackBody>.Ok(new FeedbackBody(s));
    }
}
