using Folio.Domain.Common;

namespace Folio.Domain.Work;

public sealed record SeoMetadata
{
    private SeoMetadata(string? metaTitle, string? metaDescription)
    {
        MetaTitle = metaTitle;
        MetaDescription = metaDescription;
    }

    public string? MetaTitle { get; }
    public string? MetaDescription { get; }

    public static readonly SeoMetadata Empty = new(null, null);

    public static Result<SeoMetadata> Create(string? metaTitle, string? metaDescription)
    {
        if (metaTitle is { Length: > 70 })
            return Result<SeoMetadata>.Fail(new Error("seo.title_long", "Meta title exceeds 70 characters."));
        if (metaDescription is { Length: > 160 })
            return Result<SeoMetadata>.Fail(new Error("seo.description_long", "Meta description exceeds 160 characters."));
        return Result<SeoMetadata>.Ok(new SeoMetadata(metaTitle, metaDescription));
    }
}
