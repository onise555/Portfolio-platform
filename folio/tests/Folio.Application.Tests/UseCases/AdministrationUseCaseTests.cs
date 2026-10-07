using Folio.Application.Abstractions;
using Folio.Application.Auth;
using Folio.Application.Outbox;
using Folio.Application.Users;
using Folio.Domain.Common;
using Folio.Domain.Users;
using Folio.TestKit;

namespace Folio.Application.Tests;

/// <summary>
/// Three things an endpoint audit found nothing could do: delete an account, rename a passkey,
/// and send a parked outbox message round again. Each existed in the domain or the dispatcher
/// and was reachable by no use case.
/// </summary>
public static class AdministrationUseCaseTests
{
    public static async Task Run(TestWorld w)
    {
        await DeletingAnAccount(w);
        await RenamingAPasskey(w);
        await RetryingAnOutboxMessage(w);
    }

    private static async Task DeletingAnAccount(TestWorld w)
    {
        Check.Section("Users / deleting an account erases the person and keeps the id");

        var admin = Some.User().WithEmail("delete-admin@example.com").AsRole(UserRole.Administrator).Build();
        var second = Some.User().WithEmail("delete-second@example.com").AsRole(UserRole.Administrator).Build();
        var leaver = Some.User().WithEmail("delete-leaver@example.com").Named("Leaver").Build();
        var keeper = Some.User().WithEmail("delete-keeper@example.com").Build();
        var collaborator = Some.User().WithEmail("delete-collaborator@example.com").AsRole(UserRole.Collaborator).Build();

        foreach (var user in new[] { admin, second, leaver, keeper, collaborator })
            w.Users.Items[user.Id] = user;

        leaver.SetPassword(PasswordHash.FromHashed(w.Hasher.Hash("leaver-password-long")).Value);

        var portfolio = Some.Portfolio().OwnedBy(keeper.Id).At("delete-keeper").Build();
        w.Portfolios.Items[portfolio.Id] = portfolio;

        var delete = new DeleteUserHandler(w.Users, w.Portfolios, w.Uow);

        Check.Fails(await delete.Handle(new DeleteUserCommand(collaborator.Id.Value, leaver.Id.Value), default),
            "user.forbidden", "a collaborator cannot delete anybody");
        Check.Fails(await delete.Handle(new DeleteUserCommand(keeper.Id.Value, leaver.Id.Value), default),
            "user.forbidden", "nor can an owner who is not an administrator");

        // The rule that also keeps the last administrator: the caller is an active administrator,
        // is not the one deleted, and so is always still there afterwards.
        Check.Fails(await delete.Handle(new DeleteUserCommand(admin.Id.Value, admin.Id.Value), default),
            "user.self_delete", "an administrator cannot delete themselves");

        Check.Fails(await delete.Handle(new DeleteUserCommand(admin.Id.Value, Guid.NewGuid()), default),
            "user.not_found", "an id that is nobody's answers not-found");

        var owning = await delete.Handle(new DeleteUserCommand(admin.Id.Value, keeper.Id.Value), default);
        Check.Fails(owning, "user.owns_portfolio",
            "somebody who still owns a portfolio cannot be deleted, or the site is stranded with nobody to run it");
        Check.True(owning.IsFailure && owning.Error.Message.Contains("1 portfolio", StringComparison.Ordinal)
                   && owning.Error.Message.Contains("transfer or delete", StringComparison.Ordinal),
            $"and the refusal says how many, and what to do first ({(owning.IsFailure ? owning.Error.Message : "")})");
        Check.True(keeper.Status == UserStatus.Active, "the account is untouched by the refusal");

        Check.Ok(await delete.Handle(new DeleteUserCommand(admin.Id.Value, leaver.Id.Value), default),
            "an administrator deletes an account that owns nothing");

        var erased = w.Users.Items[leaver.Id];
        Check.True(erased.Status == UserStatus.Deleted && erased.DisplayName == User.ErasedName,
            "the row is still there, erased: the audit trail and the revisions still resolve its id");
        Check.True(!erased.Email.Value.Contains("leaver", StringComparison.Ordinal),
            "and the address is no longer the person's");

        var signIn = new SignInHandler(w.Users, w.Hasher, w.Uow, w.Clock);
        Check.Fails(await signIn.Handle(new SignInCommand("delete-leaver@example.com", "leaver-password-long"), default),
            "auth.invalid_credentials", "the old address and password sign nobody in");

        var users = await new ListUsersHandler(w.Users).Handle(new ListUsersQuery(admin.Id.Value), default);
        Check.True(users.IsSuccess && users.Value.All(u => u.Id != leaver.Id.Value),
            "the user list no longer shows it");
        Check.Fails(await new GetUserHandler(w.Users).Handle(new GetUserQuery(admin.Id.Value, leaver.Id.Value), default),
            "user.not_found", "and reading it by id answers as though it never existed");

        Check.Fails(await delete.Handle(new DeleteUserCommand(admin.Id.Value, leaver.Id.Value), default),
            "user.not_found", "a second delete has nothing left to remove");
        Check.Fails(await new UpdateUserHandler(w.Users, w.Uow).Handle(
                new UpdateUserCommand(admin.Id.Value, leaver.Id.Value, "Back again", "Owner"), default),
            "user.not_found", "and an erased account cannot be renamed back into a person");
        Check.Fails(await new UnlockUserHandler(w.Users, w.Uow).Handle(
                new UnlockUserCommand(admin.Id.Value, leaver.Id.Value), default),
            "user.not_found", "or unlocked");

        // Two administrators, one deletes the other: the one who did it is still there.
        Check.Ok(await delete.Handle(new DeleteUserCommand(admin.Id.Value, second.Id.Value), default),
            "an administrator can delete another administrator");
        Check.True(second.Status == UserStatus.Deleted
                   && admin.Role == UserRole.Administrator && admin.Status == UserStatus.Active,
            "and an active administrator remains - the caller, who could not have deleted themselves");
    }

    private static async Task RenamingAPasskey(TestWorld w)
    {
        Check.Section("Passkeys / renamed by their owner, and nobody else");

        var owner = Some.User().WithEmail("rename-owner@example.com").Build();
        var other = Some.User().WithEmail("rename-other@example.com").Build();
        w.Users.Items[owner.Id] = owner;
        w.Users.Items[other.Id] = other;

        byte[] mine = [10, 20, 30, 40];
        byte[] theirs = [50, 60, 70, 80];
        owner.AddPasskey(Passkey.Create(mine, [1, 1], 0, Guid.NewGuid(), null, w.Clock.UtcNow).Value);
        other.AddPasskey(Passkey.Create(theirs, [2, 2], 0, Guid.NewGuid(), "Their key", w.Clock.UtcNow).Value);

        var stamp = owner.SecurityStamp;
        var rename = new RenamePasskeyHandler(w.Users, w.Uow);

        Check.Ok(await rename.Handle(new RenamePasskeyCommand(
                owner.Id.Value, Convert.ToBase64String(mine), "Work laptop"), default),
            "the owner names the passkey that enrolment called \"Passkey\"");
        Check.True(owner.FindPasskey(mine)!.Name == "Work laptop", "and the list shows the new name");
        Check.True(owner.SecurityStamp == stamp, "without ending a single session");

        Check.Fails(await rename.Handle(new RenamePasskeyCommand(
                owner.Id.Value, Convert.ToBase64String(theirs), "Mine now"), default),
            "passkey.not_found", "another account's passkey is not in this list, so it is not found");
        Check.True(other.FindPasskey(theirs)!.Name == "Their key", "and keeps its name");

        Check.Fails(await rename.Handle(new RenamePasskeyCommand(owner.Id.Value, "not base64 at all", "X"), default),
            "passkey.not_found", "an id that is not even base64 is simply not found");
        Check.Fails(await rename.Handle(new RenamePasskeyCommand(
                owner.Id.Value, Convert.ToBase64String(mine), null), default),
            "passkey.name", "a rename to nothing is refused");
        Check.Fails(await rename.Handle(new RenamePasskeyCommand(
                owner.Id.Value, Convert.ToBase64String(mine), new string('n', Passkey.MaxNameLength + 1)), default),
            "passkey.name", "and so is one longer than the list can show");

        Check.Fails(await rename.Handle(new RenamePasskeyCommand(
                Guid.NewGuid(), Convert.ToBase64String(mine), "Stranger"), default),
            "user.forbidden", "an actor with no account renames nothing");
    }

    private static async Task RetryingAnOutboxMessage(TestWorld w)
    {
        Check.Section("Outbox / a parked message can be sent round again");

        var admin = Some.User().WithEmail("retry-admin@example.com").AsRole(UserRole.Administrator).Build();
        var owner = Some.User().WithEmail("retry-owner@example.com").Build();
        w.Users.Items[admin.Id] = admin;
        w.Users.Items[owner.Id] = owner;

        var outbox = new ScriptedRetry();
        var retry = new RetryOutboxMessageHandler(outbox, w.Users);

        Check.Fails(await retry.Handle(new RetryOutboxMessageCommand(owner.Id.Value, Guid.NewGuid()), default),
            "user.forbidden", "an owner who is not an administrator cannot touch the queue");
        Check.True(outbox.Asked == 0, "and the queue was not even asked");

        foreach (var (outcome, expected, what) in new (OutboxRetryOutcome, string?, string)[]
        {
            (OutboxRetryOutcome.Released, null, "a parked message is released"),
            (OutboxRetryOutcome.MadeDue, null, "a waiting one is made due now"),
            (OutboxRetryOutcome.NotFound, "outbox.not_found", "an unknown id answers not-found"),
            (OutboxRetryOutcome.AlreadyProcessed, "outbox.already_processed",
                "a delivered message is refused, because sending it again would send it twice"),
            (OutboxRetryOutcome.Redacted, "outbox.redacted",
                "and one whose credential was cleared on parking is refused, since nothing is left to send"),
        })
        {
            outbox.Next = outcome;
            var result = await retry.Handle(new RetryOutboxMessageCommand(admin.Id.Value, Guid.NewGuid()), default);

            if (expected is null) Check.Ok(result, what);
            else Check.Fails(result, expected, what);
        }
    }

    private sealed class ScriptedRetry : IOutboxRetry
    {
        public OutboxRetryOutcome Next { get; set; }
        public int Asked { get; private set; }

        public Task<OutboxRetryOutcome> Retry(Guid messageId, CancellationToken ct)
        {
            Asked++;
            return Task.FromResult(Next);
        }
    }
}
