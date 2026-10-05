namespace Folio.Infrastructure.Passkeys;

/// <summary>
/// The challenge issued at the start of a WebAuthn ceremony, held until the browser answers it.
///
/// <para>Server-side on purpose. The challenge is the whole anti-replay mechanism, and handing it
/// to the client to give back would let the client choose it - which is the same as not having
/// one. The client gets an opaque handle instead.</para>
///
/// <para>Short-lived, and swept with the other ephemeral rows: a challenge that outlives its
/// ceremony is a replay window nobody is watching.</para>
///
/// <para>The Telegram link ceremony keeps its one-time codes here too, under its own purpose
/// (<see cref="Notifications.TelegramLinkCodes"/>): the same five columns for the same kind of
/// thing, and the purpose check keeps either ceremony from completing the other.</para>
/// </summary>
public sealed class WebAuthnChallenge
{
    private WebAuthnChallenge() { }

    public WebAuthnChallenge(
        Guid handle, Guid? userId, string purpose, string optionsJson, DateTimeOffset expiresAt)
    {
        Handle = handle;
        UserId = userId;
        Purpose = purpose;
        OptionsJson = optionsJson;
        ExpiresAt = expiresAt;
    }

    public Guid Handle { get; private set; }

    /// <summary>Null while authenticating: at that point nobody has said who they are yet.</summary>
    public Guid? UserId { get; private set; }

    /// <summary>"register", "authenticate" or "telegram-link". A registration challenge must not complete a sign-in.</summary>
    public string Purpose { get; private set; } = string.Empty;

    public string OptionsJson { get; private set; } = string.Empty;
    public DateTimeOffset ExpiresAt { get; private set; }
}
