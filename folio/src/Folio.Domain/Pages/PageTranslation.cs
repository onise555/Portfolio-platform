using Folio.Domain.Common;
using Folio.Domain.Work;

namespace Folio.Domain.Pages;

/// <summary>
/// A page said again in another language: its title and its blocks. Blocks rather than a
/// string, because a page is its blocks - a translated title over untranslated prose would be
/// a page that lies about its language. Optional per page, as SPEC 19 asks.
/// </summary>
public sealed record PageTranslation(string Language, string Title, IReadOnlyList<ContentBlock> Blocks)
{
    public static Result<PageTranslation> Create(string? language, string? title, IReadOnlyList<ContentBlock>? blocks)
    {
        var code = Translation.Normalise(language);
        if (!Translation.IsSupported(code))
            return Result<PageTranslation>.Fail(new Error("translation.language",
                $"Supported languages are {string.Join(", ", Translation.Supported)}."));
        if (string.IsNullOrWhiteSpace(title) || title.Trim().Length > Page.MaxTitle)
            return Result<PageTranslation>.Fail(new Error("page.title", $"A title is required (max {Page.MaxTitle} chars)."));

        var content = blocks ?? Array.Empty<ContentBlock>();
        if (content.Count == 0)
            return Result<PageTranslation>.Fail(new Error("page.blocks_required", "A translated page needs content."));
        if (content.Count > Page.MaxBlocks)
            return Result<PageTranslation>.Fail(new Error("page.blocks_limit", $"At most {Page.MaxBlocks} blocks."));
        if (content.Select(b => b.Id).Distinct().Count() != content.Count)
            return Result<PageTranslation>.Fail(new Error("page.blocks_invalid", "Block ids must be unique."));

        return Result<PageTranslation>.Ok(new PageTranslation(code, title.Trim(), content.ToList()));
    }
}
