using System.Text.RegularExpressions;

namespace Folio.Domain.Common;

public sealed record WebUrl
{
    private WebUrl(string value) => Value = value;

    public string Value { get; }

    public static Result<WebUrl> Create(string? raw)
    {
        var s = raw?.Trim() ?? string.Empty;
        var ok = Uri.TryCreate(s, UriKind.Absolute, out var uri)
                 && (uri!.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
        if (!ok)
            return Result<WebUrl>.Fail(new Error("url.invalid", "URL must be absolute http(s)."));
        return Result<WebUrl>.Ok(new WebUrl(s));
    }

    public override string ToString() => Value;
}
