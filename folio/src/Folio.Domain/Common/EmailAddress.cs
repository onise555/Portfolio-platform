namespace Folio.Domain.Common;

/// <summary>
/// An email address, lower-cased, because here it is an identity.
///
/// <para>It was stored exactly as typed, and the comparison that finds a user is
/// <c>u.Email == parsed</c> - a plain equality whose meaning is decided by the database's
/// collation rather than by anything in this codebase. That made signing in depend on the
/// provider. Measured rather than assumed: LocalDB's default collation is
/// <c>SQL_Latin1_General_CP1_CI_AS</c>, so <c>Onise@example.com</c> finds the account registered
/// as <c>onise@example.com</c> and the unique index refuses to let both exist. SQLite compares
/// TEXT case-sensitively, so on every test run and every developer machine those same two
/// addresses are two different people: the lookup misses, sign-in fails, and a second account
/// registers over the first one's address.</para>
///
/// <para>Two different answers to "can I log in" is not something to leave to a collation setting
/// somebody may change. <see cref="Slug"/> already settles the same question by lower-casing in
/// its factory; this now does the same, so the unique index means the same thing on every
/// provider and a collation change cannot quietly alter who can sign in.</para>
///
/// <para>The local part of an address is case-sensitive by RFC 5321 and case-insensitive at every
/// mail provider anyone actually uses. This system had already chosen the second reading the
/// moment it put a unique index on the column; the choice is now made where it can be seen.</para>
/// </summary>
public sealed record EmailAddress
{
    private EmailAddress(string value) => Value = value;

    public string Value { get; }

    public static Result<EmailAddress> Create(string? raw)
    {
        var s = raw?.Trim().ToLowerInvariant() ?? string.Empty;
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
