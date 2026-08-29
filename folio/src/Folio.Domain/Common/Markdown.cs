using System.Text.RegularExpressions;

namespace Folio.Domain.Common;

public sealed record Markdown
{
    public const int MaxLength = 50_000;

    private Markdown(string value) => Value = value;

    public string Value { get; }

    public static Result<Markdown> Create(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return Result<Markdown>.Fail(new Error("markdown.empty", "Content is required."));
        if (raw.Length > MaxLength)
            return Result<Markdown>.Fail(new Error("markdown.too_long", $"Content exceeds {MaxLength} characters."));
        return Result<Markdown>.Ok(new Markdown(raw));
    }
}
