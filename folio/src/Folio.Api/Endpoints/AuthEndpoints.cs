using System.Security.Claims;
using Folio.Api.Common;
using Folio.Api.Infrastructure;
using Folio.Api.Requests;
using Folio.Application.Abstractions;
using Folio.Application.Auth;
using Folio.Application.Contracts;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.RateLimiting;

namespace Folio.Api.Endpoints;

public static class AuthEndpoints
{
    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/auth").WithTags("Auth").WithFolioProblems(ownerOnly: false);

        group.MapPost("/login", async (SignInRequest r, HttpContext http,
            ICommandHandler<SignInCommand, SignedInUserDto> h, CancellationToken ct) =>
        {
            var result = await h.Handle(new SignInCommand(r.Email, r.Password), ct);
            if (result.IsFailure) return ApiResults.Problem(result.Error);

            var user = result.Value;

            // The cookie carries identity only. Role and status are re-read from the database on
            // every request, so suspending an account takes effect immediately rather than when
            // the cookie happens to expire.
            var identity = new ClaimsIdentity(new[]
            {
                new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
                new Claim(ClaimTypes.Name, user.DisplayName),
                new Claim(ClaimTypes.Email, user.Email)
            }, CookieAuthenticationDefaults.AuthenticationScheme);

            await http.SignInAsync(
                CookieAuthenticationDefaults.AuthenticationScheme,
                new ClaimsPrincipal(identity),
                new AuthenticationProperties { IsPersistent = r.RememberMe });

            return Results.Ok(user);
        })
            .WithName("SignIn")
            .WithSummary("One failure code for every reason, so the form cannot be used to enumerate accounts.")
            .RequireRateLimiting(RateLimitPolicies.Credentials);

        group.MapPost("/logout", async (HttpContext http) =>
        {
            await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return Results.NoContent();
        }).WithName("SignOut");

        group.MapGet("/me", (ICurrentUser user, HttpContext http) =>
            user.UserId is { } id
                ? Results.Ok(new
                {
                    userId = id,
                    displayName = http.User.FindFirstValue(ClaimTypes.Name),
                    email = http.User.FindFirstValue(ClaimTypes.Email)
                })
                : ApiResults.Unauthorized())
            .WithName("CurrentUser");

        group.MapPost("/forgot-password", (ForgotPasswordRequest r,
                ICommandHandler<RequestPasswordResetCommand, bool> h, CancellationToken ct) =>
                h.SendNoContent(new RequestPasswordResetCommand(r.Email), ct))
            .WithName("RequestPasswordReset")
            .WithSummary("Always answers 204, whether or not the address exists — no enumeration.")
            .RequireRateLimiting(RateLimitPolicies.Credentials);

        group.MapPost("/reset-password", (ResetPasswordRequest r,
                ICommandHandler<CompletePasswordResetCommand, bool> h, CancellationToken ct) =>
                h.SendNoContent(new CompletePasswordResetCommand(r.Email, r.Token, r.NewPassword), ct))
            .WithName("CompletePasswordReset")
            .WithSummary("Single use: the token is cleared the moment it succeeds.")
            .RequireRateLimiting(RateLimitPolicies.Credentials);

        group.MapPost("/password", (SetPasswordRequest r, ICurrentUser user,
                ICommandHandler<SetPasswordCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(
                new SetPasswordCommand(actor, r.UserId ?? actor, r.NewPassword, r.CurrentPassword), ct)))
            .RequireAuthorization()
            .WithName("SetPassword")
            .WithSummary("Changing your own password requires the current one; an owner can reset anyone's.")
            .RequireRateLimiting(RateLimitPolicies.Credentials);

        return app;
    }
}
