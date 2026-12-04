using Folio.Application.Abstractions;
using Folio.Application.Auth;
using Folio.Application.Common;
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
        await TheAccountLooksAfterItself(w);
        await SigningOutEverywhere(w);
        await SigningInWhileSuspended(w);
    }

    private static async Task SigningInWhileSuspended(TestWorld w)
    {
        Check.Section("Users / a suspended account is told so, once its password is right");

        var held = Some.User().WithEmail("suspended-person@example.com").Build();
        w.Users.Items[held.Id] = held;
        held.SetPassword(PasswordHash.FromHashed(w.Hasher.Hash("suspended-password-long")).Value, w.Clock);
        Check.Ok(held.Suspend("a pause the test makes"), "the account is suspended");

        var signIn = new SignInHandler(w.Users, w.Hasher, w.Uow, w.Clock);
        Check.Fails(await signIn.Handle(new SignInCommand("suspended-person@example.com", "not-the-password"), default),
            "auth.invalid_credentials", "a wrong password hears what any wrong password hears - nothing about the account");
        Check.Fails(await signIn.Handle(new SignInCommand("suspended-person@example.com", "suspended-password-long"), default),
            "user.suspended", "the right one hears that the account is suspended, not that the password is wrong");
        Check.True(held.LastSignInAt is null, "and nothing signed in");
    }

    private static async Task SigningOutEverywhere(TestWorld w)
    {
        Check.Section("Users / signing out everywhere turns the security stamp");

        var user = Some.User().WithEmail("everywhere@example.com").Build();
        w.Users.Items[user.Id] = user;
        var before = user.SecurityStamp;

        var handler = new SignOutEverywhereHandler(w.Users, w.Uow);
        Check.Ok(await handler.Handle(new SignOutEverywhereCommand(user.Id.Value), default),
            "the owner signs out everywhere");
        Check.True(user.SecurityStamp != before,
            "and every cookie carrying the old stamp is refused on its next request");
        Check.Fails(await handler.Handle(new SignOutEverywhereCommand(Guid.NewGuid()), default),
            "user.forbidden", "an actor that is not an account has no sessions to end");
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

        leaver.SetPassword(PasswordHash.FromHashed(w.Hasher.Hash("leaver-password-long")).Value, w.Clock);

        var portfolio = Some.Portfolio().OwnedBy(keeper.Id).At("delete-keeper").Build();
        w.Portfolios.Items[portfolio.Id] = portfolio;

        var delete = new DeleteUserHandler(w.Users, w.Portfolios, w.Sessions, w.Uow);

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
        Check.True(owning.IsFailure && owning.Error.Message.Contains("still owns a portfolio", StringComparison.Ordinal)
                   && owning.Error.Message.Contains("only its owner can delete it", StringComparison.Ordinal),
            $"and the refusal says what is in the way, and what to do first ({(owning.IsFailure ? owning.Error.Message : "")})");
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
        Check.Fails(await new SignOutEverywhereHandler(w.Users, w.Uow).Handle(new SignOutEverywhereCommand(leaver.Id.Value), default),
            "auth.account_gone", "and a session it left open is told the account is gone, not that it is suspended");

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

    private static async Task TheAccountLooksAfterItself(TestWorld w)
    {
        Check.Section("Account / first-run setup, your own name and address");

        var empty = new FakeUserRepository();
        var closed = await new GetSetupStateHandler(empty).Handle(new GetSetupStateQuery(), default);
        Check.True(closed.IsSuccess && closed.Value.Open, "setup is open while no account exists");
        Check.True(!(await new GetSetupStateHandler(w.Users).Handle(new GetSetupStateQuery(), default)).Value.Open,
            "and closed once one does");

        var me = Some.User().WithEmail("self@example.com").Named("Self").Build();
        me.SetPassword(PasswordHash.FromHashed(w.Hasher.Hash("self-password-long")).Value, w.Clock);
        w.Users.Items[me.Id] = me;

        var rename = new UpdateMyAccountHandler(w.Users, w.Uow);
        Check.Ok(await rename.Handle(new UpdateMyAccountCommand(me.Id.Value, "  Self, renamed "), default),
            "an account renames itself");
        Check.True(me.DisplayName == "Self, renamed", "trimmed");
        Check.Fails(await rename.Handle(new UpdateMyAccountCommand(me.Id.Value, " "), default),
            "user.name", "but not to nothing");

        var move = new ChangeMyEmailHandler(w.Users, w.Hasher, w.Uow, w.Clock);
        Check.Fails(await move.Handle(new ChangeMyEmailCommand(me.Id.Value, "elsewhere@example.com", "wrong-password"), default),
            "auth.current_password_required", "moving the address needs the current password");
        Check.True(me.FailedAttempts == 1, "and a wrong one is counted like a failed sign-in");
        Check.Fails(await move.Handle(new ChangeMyEmailCommand(me.Id.Value, "not an address", "self-password-long"), default),
            "email.invalid", "an address that is not one is refused");
        Check.Fails(await move.Handle(new ChangeMyEmailCommand(me.Id.Value, "delete-admin@example.com", "self-password-long"), default),
            "user.email_taken", "and so is somebody else's");
        Check.Ok(await move.Handle(new ChangeMyEmailCommand(me.Id.Value, "Elsewhere@Example.com", "self-password-long"), default),
            "with the password, a link goes to the new address");
        Check.True(me.PendingEmail?.Value == "elsewhere@example.com", "lower-cased like every address here");
        Check.Ok(await new ConfirmEmailHandler(w.Users, w.Uow, w.Clock).Handle(
                new ConfirmEmailCommand(me.DomainEvents.OfType<EmailConfirmationRequested>().Last().Token), default),
            "and opening it moves the account");
        Check.True(me.Email.Value == "elsewhere@example.com", "to the address the link was sent to");

        Check.Section("Account / the last administrator stays one");

        var only = new TestWorld();
        var admin = Some.User().WithEmail("only-admin@example.com").AsRole(UserRole.Administrator).Build();
        var helper = Some.User().WithEmail("helper@example.com").Build();
        only.Users.Items[admin.Id] = admin;
        only.Users.Items[helper.Id] = helper;

        var update = new UpdateUserHandler(only.Users, only.Uow);
        Check.Fails(await update.Handle(new UpdateUserCommand(admin.Id.Value, admin.Id.Value, "Admin", "Owner"), default),
            "user.last_administrator", "the only administrator cannot demote themselves");
        Check.True(admin.Role == UserRole.Administrator, "and is still one");
        Check.Ok(await update.Handle(new UpdateUserCommand(admin.Id.Value, admin.Id.Value, "Admin, renamed", "Administrator"), default),
            "while renaming themselves, keeping the role, is fine");

        Check.Ok(await update.Handle(new UpdateUserCommand(admin.Id.Value, helper.Id.Value, "Helper", "Administrator"), default),
            "once another account is made an administrator");
        Check.Ok(await update.Handle(new UpdateUserCommand(admin.Id.Value, admin.Id.Value, "Admin", "Owner"), default),
            "the first may step down");

        // The second is now the last. Suspension and deletion are refused for yourself anyway, so
        // the rule shows here only in the order it runs: the self-refusal speaks first.
        Check.Fails(await new SuspendUserHandler(only.Users, only.Uow).Handle(
                new SuspendUserCommand(helper.Id.Value, helper.Id.Value, null), default),
            "user.self_suspend", "the last administrator suspending themselves hears the self rule first");
        Check.True(await UserAccess.IsLastActiveAdministrator(only.Users, helper, default),
            "and the rule itself knows who is last");
        Check.True(!await UserAccess.IsLastActiveAdministrator(only.Users, admin, default),
            "and that an owner is never the last administrator");

        Check.Section("Two-factor / recovery codes, and confirming before switching it off");

        const string secret = "GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ";
        Totp.TryDecodeBase32(secret, out var key);
        string Now() => Totp.Generate(key, w.Clock.UtcNow.ToUnixTimeSeconds() / 30);

        var guarded = Some.User().WithEmail("tf-owner@example.com").Build();
        guarded.SetPassword(PasswordHash.FromHashed(w.Hasher.Hash("tf-password-long")).Value, w.Clock);
        w.Users.Items[guarded.Id] = guarded;

        var enabled = await new EnableTwoFactorHandler(w.Users, w.Uow, w.Clock).Handle(
            new EnableTwoFactorCommand(guarded.Id.Value, secret, Now()), default);
        Check.True(enabled.IsSuccess && enabled.Value.Codes.Count == 10 && guarded.RecoveryCodesLeft == 10,
            "enrolling answers ten recovery codes, and the account keeps their digests");

        var signIn = new SignInHandler(w.Users, w.Hasher, w.Uow, w.Clock);
        Check.Ok(await signIn.Handle(new SignInCommand("tf-owner@example.com", "tf-password-long", enabled.Value.Codes[0]), default),
            "a recovery code signs in where the authenticator's code would");
        Check.Fails(await signIn.Handle(new SignInCommand("tf-owner@example.com", "tf-password-long", enabled.Value.Codes[0]), default),
            "auth.two_factor_invalid", "once");

        var disable = new DisableTwoFactorHandler(w.Users, w.Hasher, w.Uow, w.Clock);
        Check.Fails(await disable.Handle(new DisableTwoFactorCommand(guarded.Id.Value), default),
            "auth.confirmation_required", "switching it off needs more than the session");
        var failedBefore = guarded.FailedAttempts;
        Check.Fails(await disable.Handle(new DisableTwoFactorCommand(guarded.Id.Value, "wrong-password", "000000"), default),
            "auth.confirmation_required", "and a wrong password and code are both refused");
        Check.True(guarded.FailedAttempts == failedBefore + 1, "counted as a failed sign-in");

        var regenerate = new RegenerateRecoveryCodesHandler(w.Users, w.Hasher, w.Uow, w.Clock);
        Check.Fails(await regenerate.Handle(new RegenerateRecoveryCodesCommand(guarded.Id.Value), default),
            "auth.confirmation_required", "a new set needs the same confirmation");
        var regenerated = await regenerate.Handle(new RegenerateRecoveryCodesCommand(guarded.Id.Value, Code: Now()), default);
        Check.True(regenerated.IsSuccess && !regenerated.Value.Codes.Intersect(enabled.Value.Codes).Any(),
            "and with the authenticator's code, ten new ones replace the old");

        Check.Ok(await disable.Handle(new DisableTwoFactorCommand(guarded.Id.Value, "tf-password-long"), default),
            "the password confirms switching it off");
        Check.True(!guarded.TwoFactorEnabled && guarded.RecoveryCodesLeft == 0, "and the codes go with it");
        Check.Fails(await disable.Handle(new DisableTwoFactorCommand(guarded.Id.Value, "tf-password-long"), default),
            "user.totp_absent", "switching off what is off says so");
        Check.Fails(await regenerate.Handle(new RegenerateRecoveryCodesCommand(guarded.Id.Value, "tf-password-long"), default),
            "user.totp_absent", "and there is nothing to recover without it");

        Check.Section("Outbox / an administrator sees state, not secrets");

        Check.True(PayloadMask.Apply("{\"Token\":\"abc\",\"inner\":{\"apiSecret\":\"x\",\"Password\":\"p\"},"
                                     + "\"list\":[{\"code\":\"123\"}],\"countryCode\":\"GE\",\"Email\":\"a@b.c\"}")
                   == "{\"Token\":\"•••\",\"inner\":{\"apiSecret\":\"•••\",\"Password\":\"•••\"},"
                      + "\"list\":[{\"code\":\"•••\"}],\"countryCode\":\"GE\",\"Email\":\"a@b.c\"}",
            "tokens, secrets, passwords and codes are masked at any depth, and a country code is not");
        Check.True(PayloadMask.Apply("{\"slug\":\"a-page\"}") == "{\"slug\":\"a-page\"}",
            "a payload with nothing to hide comes back untouched");
        Check.True(PayloadMask.Apply("not json") == "not json" && PayloadMask.Apply(string.Empty) == string.Empty,
            "and one that is not JSON is shown as it is");

        var reader = new ListedOutbox();
        var listed = await new ListOutboxHandler(reader, w.Users).Handle(
            new ListOutboxQuery(admin.Id.Value, "all", null, null), default);
        Check.Fails(listed, "user.forbidden", "the list is an administrator's, and this one is in another world");

        var worldAdmin = Some.User().WithEmail("mask-admin@example.com").AsRole(UserRole.Administrator).Build();
        w.Users.Items[worldAdmin.Id] = worldAdmin;
        var masked = await new ListOutboxHandler(reader, w.Users).Handle(
            new ListOutboxQuery(worldAdmin.Id.Value, "parked", null, null), default);
        Check.True(masked.IsSuccess && masked.Value.Items.Single().Payload.Contains("•••", StringComparison.Ordinal)
                   && !masked.Value.Items.Single().Payload.Contains("plaintext", StringComparison.Ordinal)
                   && masked.Value.Items.Single().ParkedAt is not null,
            "the list masks the token and says when the message parked");
    }

    private sealed class ListedOutbox : IOutboxReader
    {
        public Task<Folio.Application.Common.Page<Folio.Application.Contracts.OutboxMessageDto>> List(
            OutboxView view, Folio.Application.Common.PageRequest page, CancellationToken ct) =>
            Task.FromResult(new Folio.Application.Common.Page<Folio.Application.Contracts.OutboxMessageDto>(
                new[]
                {
                    new Folio.Application.Contracts.OutboxMessageDto(1, Guid.NewGuid(), "PasswordResetRequested",
                        "{\"Token\":\"plaintext-token\"}", DateTimeOffset.UnixEpoch, null, 5, "smtp down",
                        ParkedAt: DateTimeOffset.UnixEpoch),
                },
                1, page.Number, page.Size));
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
