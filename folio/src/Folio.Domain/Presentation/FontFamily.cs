using Folio.Domain.Common;

namespace Folio.Domain.Presentation;

public sealed record FontFamily
{
    private FontFamily(string name, FontFallback fallback)
    {
        Name = name;
        Fallback = fallback;
    }

    public string Name { get; }
    public FontFallback Fallback { get; }

    public static Result<FontFamily> Create(string name, FontFallback fallback)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 60)
            return Result<FontFamily>.Fail(new Error("font.name", "Font name is required (max 60 chars)."));
        return Result<FontFamily>.Ok(new FontFamily(name.Trim(), fallback));
    }
}
