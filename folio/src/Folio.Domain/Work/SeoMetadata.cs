using Folio.Domain.Common;

namespace Folio.Domain.Work;

/// <summary>
/// What a search engine and a social card show for one page.
///
/// <para><c>OgImage</c> was the field this record did not have, and its absence is the one a
/// portfolio feels hardest: a link pasted into LinkedIn or a message renders as a grey box with a
/// title, because <c>og:image</c> is what those readers look for and nothing here could answer.
/// <c>SiteSettings.DefaultOgImage</c> existed, was settable and was stored - and sat behind an
/// owner-only endpoint, so no public reader could reach it either.</para>
///
/// <para>Per page rather than per site because the picture that sells a case study is the case
/// study's own cover, not one image standing in for everything. A page that names none falls back
/// to the site default, which is a decision for the reader of this value, not for this value.</para>
/// </summary>
public sealed record SeoMetadata
{
    private SeoMetadata(string? metaTitle, string? metaDescription, MediaId? ogImage)
    {
        MetaTitle = metaTitle;
        MetaDescription = metaDescription;
        OgImage = ogImage;
    }

    public string? MetaTitle { get; }
    public string? MetaDescription { get; }

    /// <summary>The picture a shared link shows. Null means the site default applies.</summary>
    public MediaId? OgImage { get; }

    public static readonly SeoMetadata Empty = new(null, null, null);

    public static Result<SeoMetadata> Create(
        string? metaTitle, string? metaDescription, MediaId? ogImage = null)
    {
        if (metaTitle is { Length: > 70 })
            return Result<SeoMetadata>.Fail(new Error("seo.title_long", "Meta title exceeds 70 characters."));
        if (metaDescription is { Length: > 160 })
            return Result<SeoMetadata>.Fail(new Error("seo.description_long", "Meta description exceeds 160 characters."));
        return Result<SeoMetadata>.Ok(new SeoMetadata(metaTitle, metaDescription, ogImage));
    }
}
