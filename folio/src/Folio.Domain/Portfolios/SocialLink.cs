using Folio.Domain.Common;

namespace Folio.Domain.Portfolios;

public sealed record SocialLink
{
    private SocialLink(SocialKind kind, string label, WebUrl url)
    {
        Kind = kind;
        Label = label;
        Url = url;
    }

    public SocialKind Kind { get; }
    public string Label { get; }
    public WebUrl Url { get; }

    public static Result<SocialLink> Create(SocialKind kind, WebUrl url, string? label = null)
    {
        var resolved = string.IsNullOrWhiteSpace(label) ? kind.ToString() : label.Trim();
        if (resolved.Length > 40)
            return Result<SocialLink>.Fail(new Error("social.label", "Label exceeds 40 characters."));
        return Result<SocialLink>.Ok(new SocialLink(kind, resolved, url));
    }
}
