namespace Folio.Domain.Common;

/// <summary>
/// How an optional piece of text arrives everywhere in the domain: blank is absent, anything else
/// is kept trimmed. Written once here rather than as a private Clean in twelve aggregates.
/// </summary>
internal static class OptionalText
{
    public static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
