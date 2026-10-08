using System.Text.Json;
using System.Text.Json.Nodes;

namespace Folio.Application.Outbox;

/// <summary>
/// What an administrator sees of a payload: everything but the secrets.
///
/// <para>The outbox list exists so a person can see what failed and why, and a password reset
/// event carries the plaintext token that the user row deliberately keeps only as a digest. The
/// list handed it to anybody who could open the admin - which is every administrator, and every
/// screenshot of the screen. Masking here, at the one place the payload leaves the server for a
/// person, keeps the outbox auditable without making it a store of live credentials.</para>
///
/// <para>Matched on the property name, at any depth: anything containing <c>token</c>,
/// <c>secret</c> or <c>password</c>, and a property named exactly <c>code</c>. Exactly, because
/// <c>countryCode</c> and <c>languageCode</c> are the kind of thing an administrator reads a
/// payload for, and masking them would hide the answer to "where did this come from". A payload
/// that is not JSON is shown as it is: there is no structure to find a secret in, and every event
/// this system writes is JSON.</para>
/// </summary>
public static class PayloadMask
{
    public const string Mask = "•••";

    public static string Apply(string payload)
    {
        if (string.IsNullOrWhiteSpace(payload)) return payload;

        JsonNode? root;
        try
        {
            root = JsonNode.Parse(payload);
        }
        catch (JsonException)
        {
            return payload;
        }

        if (root is null || !Walk(root)) return payload;

        return root.ToJsonString(new JsonSerializerOptions
        {
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        });
    }

    public static bool IsSecret(string name) =>
        name.Contains("token", StringComparison.OrdinalIgnoreCase)
        || name.Contains("secret", StringComparison.OrdinalIgnoreCase)
        || name.Contains("password", StringComparison.OrdinalIgnoreCase)
        || name.Equals("code", StringComparison.OrdinalIgnoreCase);

    /// <summary>True when anything was masked, so an untouched payload goes back byte for byte.</summary>
    private static bool Walk(JsonNode node)
    {
        var masked = false;

        switch (node)
        {
            case JsonObject obj:
                foreach (var name in obj.Select(p => p.Key).ToList())
                {
                    if (IsSecret(name) && obj[name] is not null)
                    {
                        obj[name] = Mask;
                        masked = true;
                    }
                    else if (obj[name] is { } child)
                    {
                        masked |= Walk(child);
                    }
                }
                break;

            case JsonArray array:
                foreach (var item in array)
                    if (item is not null) masked |= Walk(item);
                break;
        }

        return masked;
    }
}
