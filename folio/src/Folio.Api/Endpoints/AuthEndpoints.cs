using System.Security.Claims;
using Folio.Api.Common;
using Folio.Api.Infrastructure;
using Folio.Api.Requests;
using Folio.Application.Abstractions;
using Folio.Application.Auth;
using Folio.Application.Contracts;
using Folio.Application.Users;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;

namespace Folio.Api.Endpoints;

public static class AuthEndpoints
{
    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/auth").WithTags("Auth").WithFolioProblems(ownerOnly: false);

        group.MapPost("/login", async (SignInRequest r, HttpContext http,
            ICommandHandler<SignInCommand, SignedInUserDto> h,
            ICommandHandler<StartSignInSessionCommand, Guid> start,
            ICommandHandler<EndSignInSessionCommand, bool> end, CancellationToken ct) =>
        {
            var result = await h.Handle(new SignInCommand(r.Email, r.Password, r.Code), ct);
            if (result.IsFailure) return ApiResults.Problem(result.Error);

            if (await SignInCookies.Issue(http, result.Value, r.RememberMe, start, end, ct) is { } refused)
                return refused;

            // The client's shape, not the server's: SignedInUserDto carries the security stamp,
            // which is on the list of state that never leaves the server.
            return Results.Ok(result.Value.AsCurrentUser());
        })
            .WithName("SignIn")
            .Produces<CurrentUserDto>(StatusCodes.Status200OK)
            .WithSummary("One failure code for every reason, so the form cannot be used to enumerate accounts.")
            .RequireRateLimiting(RateLimitPolicies.Credentials);

        // SPEC 7.2 puts these ahead of the password. A passkey cannot be phished: the signature
        // is bound to the origin that asked for it, so a convincing copy of this site gets nothing.

        group.MapPost("/passkeys/register/begin", (ICurrentUser user,
                ICommandHandler<BeginPasskeyRegistrationCommand, CeremonyStartDto> h,
                CancellationToken ct) =>
            user.Guarded(actor => h.Send(new BeginPasskeyRegistrationCommand(actor), ct)))
            .WithName("BeginPasskeyRegistration")
            .Produces<CeremonyStartDto>(StatusCodes.Status200OK)
            .RequireAuthorization()
            .WithSummary("The challenge is kept server-side; the client gets an opaque handle.");

        group.MapPost("/passkeys/register/complete", (PasskeyRegistrationRequest r, ICurrentUser user,
                ICommandHandler<CompletePasskeyRegistrationCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new CompletePasskeyRegistrationCommand(
                actor, r.Handle, r.ResponseJson, r.Name), ct)))
            .WithName("CompletePasskeyRegistration")
            .Produces(StatusCodes.Status204NoContent)
            .RequireAuthorization();

        group.MapPost("/passkeys/login/begin", (
                ICommandHandler<BeginPasskeyAuthenticationCommand, CeremonyStartDto> h,
                CancellationToken ct) =>
            h.Send(new BeginPasskeyAuthenticationCommand(), ct))
            .WithName("BeginPasskeyAuthentication")
            .Produces<CeremonyStartDto>(StatusCodes.Status200OK)
            .WithSummary("Names no account: the authenticator says who it is, so nobody can probe. "
                         + "Limited on its own, looser window: the login page asks once per load.")
            .RequireRateLimiting(RateLimitPolicies.PasskeyBegin);

        group.MapPost("/passkeys/login/complete", async (PasskeyAssertionRequest r, HttpContext http,
            ICommandHandler<CompletePasskeyAuthenticationCommand, SignedInUserDto> h,
            ICommandHandler<StartSignInSessionCommand, Guid> start,
            ICommandHandler<EndSignInSessionCommand, bool> end, CancellationToken ct) =>
        {
            var result = await h.Handle(
                new CompletePasskeyAuthenticationCommand(r.Handle, r.ResponseJson), ct);
            if (result.IsFailure) return ApiResults.Problem(result.Error);

            // The same cookie and the same session the password path issues. A second session
            // mechanism would be a second thing to get wrong. Remembered: a passkey is held by the
            // device it is on, and asking that device to sign in again every time the window
            // closes would make the safest credential the least convenient.
            if (await SignInCookies.Issue(http, result.Value, persistent: true, start, end, ct) is { } refused)
                return refused;

            // The client's shape, not the server's: SignedInUserDto carries the security stamp,
            // which is on the list of state that never leaves the server.
            return Results.Ok(result.Value.AsCurrentUser());
        })
            .WithName("CompletePasskeyAuthentication")
            .Produces<CurrentUserDto>(StatusCodes.Status200OK)
            .RequireRateLimiting(RateLimitPolicies.Credentials);

        group.MapGet("/passkeys", (ICurrentUser user,
                IQueryHandler<ListPasskeysQuery, IReadOnlyList<PasskeyDto>> h, CancellationToken ct) =>
            user.Guarded(actor => h.Ask(new ListPasskeysQuery(actor), ct)))
            .WithName("ListPasskeys")
            .Produces<IReadOnlyList<PasskeyDto>>(StatusCodes.Status200OK)
            .RequireAuthorization()
            .WithSummary("Names and dates only - the key material stays where it is.");

        group.MapDelete("/passkeys/{credentialId}", async (string credentialId, ICurrentUser user,
                HttpContext http, ICommandHandler<RemovePasskeyCommand, bool> h, CancellationToken ct) =>
        {
            if (!user.TryActor(out var actor, out var deny)) return deny!;

            var result = await h.Handle(
                new RemovePasskeyCommand(actor, Uri.UnescapeDataString(credentialId)), ct);

            if (result.IsFailure) return ApiResults.Problem(result.Error);

            await SecurityStampValidation.Restamp(http, actor);
            return Results.NoContent();
        })
            .WithName("RemovePasskey")
            .Produces(StatusCodes.Status204NoContent)
            .RequireAuthorization()
            .WithSummary("Rotates the security stamp, so a lost device is actually signed out - "
                         + "and this session, which is doing the removing, is not.");

        // Found the way removal finds it, on the signed-in account only. Unlike removal it leaves
        // the security stamp alone: a name is a note on the list, not a change to what the
        // device can do, so no session ends over it.
        group.MapPut("/passkeys/{credentialId}", (string credentialId, RenamePasskeyRequest r,
                ICurrentUser user, ICommandHandler<RenamePasskeyCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(
                new RenamePasskeyCommand(actor, Uri.UnescapeDataString(credentialId), r.Name), ct)))
            .WithName("RenamePasskey")
            .Produces(StatusCodes.Status204NoContent)
            .RequireAuthorization()
            .WithSummary("Your own passkeys only; another account's credential answers not-found.");

        group.MapPost("/logout", async (HttpContext http, ICurrentUser user,
            ICommandHandler<EndSignInSessionCommand, bool> end, CancellationToken ct) =>
        {
            // The row is closed as well as the cookie dropped: a copy of this cookie taken before
            // signing out would otherwise keep working until it expired. Anonymous is allowed and
            // ends nothing - signing out twice is not an error.
            if (user.UserId is { } actor && SecurityStampValidation.SessionOf(http.User) is { } session)
                await end.Handle(new EndSignInSessionCommand(actor, session), ct);

            await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return Results.NoContent();
        }).WithName("SignOut")
        .Produces(StatusCodes.Status204NoContent);

        // Where the account is signed in, and signing one of them out. The cookie names a session
        // row (SignInSession), so a single browser can be ended without ending the rest.
        group.MapGet("/sessions", (ICurrentUser user, HttpContext http,
                IQueryHandler<ListSignInSessionsQuery, IReadOnlyList<SignInSessionDto>> h, CancellationToken ct) =>
            user.Guarded(actor => h.Ask(
                new ListSignInSessionsQuery(actor, SecurityStampValidation.SessionOf(http.User)), ct)))
            .WithName("ListSignInSessions")
            .Produces<IReadOnlyList<SignInSessionDto>>(StatusCodes.Status200OK)
            .RequireAuthorization()
            .WithSummary("The sessions that could still be used, this one first: device, browser, "
                         + "the city and country the edge named, when it signed in and was last seen. "
                         + "No address and no agent string are kept.");

        group.MapDelete("/sessions/{sessionId:guid}", async (Guid sessionId, ICurrentUser user,
                HttpContext http, ICommandHandler<EndSignInSessionCommand, bool> h, CancellationToken ct) =>
        {
            if (!user.TryActor(out var actor, out var deny)) return deny!;

            var result = await h.Handle(new EndSignInSessionCommand(actor, sessionId), ct);
            if (result.IsFailure) return ApiResults.Problem(result.Error);

            // Ending the session this request rides on is signing out, and the cookie goes now
            // rather than on the next request.
            if (SecurityStampValidation.SessionOf(http.User) == sessionId)
                await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);

            return Results.NoContent();
        })
            .RequireAuthorization()
            .WithName("EndSignInSession")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("Signs one of your own sessions out; the browser holding it is refused on its "
                         + "next request and every other session carries on. Another account's id "
                         + "answers not-found.");

        // "Sign out everywhere" ends them all at once: the stamp turns, every device is refused
        // next time, and this cookie goes now rather than on the next request.
        group.MapPost("/sign-out-everywhere", async (ICurrentUser user, HttpContext http,
                ICommandHandler<SignOutEverywhereCommand, bool> h, CancellationToken ct) =>
        {
            if (!user.TryActor(out var actor, out var deny)) return deny!;

            var result = await h.Handle(new SignOutEverywhereCommand(actor), ct);
            if (result.IsFailure) return ApiResults.Problem(result.Error);

            await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return Results.NoContent();
        })
            .RequireAuthorization()
            .WithName("SignOutEverywhere")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("Ends every session of this account, this one included: the security stamp turns and every cookie carrying the old one is refused.");

        group.MapGet("/me", (ICurrentUser user, HttpContext http) =>
            user.UserId is { } id
                ? Results.Ok(new CurrentUserDto(
                    id,
                    http.User.FindFirstValue(ClaimTypes.Name),
                    http.User.FindFirstValue(ClaimTypes.Email)))
                : ApiResults.Unauthorized())
            .WithName("CurrentUser")
            .Produces<CurrentUserDto>(StatusCodes.Status200OK);

        group.MapPost("/forgot-password", (ForgotPasswordRequest r,
                ICommandHandler<RequestPasswordResetCommand, bool> h, CancellationToken ct) =>
                h.SendNoContent(new RequestPasswordResetCommand(r.Email), ct))
            .WithName("RequestPasswordReset")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("Always answers 204, whether or not the address exists — no enumeration.")
            .RequireRateLimiting(RateLimitPolicies.Credentials);

        group.MapPost("/reset-password", (ResetPasswordRequest r,
                ICommandHandler<CompletePasswordResetCommand, bool> h, CancellationToken ct) =>
                h.SendNoContent(new CompletePasswordResetCommand(r.Email, r.Token, r.NewPassword), ct))
            .WithName("CompletePasswordReset")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("Single use: the token is cleared the moment it succeeds.")
            .RequireRateLimiting(RateLimitPolicies.Credentials);

        // Where the confirmation link lands. Anonymous, like the reset link: it may be opened in a
        // mail client's browser that has never signed in. When it is opened in a browser signed in
        // to the same account, that session follows the stamp a move turns, rather than being
        // signed out by its own confirmation.
        group.MapPost("/confirm-email", async (ConfirmEmailRequest r, ICurrentUser user, HttpContext http,
                ICommandHandler<ConfirmEmailCommand, EmailConfirmedDto> h, CancellationToken ct) =>
        {
            var result = await h.Handle(new ConfirmEmailCommand(r.Token), ct);
            if (result.IsFailure) return ApiResults.Problem(result.Error);

            if (user.UserId is { } signedIn && signedIn == result.Value.UserId)
                await SecurityStampValidation.Restamp(http, signedIn);

            return Results.Ok(new EmailConfirmationReceiptDto(result.Value.Email, result.Value.Moved));
        })
            .WithName("ConfirmEmail")
            .Produces<EmailConfirmationReceiptDto>(StatusCodes.Status200OK)
            .WithSummary("Single use, a day. A move takes effect - other sessions end and the old address "
                         + "is told - and the address is confirmed. Answers the address the account signs in with.")
            .RequireRateLimiting(RateLimitPolicies.Credentials);

        group.MapPost("/password", async (SetPasswordRequest r, ICurrentUser user, HttpContext http,
                ICommandHandler<SetPasswordCommand, bool> h, CancellationToken ct) =>
        {
            if (!user.TryActor(out var actor, out var deny)) return deny!;

            var result = await h.Handle(
                new SetPasswordCommand(actor, r.UserId ?? actor, r.NewPassword, r.CurrentPassword), ct);

            if (result.IsFailure) return ApiResults.Problem(result.Error);

            // Changing your own password ends the other sessions and keeps this one. The stamp
            // rotated, so every cookie carrying the old one is dead - including this request's,
            // until it is re-issued here. Without this the person who changed their password is
            // signed out by their own action, which is the opposite of the point.
            if (r.UserId is null || r.UserId == actor) await SecurityStampValidation.Restamp(http, actor);

            return Results.NoContent();
        })
            .RequireAuthorization()
            .WithName("SetPassword")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("Changing your own password requires the current one; an owner can reset "
                         + "anyone's. Every other session ends; this one continues.")
            .RequireRateLimiting(RateLimitPolicies.Credentials);

        group.MapPost("/two-factor", async (TwoFactorRequest r, ICurrentUser user, HttpContext http,
                ICommandHandler<EnableTwoFactorCommand, RecoveryCodesDto> h, CancellationToken ct) =>
        {
            if (!user.TryActor(out var actor, out var deny)) return deny!;

            var result = await h.Handle(new EnableTwoFactorCommand(actor, r.Secret, r.Code), ct);
            if (result.IsFailure) return ApiResults.Problem(result.Error);

            await SecurityStampValidation.Restamp(http, actor);
            return Results.Ok(result.Value);
        })
            .RequireAuthorization()
            .WithName("EnableTwoFactor")
            .Produces<RecoveryCodesDto>(StatusCodes.Status200OK)
            .WithSummary("The secret is generated by the caller and shown once, as a QR code; the code "
                         + "the authenticator then shows proves it was scanned. Answers ten recovery "
                         + "codes, shown this once. Enrolling ends other sessions and keeps this one.");

        // A body on a DELETE, declared rather than inferred: switching the second factor off has
        // to be confirmed, and the confirmation is a secret that does not belong in a query string.
        group.MapDelete("/two-factor", async ([FromBody] TwoFactorConfirmationRequest? r, ICurrentUser user,
                HttpContext http, ICommandHandler<DisableTwoFactorCommand, bool> h, CancellationToken ct) =>
        {
            if (!user.TryActor(out var actor, out var deny)) return deny!;

            var result = await h.Handle(new DisableTwoFactorCommand(actor, r?.Password, r?.Code), ct);
            if (result.IsFailure) return ApiResults.Problem(result.Error);

            await SecurityStampValidation.Restamp(http, actor);
            return Results.NoContent();
        })
            .RequireAuthorization()
            .WithName("DisableTwoFactor")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("Confirmed by the current password or a code (authenticator or recovery); a "
                         + "wrong one counts as a failed sign-in.")
            .RequireRateLimiting(RateLimitPolicies.Credentials);

        group.MapPost("/two-factor/recovery-codes", (TwoFactorConfirmationRequest r, ICurrentUser user,
                ICommandHandler<RegenerateRecoveryCodesCommand, RecoveryCodesDto> h, CancellationToken ct) =>
            user.Guarded(actor => h.Send(new RegenerateRecoveryCodesCommand(actor, r.Password, r.Code), ct)))
            .RequireAuthorization()
            .WithName("RegenerateRecoveryCodes")
            .Produces<RecoveryCodesDto>(StatusCodes.Status200OK)
            .WithSummary("Ten new codes, shown once; the old set stops working. Confirmed the way "
                         + "switching two-factor off is.")
            .RequireRateLimiting(RateLimitPolicies.Credentials);

        // Anonymous, and one bit: whether the instance has no account yet, so a fresh install can
        // offer first-run setup instead of a sign-in form for an account that cannot exist.
        group.MapGet("/setup", (IQueryHandler<GetSetupStateQuery, SetupStateDto> h, CancellationToken ct) =>
                h.Ask(new GetSetupStateQuery(), ct))
            .WithName("GetSetupState")
            .Produces<SetupStateDto>(StatusCodes.Status200OK)
            .WithSummary("open is true only while no account exists; POST /users is the setup itself.");

        return app;
    }
}
