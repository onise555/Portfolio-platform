using System.Security.Claims;
using System.Security.Cryptography;
using Folio.Api.Common;
using Folio.Application.Abstractions;
using Folio.Application.Auth;
using Folio.Application.Contracts;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace Folio.Api.Infrastructure;

/// <summary>
/// The one way a sign-in becomes a cookie: a session row first, then a cookie that names it.
///
/// <para>The password and the passkey endpoints each built the identity by hand, four claims in
/// the same order twice. A third claim-builder for sessions would have been a third place for the
/// two to drift, so both now come here.</para>
///
/// <para><b>The device cookie.</b> <c>folio.device</c> is a random value the browser keeps for a
/// long time and sends only to the sign-in routes. It is not a session and grants nothing: it is
/// how the next sign-in from the same browser is recognised as the same device, so a sign-in from
/// a new one can be told to the owner. The server keeps its digest, never the value. HttpOnly and
/// SameSite=Strict like the session cookie, and scoped to <c>/api/v1/auth</c>, so no page and no
/// other route ever sees it.</para>
/// </summary>
public static class SignInCookies
{
    public const string DeviceCookie = "folio.device";
    public const string DevicePath = "/api/v1/auth";

    /// <summary>Chrome's ceiling on a cookie's lifetime; asking for longer is clamped to it anyway.</summary>
    private static readonly TimeSpan DeviceLifetime = TimeSpan.FromDays(400);

    /// <summary>
    /// Starts the session and signs the browser in with a cookie that carries its id. Null on
    /// success; the problem to answer with when the session could not be started.
    /// </summary>
    public static async Task<IResult?> Issue(
        HttpContext http, SignedInUserDto user, bool persistent,
        ICommandHandler<StartSignInSessionCommand, Guid> start,
        ICommandHandler<EndSignInSessionCommand, bool> end, CancellationToken ct)
    {
        var device = DeviceToken(http);

        // A browser already signed in to another account is about to swap its cookie, so that
        // account's session is over here: left open it would sit in the other account's list as a
        // browser nobody holds. The same account's earlier session on this device is closed by
        // the session start itself.
        if (SecurityStampValidation.SessionOf(http.User) is { } previous
            && Guid.TryParse(http.User.FindFirstValue(ClaimTypes.NameIdentifier), out var previousUser)
            && previousUser != user.Id)
            await end.Handle(new EndSignInSessionCommand(previousUser, previous), ct);

        var started = await start.Handle(new StartSignInSessionCommand(
            user.Id, device,
            http.Request.Headers.UserAgent.ToString(),
            http.Request.Headers["CF-IPCity"].ToString(),
            http.Request.Headers["CF-IPCountry"].ToString(),
            persistent), ct);

        if (started.IsFailure) return ApiResults.Problem(started.Error);

        // The cookie carries identity only. Role and status are re-read from the database on
        // every request, so suspending an account takes effect immediately rather than when the
        // cookie happens to expire - and the session row is re-read the same way, so signing one
        // browser out does too.
        var principal = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new Claim(ClaimTypes.Name, user.DisplayName),
            new Claim(ClaimTypes.Email, user.Email),
            SecurityStampValidation.For(user.SecurityStamp),
            SecurityStampValidation.ForSession(started.Value),
        }, CookieAuthenticationDefaults.AuthenticationScheme));

        await http.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            principal,
            new AuthenticationProperties { IsPersistent = persistent });

        WriteDevice(http, device);

        // SignInAsync writes the cookie for the next request; it does not change who this request
        // is from. Anything later in this one - the antiforgery token among them - still sees an
        // anonymous caller unless it is told, and a token minted for nobody is refused by the
        // first write that uses it.
        http.User = principal;
        return null;
    }

    /// <summary>
    /// The browser's device token: the one it sent, when it looks like one this server minted, or
    /// a fresh one. Anything else in the cookie is replaced rather than trusted - the value is
    /// digested and compared, never parsed, but a cookie of arbitrary length is not worth hashing.
    /// </summary>
    private static string DeviceToken(HttpContext http)
    {
        var presented = http.Request.Cookies[DeviceCookie];

        if (presented is { Length: 43 } && presented.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
            return presented;

        return Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .Replace('+', '-').Replace('/', '_').TrimEnd('=');
    }

    /// <summary>Written on every sign-in, so the lifetime runs from the last time the device was used.</summary>
    private static void WriteDevice(HttpContext http, string token)
    {
        var environment = http.RequestServices.GetService<IWebHostEnvironment>();

        http.Response.Cookies.Append(DeviceCookie, token, new CookieOptions
        {
            HttpOnly = true,
            SameSite = SameSiteMode.Strict,
            // As the session cookie: always Secure in production, and over http only in
            // Development, where the dev server has no certificate.
            Secure = environment?.IsDevelopment() != true || http.Request.IsHttps,
            Path = DevicePath,
            MaxAge = DeviceLifetime,
            IsEssential = true,
        });
    }
}
