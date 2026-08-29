using Folio.Application.Abstractions;

namespace Folio.Api.Common;

public static class EndpointExtensions
{
    /// <summary>
    /// Resolves the acting owner or short-circuits with 401. Written once so no endpoint can
    /// forget it — the failure mode of forgetting is an open admin API.
    /// </summary>
    public static bool TryActor(this ICurrentUser currentUser, out Guid actorId, out IResult? unauthorized)
    {
        if (currentUser.UserId is { } id)
        {
            actorId = id;
            unauthorized = null;
            return true;
        }

        actorId = Guid.Empty;
        unauthorized = ApiResults.Unauthorized();
        return false;
    }

    /// <summary>
    /// Runs an owner-scoped endpoint body, or answers 401 without running it. Returning
    /// Task&lt;IResult&gt; on both paths matters: a conditional that mixes IResult and
    /// Task&lt;IResult&gt; leaves the lambda with no inferable return type, and ASP.NET then
    /// binds it as a RequestDelegate instead of a route handler.
    /// </summary>
    public static Task<IResult> Guarded(this ICurrentUser user, Func<Guid, Task<IResult>> action) =>
        user.UserId is { } id ? action(id) : Task.FromResult(ApiResults.Unauthorized());

    public static async Task<IResult> Send<TCommand, TResult>(
        this ICommandHandler<TCommand, TResult> handler, TCommand command, CancellationToken ct)
        where TCommand : ICommand<TResult> =>
        ApiResults.Ok(await handler.Handle(command, ct));

    public static async Task<IResult> SendNoContent<TCommand>(
        this ICommandHandler<TCommand, bool> handler, TCommand command, CancellationToken ct)
        where TCommand : ICommand<bool> =>
        ApiResults.NoContent(await handler.Handle(command, ct));

    public static async Task<IResult> Ask<TQuery, TResult>(
        this IQueryHandler<TQuery, TResult> handler, TQuery query, CancellationToken ct)
        where TQuery : IQuery<TResult> =>
        ApiResults.Ok(await handler.Handle(query, ct));
}
