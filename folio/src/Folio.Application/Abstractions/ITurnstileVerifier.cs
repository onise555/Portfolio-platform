namespace Folio.Application.Abstractions;

/// <summary>
/// SPEC 7.3's third guard on a public form: a challenge a browser passes and a script does not.
///
/// <para>A port because the challenge is somebody else's service, and because the two forms that
/// use it should not know which. ADR-25 applies: with no secret configured the verifier is off
/// and every submission passes this check, which is a stated mode rather than a failure - the
/// honeypot and the timing check still stand on their own.</para>
/// </summary>
public interface ITurnstileVerifier
{
    /// <summary>False when no secret is configured, in which case <see cref="Verify"/> always passes.</summary>
    bool IsEnabled { get; }

    /// <summary>
    /// The challenge's public half, which the page needs to render the widget that mints a token.
    /// Null when the check is off: a page given a key while nothing verifies would make visitors
    /// solve a challenge nobody reads.
    /// </summary>
    string? SiteKey { get; }

    /// <summary>
    /// Whether the token the form carried is one the challenge issued. The visitor's address is
    /// not sent along, though siteverify would take it: ARCHITECTURE 19 keeps the address out of
    /// everything but the rate limiter, and a token is already bound to the page that minted it.
    /// </summary>
    Task<bool> Verify(string? token, CancellationToken ct);
}
