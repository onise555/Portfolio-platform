using Folio.Domain.Common;

namespace Folio.Domain.Notifications;

/// <summary>
/// One browser that asked to be woken: the push service endpoint it was given, and the two keys
/// a payload would be encrypted to.
///
/// <para>This is what <c>PushSubscription.toJSON()</c> hands a page, stored as it came. The
/// endpoint is the address; the keys travel with it because a subscription without them cannot
/// carry content later, and asking the browser twice is not possible once it has gone. Nothing
/// here is validated beyond its shape - the push service, not this system, decides whether a
/// subscription is live, and says so with a 404 or 410 when it is not.</para>
/// </summary>
public sealed record PushSubscription(
    PushSubscriptionId Id, string Endpoint, string P256dh, string Auth, DateTimeOffset AddedAt)
{
    /// <summary>Push service endpoints are long, and some carry a token in the path.</summary>
    public const int MaxEndpointLength = 2_000;

    public const int MaxKeyLength = 200;

    public static Result<PushSubscription> Create(string? endpoint, string? p256dh, string? auth, DateTimeOffset at)
    {
        var address = endpoint?.Trim() ?? string.Empty;

        // https only: a push service endpoint is one by definition, and an http address here
        // would be this system posting the owner's notices in the clear to wherever a form said.
        if (address.Length is 0 or > MaxEndpointLength
            || !Uri.TryCreate(address, UriKind.Absolute, out var uri)
            || !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            return Result<PushSubscription>.Fail(new Error("notification.push_endpoint",
                $"A push subscription endpoint is an https URL of at most {MaxEndpointLength} characters."));

        var key = p256dh?.Trim() ?? string.Empty;
        var secret = auth?.Trim() ?? string.Empty;

        if (key.Length is 0 or > MaxKeyLength || secret.Length is 0 or > MaxKeyLength)
            return Result<PushSubscription>.Fail(new Error("notification.push_keys",
                $"A push subscription carries its p256dh and auth keys, each at most {MaxKeyLength} characters."));

        return Result<PushSubscription>.Ok(new PushSubscription(PushSubscriptionId.New(), address, key, secret, at));
    }
}

/// <summary>
/// Everything <see cref="NotificationSettings"/> keeps besides its Telegram chat: the rules, the
/// phone, the browsers.
///
/// <para>The shape the aggregate is stored in, surfaced so persistence can read and write it as
/// one document. The settings row has held its preferences as one JSON column since the day it
/// existed; the phone number and the push subscriptions joined that document rather than the
/// table, so that adding two addresses did not need a migration for a row there is one of. The
/// aggregate exposes the three parts separately and never this record; it exists for the
/// column.</para>
/// </summary>
public sealed record NotificationDocument(
    IReadOnlyList<NotificationPreference> Preferences,
    string? PhoneNumber,
    IReadOnlyList<PushSubscription> PushSubscriptions);
