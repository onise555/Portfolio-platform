using Folio.Api.Common;
using Folio.Api.Infrastructure;
using Folio.Api.Requests;
using Folio.Application.Abstractions;
using Folio.Application.Auth;
using Folio.Application.Contracts;
using Folio.Application.Users;

namespace Folio.Api.Endpoints;

public static class UserEndpoints
{
    public static IEndpointRouteBuilder MapUserEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/users").WithTags("Users").WithFolioProblems();

        group.MapGet("/me", (ICurrentUser user,
                IQueryHandler<GetMyAccountQuery, AccountDto> h, CancellationToken ct) =>
            user.Guarded(actor => h.Ask(new GetMyAccountQuery(actor), ct)))
            .WithName("GetMyAccount")
            .Produces<AccountDto>(StatusCodes.Status200OK)
            .WithSummary("Your own account: role, whether two-factor is on, and your preferences.");

        // Your own name, which until now only an administrator could change - through the route
        // meant for other people's accounts. The cookie is re-issued so /auth/me says it too.
        group.MapPut("/me", async (UpdateMyAccountRequest r, ICurrentUser user, HttpContext http,
                ICommandHandler<UpdateMyAccountCommand, bool> h, CancellationToken ct) =>
        {
            if (!user.TryActor(out var actor, out var deny)) return deny!;

            var result = await h.Handle(new UpdateMyAccountCommand(actor, r.DisplayName), ct);
            if (result.IsFailure) return ApiResults.Problem(result.Error);

            await SecurityStampValidation.Restamp(http, actor);
            return Results.NoContent();
        })
            .WithName("UpdateMyAccount")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("Your own display name. The role is not yours to give yourself.");

        group.MapPut("/me/email", (ChangeEmailRequest r, ICurrentUser user,
                ICommandHandler<ChangeMyEmailCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new ChangeMyEmailCommand(actor, r.Email, r.Password), ct)))
            .WithName("ChangeMyEmail")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("Needs the current password. Sends a link to the new address and moves nothing "
                         + "until it is opened (POST /auth/confirm-email); a new request replaces the last.")
            .RequireRateLimiting(RateLimitPolicies.Credentials);

        group.MapPost("/me/email/confirmation", (ICurrentUser user,
                ICommandHandler<ConfirmMyEmailCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new ConfirmMyEmailCommand(actor), ct)))
            .WithName("ConfirmMyEmail")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("Sends a link to the address the account already has, to confirm it reaches you.")
            .RequireRateLimiting(RateLimitPolicies.Credentials);

        group.MapDelete("/me/email/pending", (ICurrentUser user,
                ICommandHandler<CancelEmailChangeCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new CancelEmailChangeCommand(actor), ct)))
            .WithName("CancelEmailChange")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("The account stays at its address; the link already sent stops working.");

        // Only ever your own: a preference is not a permission, so there is no path here for an
        // administrator to set somebody else's time zone.
        group.MapPut("/me/preferences", (UserPreferencesRequest r, ICurrentUser user,
                ICommandHandler<SetUserPreferencesCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new SetUserPreferencesCommand(
                actor, r.TimeZone ?? "UTC", r.Locale, r.AvatarId), ct)))
            .WithName("SetUserPreferences")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("Time zone drives quiet hours; locale is what the owner is written to in.");

        // The only endpoint here that accepts an anonymous caller, and only while no account
        // exists. The handler enforces that; the endpoint simply forwards whoever is calling.
        group.MapPost("/", async (RegisterUserRequest r, ICurrentUser user,
                ICommandHandler<RegisterUserCommand, Guid> h, CancellationToken ct) =>
            ApiResults.Created(
                await h.Handle(new RegisterUserCommand(user.UserId, r.Email, r.DisplayName, r.Role, r.Password), ct),
                id => $"/api/v1/users/{id}"))
            .AllowAnonymous()
            .WithName("RegisterUser")
            .Produces<Guid>(StatusCodes.Status201Created)
            .WithSummary("Open only for the first account; owner-only afterwards.");

        group.MapGet("/", (ICurrentUser user,
                IQueryHandler<ListUsersQuery, IReadOnlyList<UserDto>> h, CancellationToken ct) =>
            user.Guarded(actor => h.Ask(new ListUsersQuery(actor), ct)))
            .WithName("ListUsers")
            .Produces<IReadOnlyList<UserDto>>(StatusCodes.Status200OK)
            .WithSummary("Owner-only: user records carry email addresses.");

        group.MapGet("/{userId:guid}", (Guid userId, ICurrentUser user,
                IQueryHandler<GetUserQuery, UserDto> h, CancellationToken ct) =>
            user.Guarded(actor => h.Ask(new GetUserQuery(actor, userId), ct)))
            .WithName("GetUser")
            .Produces<UserDto>(StatusCodes.Status200OK);

        group.MapPut("/{userId:guid}", (Guid userId, UpdateUserRequest r, ICurrentUser user,
                ICommandHandler<UpdateUserCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new UpdateUserCommand(actor, userId, r.DisplayName, r.Role), ct)))
            .WithName("UpdateUser")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("Owner-only: this endpoint can grant ownership.");

        group.MapPost("/{userId:guid}/suspend", (Guid userId, SuspendUserRequest r, ICurrentUser user,
                ICommandHandler<SuspendUserCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new SuspendUserCommand(actor, userId, r.Reason), ct)))
            .WithName("SuspendUser")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("Revokes access and keeps everything, so it can be undone. Deleting erases the person.");

        group.MapPost("/{userId:guid}/reactivate", (Guid userId, ICurrentUser user,
                ICommandHandler<ReactivateUserCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new ReactivateUserCommand(actor, userId), ct)))
            .WithName("ReactivateUser")
            .Produces(StatusCodes.Status204NoContent);

        group.MapPost("/{userId:guid}/unlock", (Guid userId, ICurrentUser user,
                ICommandHandler<UnlockUserCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new UnlockUserCommand(actor, userId), ct)))
            .WithName("UnlockUser")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("Lifts a sign-in lock early. The sessions of whoever was locked out are left alone.");

        // An erasure, not a row removal: the audit trail, the revision history and the feedback a
        // person moderated all name this id, so the id stays and everything about the person goes.
        group.MapDelete("/{userId:guid}", (Guid userId, ICurrentUser user,
                ICommandHandler<DeleteUserCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new DeleteUserCommand(actor, userId), ct)))
            .WithName("DeleteUser")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("Erases the address, the name and every credential; the id stays for the history. "
                         + "Refused for yourself and for anyone who still owns a portfolio.");

        return app;
    }
}
