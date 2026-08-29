using System.Text.RegularExpressions;

namespace Folio.Domain.Common;

public sealed record EmailAddress
{
    private EmailAddress(string value) => Value = value;

    public string Value { get; }

    public static Result<EmailAddress> Create(string? raw)
    {
        var s = raw?.Trim() ?? string.Empty;
        if (s.Length is 0 or > 254)
            return Result<EmailAddress>.Fail(new Error("email.invalid", "Email address is invalid."));

        var at = s.IndexOf('@');
        var lastDot = s.LastIndexOf('.');
        var valid = at > 0 && at < s.Length - 3 && lastDot > at + 1 && lastDot < s.Length - 1
                    && s.IndexOf('@', at + 1) < 0 && !s.Contains(' ');
        if (!valid)
            return Result<EmailAddress>.Fail(new Error("email.invalid", "Email address is invalid."));

        return Result<EmailAddress>.Ok(new EmailAddress(s));
    }

    public override string ToString() => Value;
}
