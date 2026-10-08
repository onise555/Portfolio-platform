using System.Security.Claims;
using Folio.Application.Abstractions;
using Folio.Domain.Common;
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
/// </summary>
public static class SecurityStampValidation
{
    /// <summary>Deliberately not a standard name: it is this application's claim, not a framework one.</summary>
    public const string ClaimType = "folio:stamp";

    public static Claim For(Guid stamp) => new(ClaimType, stamp.ToString());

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

        var user = await users.GetById(new UserId(userId), context.HttpContext.RequestAborted);

        if (user is null || user.SecurityStamp != stamp) await Reject(context);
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
