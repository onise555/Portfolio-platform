namespace Folio.Infrastructure.Persistence;

/// <summary>
/// A term made to mean itself inside LIKE: its own <c>%</c>, <c>_</c>, <c>[</c> and backslash
/// escaped, wrapped in <c>%…%</c>, compared with <see cref="Escaper"/> as the escape character.
/// One copy, for search and for the owner's narrowing of a list alike - a second copy of an
/// escaping rule is the one that forgets <c>[</c>.
/// </summary>
public static class LikePattern
{
    public const string Escaper = "\\";

    public static string Contains(string term) => $"%{Escape(term)}%";

    public static string Escape(string term) => term
        .Replace("\\", "\\\\", StringComparison.Ordinal)
        .Replace("%", "\\%", StringComparison.Ordinal)
        .Replace("_", "\\_", StringComparison.Ordinal)
        .Replace("[", "\\[", StringComparison.Ordinal);
}
