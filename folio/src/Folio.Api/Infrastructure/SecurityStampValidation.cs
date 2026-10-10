using System.Security.Claims;
using Folio.Application.Abstractions;
using Folio.Application.Auth;
using Folio.Domain.Common;
using Folio.Domain.Users;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace Folio.Api.Infrastructure;

/// <summary>
/// Makes changing a password actually end the other sessions.
///
/// <para><c>User.SecurityStamp</c> was built for this and connected to nothing. It is rotated when
/// a password is set or reset, when TOTP is enabled or disabled, when a passkey is removed, when
/// an account locks and when it is suspended; it is indexed, with a comment on the index saying
/// "every authenticated request compares the cookie's stamp against this one"; and it is asserted
/// by domain tests. No sign-in ever put it in a cookie and no request ever compared it.</para>
///
/// <para>The consequence is the one the field exists to prevent. Somebody whose session is stolen
/// changes their password, is told the other sessions are gone, and the stolen cookie keeps
/// working for its full seven days. <c>RemovePasskey</c>'s own summary promises the same thing.
/// Suspension was the only part that worked, because <c>UserAccess</c> re-reads status per
/// request for a different reason.</para>
///
/// <para>The cookie also names its <see cref="SignInSession"/>, and the row is checked after the
/// stamp: the stamp ends every session of an account at once, the row ends exactly one. A cookie
/// with no session claim is refused, for the reason a cookie with no stamp is - it was issued
/// before the mechanism, and ending sessions like it is what the mechanism is for.</para>
/// </summary>
public static class SecurityStampValidation
{
    /// <summary>Deliberately not a standard name: it is this application's claim, not a framework one.</summary>
    public const string ClaimType = "folio:stamp";

    /// <summary>The <see cref="SignInSession"/> the cookie belongs to.</summary>
    public const string SessionClaimType = "folio:sid";

    public static Claim For(Guid stamp) => new(ClaimType, stamp.ToString());

    public static Claim ForSession(Guid sessionId) => new(SessionClaimType, sessionId.ToString("N"));

    /// <summary>The session this request rides on, or null when the caller is not signed in.</summary>
    public static Guid? SessionOf(ClaimsPrincipal user) =>
        Guid.TryParse(user.FindFirstValue(SessionClaimType), out var id) ? id : null;

    /// <summary>
    /// Compares the stamp the cookie was issued with against the one the account holds now, and
    /// rejects the principal when they differ.
    ///
    /// <para>Checked on every authenticated request rather than on an interval. The framework's
    /// own identity stack revalidates every thirty minutes by default, which is a sensible
    /// trade when the check costs a database round trip that the request would not otherwise
    /// make. Here it makes one anyway - <c>UserAccess</c> loads the actor to check status - so
    /// the honest choice is the strict one: a stolen cookie stops working when the password
    /// changes, not up to half an hour later.</para>
    ///
    /// <para>A cookie with no stamp claim at all is rejected too. Those are the ones issued
    /// before this existed, and a session that predates the mechanism is exactly the session
    /// this is meant to be able to end.</para>
    /// </summary>
    public static async Task Validate(CookieValidatePrincipalContext context)
    {
        var principal = context.Principal;

        if (principal?.Identity?.IsAuthenticated != true) return;

        var users = context.HttpContext.RequestServices.GetService<IUserRepository>();

        // No repository means the application is not fully composed - a design-time or minimal
        // host. Rejecting every principal there would be a worse failure than not checking.
        if (users is null) return;

        var id = principal.FindFirstValue(ClaimTypes.NameIdentifier);
        var presented = principal.FindFirstValue(ClaimType);

        if (!Guid.TryParse(id, out var userId) || !Guid.TryParse(presented, out var stamp))
        {
            await Reject(context);
            return;
        }

        var services = context.HttpContext.RequestServices;
        var sessions = services.GetService<ISignInSessionRepository>();
        var clock = services.GetService<IDateTimeProvider>();

        // A host composed without sessions still checks the stamp, which is what it did before
        // sessions existed.
        if (sessions is null || clock is null)
        {
            var account = await users.GetById(new UserId(userId), context.HttpContext.RequestAborted);
            if (account is null || account.SecurityStamp != stamp) await Reject(context);
            return;
        }

        // Then the session the cookie names, read in the same round trip as the account: signed
        // out from another browser, issued under an older stamp, unused past its lifetime, or never
        // recorded (a cookie from before sessions were), and the cookie is refused the way a stale
        // stamp is. The stamp ends every session at once; the row is what ends exactly one.
        if (SessionOf(principal) is not { } sessionId)
        {
            await Reject(context);
            return;
        }

        var found = await sessions.GetWithAccount(new SignInSessionId(sessionId), context.HttpContext.RequestAborted);
        var now = clock.UtcNow;

        if (found is not { } pair
            || pair.Account.Id.Value != userId
            || pair.Account.SecurityStamp != stamp
            || !pair.Session.IsOpen(pair.Account.SecurityStamp, now))
        {
            await Reject(context);
            return;
        }

        var session = pair.Session;

        // Noted, not written: the request pays nothing for "last seen" (see ISessionActivity).
        if (now - session.LastSeenAt >= SignInSession.TouchInterval)
            services.GetService<ISessionActivity>()?.Seen(session.Id, now);
    }

    /// <summary>
    /// Re-issues this request's cookie with the account's current stamp.
    ///
    /// <para>Called after an operation that rotates the actor's own stamp - a password change,
    /// enrolling or dropping TOTP, removing a passkey. Without it the person doing the work is
    /// signed out by their own action, which is the opposite of what any of those operations are
    /// for: the point is to end the <em>other</em> sessions.</para>
    ///
    /// <para>Silent when the user cannot be loaded. The command has already succeeded at that
    /// point, so failing the response would report an error for work that was done.</para>
    /// </summary>
    public static async Task Restamp(HttpContext http, Guid actorId)
    {
        var users = http.RequestServices.GetService<IUserRepository>();
        if (users is null) return;

        var user = await users.GetById(new UserId(actorId), http.RequestAborted);
        if (user is null) return;

        // The session this request rides on follows the stamp, so it stays open while every other
        // session of the account - issued under the old stamp - is over.
        if (SessionOf(http.User) is { } sessionId
            && http.RequestServices.GetService<ICommandHandler<FollowStampCommand, bool>>() is { } follow)
            await Follow(follow, actorId, sessionId, http.RequestAborted);

        // The name and the address are re-read with the stamp. The cookie carries both for
        // /auth/me, and a session that renamed itself or moved its address would otherwise keep
        // answering with the old ones until it signed in again.
        var identity = new ClaimsIdentity(
            http.User.Claims
                .Where(c => c.Type is not (ClaimType or ClaimTypes.Name or ClaimTypes.Email))
                .Append(new Claim(ClaimTypes.Name, user.DisplayName))
                .Append(new Claim(ClaimTypes.Email, user.Email.Value))
                .Append(For(user.SecurityStamp)),
            CookieAuthenticationDefaults.AuthenticationScheme);

        await http.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity));
    }

    /// <summary>
    /// The use case behind keeping this session, taken as a parameter like every other dispatch
    /// in this assembly, so the rule that every use case is reachable can see who reaches it.
    /// </summary>
    private static Task Follow(
        ICommandHandler<FollowStampCommand, bool> follow, Guid actorId, Guid sessionId, CancellationToken ct) =>
        follow.Handle(new FollowStampCommand(actorId, sessionId), ct);

    public static void Wire(CookieAuthenticationOptions options) =>
        options.Events.OnValidatePrincipal = Validate;

    private static async Task Reject(CookieValidatePrincipalContext context)
    {
        context.RejectPrincipal();

        // Signed out as well as rejected, so the browser stops sending a cookie that will never
        // be accepted again. Without this the same dead cookie costs a database read on every
        // subsequent request.
        await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    }
}
