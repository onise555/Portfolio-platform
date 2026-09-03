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

        // Checked here rather than at each call site, because there is no such thing as a
        // Markdown that is safe in one place and not another - and a check that has to be
        // remembered is one that will eventually be forgotten on the one path that matters.
        if (MarkdownSafety.Check(raw) is { } unsafeContent)
            return Result<Markdown>.Fail(unsafeContent);

        return Result<Markdown>.Ok(new Markdown(raw));
    }
}
