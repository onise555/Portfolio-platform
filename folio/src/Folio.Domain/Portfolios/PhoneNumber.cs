using Folio.Domain.Common;

namespace Folio.Domain.Portfolios;

public sealed record PhoneNumber
{
    private PhoneNumber(string value) => Value = value;

    public string Value { get; }

    public static Result<PhoneNumber> Create(string? raw)
    {
        var s = new string((raw ?? string.Empty)
            .Where(c => !char.IsWhiteSpace(c) && c != '-' && c != '(' && c != ')')
            .ToArray());
        var digits = s.StartsWith('+') ? s[1..] : s;
        if (digits.Length is < 7 or > 15 || !digits.All(char.IsDigit))
            return Result<PhoneNumber>.Fail(new Error("phone.invalid",
                "Phone must contain 7-15 digits with an optional leading +."));
        return Result<PhoneNumber>.Ok(new PhoneNumber(s));
    }

    public override string ToString() => Value;
}
