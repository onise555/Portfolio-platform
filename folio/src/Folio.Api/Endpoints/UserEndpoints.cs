using Folio.Api.Common;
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

        // Only ever your own: a preference is not a permission, so there is no path here for an
        // administrator to set somebody else's time zone.
        group.MapPut("/me/preferences", (UserPreferencesRequest r, ICurrentUser user,
                ICommandHandler<SetUserPreferencesCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new SetUserPreferencesCommand(
                actor, r.TimeZone ?? "UTC", r.Locale, r.AvatarId), ct)))
            .WithName("SetUserPreferences")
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
            .WithSummary("Open only for the first account; owner-only afterwards.");

        group.MapGet("/", (ICurrentUser user,
                IQueryHandler<ListUsersQuery, IReadOnlyList<UserDto>> h, CancellationToken ct) =>
            user.Guarded(actor => h.Ask(new ListUsersQuery(actor), ct)))
            .WithName("ListUsers")
            .WithSummary("Owner-only: user records carry email addresses.");

        group.MapGet("/{userId:guid}", (Guid userId, ICurrentUser user,
                IQueryHandler<GetUserQuery, UserDto> h, CancellationToken ct) =>
            user.Guarded(actor => h.Ask(new GetUserQuery(actor, userId), ct)))
            .WithName("GetUser");

        group.MapPut("/{userId:guid}", (Guid userId, UpdateUserRequest r, ICurrentUser user,
                ICommandHandler<UpdateUserCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new UpdateUserCommand(actor, userId, r.DisplayName, r.Role), ct)))
            .WithName("UpdateUser")
            .WithSummary("Owner-only: this endpoint can grant ownership.");

        group.MapPost("/{userId:guid}/suspend", (Guid userId, SuspendUserRequest r, ICurrentUser user,
                ICommandHandler<SuspendUserCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new SuspendUserCommand(actor, userId, r.Reason), ct)))
            .WithName("SuspendUser")
            .WithSummary("Users are suspended, never deleted: they own published work and audit history.");

        group.MapPost("/{userId:guid}/reactivate", (Guid userId, ICurrentUser user,
                ICommandHandler<ReactivateUserCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new ReactivateUserCommand(actor, userId), ct)))
            .WithName("ReactivateUser");

        group.MapPost("/{userId:guid}/unlock", (Guid userId, ICurrentUser user,
                ICommandHandler<UnlockUserCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new UnlockUserCommand(actor, userId), ct)))
            .WithName("UnlockUser")
            .WithSummary("Lifts a sign-in lock early. The sessions of whoever was locked out are left alone.");

        return app;
    }
}
