using System.Security.Cryptography;

namespace Folio.Domain.Users;

/// <summary>
/// The way back in when the authenticator is gone: a phone lost, reset or left in a taxi.
///
/// <para>Without these, two-factor on a single-owner instance is a trap. The only person who can
/// lift it is an administrator, and the only administrator is the person locked out. Ten codes,
/// each good once, shown at enrolment and never again - the same shape every service that does
/// this well has settled on, because it is the one people actually keep.</para>
///
/// <para>Stored as SHA-256 digests, never as the codes. A code is a credential that skips the
/// second factor, so a database that held them in the clear would hand that skip to anybody who
/// could read it - the reason the reset token is a digest too.</para>
/// </summary>
public static class RecoveryCodes
{
    public const int Count = 10;

    /// <summary>
    /// Lowercase letters and digits with the ones people misread taken out: no 0/o, no 1/l/i.
    /// A code is typed from a sheet of paper in a hurry, and a code that cannot be read back is
    /// not a way back in.
    /// </summary>
    private const string Alphabet = "abcdefghjkmnpqrstuvwxyz23456789";

    /// <summary>Ten fresh codes, as "xxxxx-xxxxx". The plaintexts leave once and are not kept.</summary>
    public static IReadOnlyList<string> Generate()
    {
        var codes = new List<string>(Count);

        for (var i = 0; i < Count; i++)
        {
            var chars = new char[11];
            for (var c = 0; c < chars.Length; c++)
                chars[c] = c == 5 ? '-' : Alphabet[RandomNumberGenerator.GetInt32(Alphabet.Length)];
            codes.Add(new string(chars));
        }

        return codes;
    }

    /// <summary>
    /// Case, spaces and the dash are forgiven before hashing. Somebody reading a code off paper
    /// types it however it comes out, and refusing "ABCDE FGHJK" for "abcde-fghjk" would refuse
    /// the right code for its spelling.
    /// </summary>
    public static string DigestOf(string code)
    {
        var normal = new string((code ?? string.Empty)
            .Where(ch => !char.IsWhiteSpace(ch) && ch != '-')
            .Select(char.ToLowerInvariant)
            .ToArray());

        return Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(normal)));
    }
}
