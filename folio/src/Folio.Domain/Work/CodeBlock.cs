using Folio.Domain.Common;

namespace Folio.Domain.Work;

public sealed record CodeBlock : ContentBlock
{
    public string Language { get; }
    public string Code { get; }
    public string? HighlightRange { get; }
    public bool ScrollReveal { get; }

    /// <summary>A line under the block, as a media block has - optional, at most 300 characters.</summary>
    public string? Caption { get; }

    private CodeBlock(BlockId id, int order, BlockStyle style, string language, string code, string? highlightRange, bool scrollReveal,
        string? caption = null)
        : base(id, order, style)
    {
        Caption = caption;
        Language = language;
        Code = code;
        HighlightRange = highlightRange;
        ScrollReveal = scrollReveal;
    }

    public static Result<CodeBlock> Create(int order, string language, string code,
        string? highlightRange = null, bool scrollReveal = false, BlockStyle? style = null, BlockId? id = null,
        string? caption = null)
    {
        if (order < 0) return Result<CodeBlock>.Fail(BlockErrors.Order);
        var captioned = BlockErrors.Caption(caption);
        if (captioned.IsFailure) return Result<CodeBlock>.Fail(captioned.Error);
        if (string.IsNullOrWhiteSpace(language) || language.Length > 40)
            return Result<CodeBlock>.Fail(new Error("block.language", "Language is required (max 40 chars)."));
        if (string.IsNullOrWhiteSpace(code) || code.Length > 20_000)
            return Result<CodeBlock>.Fail(new Error("block.code", "Code is required (max 20000 chars)."));
        if (highlightRange is not null && !IsValidRange(highlightRange))
            return Result<CodeBlock>.Fail(new Error("block.highlight_range", "Highlight range must look like '3-12'."));
        return Result<CodeBlock>.Ok(new CodeBlock(id ?? BlockId.New(), order, style ?? BlockStyle.Default,
            language.Trim(), code, highlightRange, scrollReveal, BlockErrors.Clean(caption)));
    }

    private static bool IsValidRange(string s)
    {
        var parts = s.Split('-');
        return parts.Length == 2
               && int.TryParse(parts[0], out var a) && int.TryParse(parts[1], out var b)
               && a >= 1 && b >= a;
    }
}
