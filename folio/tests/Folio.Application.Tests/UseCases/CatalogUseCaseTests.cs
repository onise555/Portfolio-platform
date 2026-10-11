using Folio.Application.Abstractions;
using Folio.Application.Auth;
using Folio.Application.Media;
using Folio.Application.Taxonomy;
using Folio.Application.Users;
using Folio.Domain.Common;
using Folio.Domain.Media;
using Folio.Domain.Users;
using Folio.TestKit;
using Microsoft.Extensions.Logging.Abstractions;

namespace Folio.Application.Tests;

/// <summary>Reference data and account management: taxonomy, media, users.</summary>
public static class CatalogUseCaseTests
{
    public static async Task Run(TestWorld w, Guid owner)
    {
        Check.Section("Taxonomy");

        var createTech = new CreateTechnologyHandler(w.Technologies, w.Users, w.Uow);

        // Shared vocabulary: one instance, one list, and only an administrator may edit it.
        Check.Fails(await createTech.Handle(
                new CreateTechnologyCommand(Guid.NewGuid(), "Rust", "rust", "Language"), default),
            "user.forbidden", "a stranger cannot add to the shared taxonomy");
        var angular = await createTech.Handle(new CreateTechnologyCommand(owner, "Angular", "angular", "Framework"), default);
        Check.Ok(angular, "technology created");
        Check.Fails(await createTech.Handle(new CreateTechnologyCommand(owner, "Angular", "angular", "Framework"), default),
            "taxonomy.name_taken", "duplicate technology name rejected");
        Check.Fails(await createTech.Handle(new CreateTechnologyCommand(owner, "Rust", "rust", "Sorcery"), default),
            "taxonomy.category", "unknown category rejected");

        var updateTech = new UpdateTechnologyHandler(w.Technologies, w.Users, w.Uow);
        Check.Ok(await updateTech.Handle(new UpdateTechnologyCommand(owner, angular.Value, "Angular 19", "angular-19", "Framework"), default),
            "technology renamed");
        Check.Fails(await updateTech.Handle(new UpdateTechnologyCommand(owner, Guid.NewGuid(), "X", "x-framework", "Framework"), default),
            "technology.not_found", "renaming a missing technology rejected");

        var listTech = new ListTechnologiesHandler(w.Technologies, w.Media);
        var techs = await listTech.Handle(new ListTechnologiesQuery(), default);
        Check.True(techs.Value.Any(t => t.Name == "Angular 19"), "the rename is visible to every reader at once");

        var createTool = new CreateToolHandler(w.Tools, w.Users, w.Uow);
        var kling = await createTool.Handle(new CreateToolCommand(owner, "Kling AI", "kling-ai", "AiVideo"), default);
        Check.Ok(kling, "tool created");
        Check.Ok(await new UpdateToolHandler(w.Tools, w.Users, w.Uow)
            .Handle(new UpdateToolCommand(owner, kling.Value, "Kling AI 2", "kling-ai-2", "AiVideo"), default), "tool renamed");

        var createTag = new CreateTagHandler(w.Tags, w.Users, w.Uow);
        var tag = await createTag.Handle(new CreateTagCommand(owner, "Performance", null), default);
        Check.Ok(tag, "tag created with a slug derived from the name");
        Check.Fails(await createTag.Handle(new CreateTagCommand(owner, "performance", null), default),
            "taxonomy.name_taken", "tag slug collision rejected");
        Check.Fails(await createTag.Handle(new CreateTagCommand(owner, "", null), default),
            "tag.name", "blank tag name rejected");

        var tags = await new ListTagsHandler(w.Tags).Handle(new ListTagsQuery(), default);
        Check.True(tags.Value.Count == 1 && tags.Value[0].Slug == "performance", "tag slug normalized");
        // Deleting shared data that something still points at would leave a blank chip on the
        // page, with nothing to trace it back to.
        w.Guard.Usages[(ReferencedResource.Tag, tag.Value)] = 2;
        Check.Fails(await new DeleteTagHandler(w.Tags, w.Users, w.Guard, w.Uow).Handle(new DeleteTagCommand(owner, tag.Value), default),
            "tag.in_use", "a tag still used by work items cannot be deleted");

        w.Guard.Usages[(ReferencedResource.Tag, tag.Value)] = 0;
        Check.Ok(await new DeleteTagHandler(w.Tags, w.Users, w.Guard, w.Uow).Handle(new DeleteTagCommand(owner, tag.Value), default),
            "once detached, it deletes");

        w.Guard.Usages[(ReferencedResource.Technology, angular.Value)] = 1;
        Check.Fails(await new DeleteTechnologyHandler(w.Technologies, w.Users, w.Guard, w.Uow)
                .Handle(new DeleteTechnologyCommand(owner, angular.Value), default),
            "technology.in_use", "a technology referenced by a skill cannot be deleted");

        w.Guard.Usages[(ReferencedResource.Tool, kling.Value)] = 3;
        Check.Fails(await new DeleteToolHandler(w.Tools, w.Users, w.Guard, w.Uow)
                .Handle(new DeleteToolCommand(owner, kling.Value), default),
            "tool.in_use", "and neither can a tool a production still lists");

        Check.Section("Media assets");

        var createMedia = new CreateMediaAssetHandler(w.Media, w.Users, w.Uow);
        Check.Fails(await createMedia.Handle(
                new CreateMediaAssetCommand(owner, "Image", "covers/x.png", null, null, null), default),
            "media.alt_required", "image without alt text rejected at the use case too");
        Check.Fails(await createMedia.Handle(
                new CreateMediaAssetCommand(owner, "Hologram", "x.bin", null, null, null), default),
            "media.kind", "unknown media kind rejected");

        var cover = await createMedia.Handle(
            new CreateMediaAssetCommand(owner, "Image", "covers/subtitle.png", "Subtitle Translator cover", 1200, 630), default);
        Check.Ok(cover, "image with alt text and dimensions accepted");

        var get = new GetMediaAssetHandler(w.Media, w.Guard);
        var fetched = await get.Handle(new GetMediaAssetQuery(owner, cover.Value), default);
        Check.True(fetched.Value.AltText == "Subtitle Translator cover" && fetched.Value.Width == 1200,
            "media asset round-trips through the projection");
        Check.Fails(await get.Handle(new GetMediaAssetQuery(owner, Guid.NewGuid()), default),
            "media.not_found", "missing media answers not_found");

        // The hole this query used to have: it took no actor, so any signed-in account could read
        // any asset it could name - alt text, dimensions, licence, and the storage key the file is
        // served from. Not-found rather than forbidden, because whether an id exists is not a
        // stranger's business either.
        Check.Fails(await get.Handle(new GetMediaAssetQuery(Guid.NewGuid(), cover.Value), default),
            "media.not_found", "and somebody else's media is not readable by a signed-in stranger");

        var update = new UpdateMediaAssetHandler(w.Media, w.Uow);
        Check.Fails(await update.Handle(new UpdateMediaAssetCommand(owner, cover.Value, "  ", 1200, 630), default),
            "media.alt_required", "an image cannot lose its alt text through the API");
        Check.Fails(await update.Handle(new UpdateMediaAssetCommand(owner, cover.Value, "Cover", 800, null), default),
            "media.dimensions", "one-sided dimensions rejected");

        await createMedia.Handle(new CreateMediaAssetCommand(owner, "Video", "reels/ep4.mp4", null, null, null, DurationMs: 240_000), default);
        var list = new ListMediaAssetsHandler(w.Media, w.Users, w.Guard);
        var images = await list.Handle(new ListMediaAssetsQuery(owner, "Image", null, null), default);
        Check.True(images.Value.TotalCount == 1, "kind filter applied to the media library");
        var all = await list.Handle(new ListMediaAssetsQuery(owner, null, null, null), default);
        Check.True(all.Value.TotalCount == 2, "unfiltered list returns every asset");

        // The bytes this asset is actually served from, plus the derived sizes the variant worker
        // writes beside it. Put into storage by hand because the fixture creates the row directly
        // rather than through an upload.
        var stored = await w.Media.GetById(new MediaId(cover.Value), default);
        w.Storage.Files[stored!.StorageKey] = new byte[] { 1 };
        var derived = new[] { "test/cover-400.webp", "test/cover-800.webp" };
        foreach (var key in derived) w.Storage.Files[key] = new byte[] { 2 };
        stored.ReplaceVariants(derived
            .Select((key, i) => MediaVariant.Create(MediaVariantFormat.WebP, 400 * (i + 1), key, 900).Value)
            .ToList());

        DeleteMediaAssetHandler Deleter() => new(
            w.Media, w.Guard, w.Storage, w.Uow, NullLogger<DeleteMediaAssetHandler>.Instance);

        w.Guard.Usages[(ReferencedResource.Media, cover.Value)] = 1;
        Check.Fails(await Deleter().Handle(new DeleteMediaAssetCommand(owner, cover.Value), default),
            "media.in_use", "a cover image in use cannot be deleted out from under a work item");

        Check.True(w.Storage.Files.ContainsKey(stored.StorageKey),
            "and a refused delete leaves the file exactly where it was");

        w.Guard.Usages[(ReferencedResource.Media, cover.Value)] = 0;
        Check.Ok(await Deleter().Handle(new DeleteMediaAssetCommand(owner, cover.Value), default),
            "media asset deleted once unused");

        // Only the row used to go. /media/{**storageKey} answers straight from storage without
        // reading the database and sets a year of immutable caching, so a deleted asset stayed
        // downloadable forever by anyone who had once seen the URL - which is what "delete" is
        // supposed to prevent.
        Check.True(!w.Storage.Files.ContainsKey(stored.StorageKey),
            "and the bytes go with it, not just the row");

        Check.True(derived.All(key => !w.Storage.Files.ContainsKey(key)),
            $"including every derived variant ({w.Storage.Files.Count} file(s) left)");

        Check.Section("Users");

        var register = new RegisterUserHandler(w.Users, w.Hasher, w.Uow, w.Clock);
        var collaborator = await register.Handle(
            new RegisterUserCommand(owner, "mate@example.com", "Mate", "Collaborator", "correct-horse-battery"), default);
        Check.Ok(collaborator, "an owner can add a collaborator");

        var stranger = Guid.NewGuid();
        var update2 = new UpdateUserHandler(w.Users, w.Uow);

        // The escalation path: without an owner check, anyone could hand themselves the site.
        Check.Fails(await update2.Handle(
                new UpdateUserCommand(stranger, collaborator.Value, "Mate", "Owner"), default),
            "user.forbidden", "a stranger cannot grant ownership");
        Check.Fails(await update2.Handle(
                new UpdateUserCommand(collaborator.Value, collaborator.Value, "Mate", "Owner"), default),
            "user.forbidden", "a collaborator cannot promote themselves");

        Check.Ok(await update2.Handle(
                new UpdateUserCommand(owner, collaborator.Value, "Mate G.", "Collaborator"), default),
            "an owner can edit an account");
        Check.Fails(await update2.Handle(new UpdateUserCommand(owner, collaborator.Value, "  ", "Owner"), default),
            "user.name", "blank display name rejected");
        Check.Fails(await update2.Handle(new UpdateUserCommand(owner, Guid.NewGuid(), "X", "Owner"), default),
            "user.not_found", "updating a missing user rejected");

        var suspend = new SuspendUserHandler(w.Users, w.Uow);
        Check.Fails(await suspend.Handle(new SuspendUserCommand(stranger, owner, "locked out"), default),
            "user.forbidden", "a stranger cannot lock the owner out of the site");
        Check.Fails(await suspend.Handle(new SuspendUserCommand(owner, owner, null), default),
            "user.self_suspend", "an owner cannot suspend themselves");
        Check.Ok(await suspend.Handle(new SuspendUserCommand(owner, collaborator.Value, "abuse report"), default),
            "owner suspended the collaborator");
        Check.Fails(await suspend.Handle(new SuspendUserCommand(owner, collaborator.Value, null), default),
            "user.not_active", "double suspension rejected");

        var reactivate = new ReactivateUserHandler(w.Users, w.Uow);
        Check.Ok(await reactivate.Handle(new ReactivateUserCommand(owner, collaborator.Value), default),
            "user reactivated");

        var read = new GetUserHandler(w.Users);
        Check.Fails(await read.Handle(new GetUserQuery(stranger, collaborator.Value), default),
            "user.forbidden", "a stranger cannot read an account, because it carries an email address");
        var single = await read.Handle(new GetUserQuery(owner, collaborator.Value), default);
        Check.True(single.Value.DisplayName == "Mate G." && single.Value.Status == "Active",
            "user projection reflects the updates");

        var listUsers = new ListUsersHandler(w.Users);
        Check.Fails(await listUsers.Handle(new ListUsersQuery(stranger), default),
            "user.forbidden", "a stranger cannot enumerate accounts");
        var users = await listUsers.Handle(new ListUsersQuery(owner), default);
        Check.True(users.Value.Count >= 2, "an owner sees every account");

        Check.Section("Credentials");

        var signIn = new SignInHandler(w.Users, w.Hasher, w.Uow, w.Clock);

        Check.Ok(await signIn.Handle(new SignInCommand("mate@example.com", "correct-horse-battery"), default),
            "correct credentials sign in");

        // One code for every failure: a different message per case would let the login form be
        // used to discover which email addresses exist.
        Check.Fails(await signIn.Handle(new SignInCommand("mate@example.com", "wrong"), default),
            "auth.invalid_credentials", "a wrong password fails");
        Check.Fails(await signIn.Handle(new SignInCommand("nobody@example.com", "correct-horse-battery"), default),
            "auth.invalid_credentials", "an unknown account fails with the identical code");
        Check.Fails(await signIn.Handle(new SignInCommand("not-an-email", "correct-horse-battery"), default),
            "auth.invalid_credentials", "even a malformed email gives nothing away");

        var setPassword = new SetPasswordHandler(w.Users, w.Hasher, w.Uow, w.Clock);
        Check.Fails(await setPassword.Handle(new SetPasswordCommand(owner, collaborator.Value, "short"), default),
            "user.password_weak", "a short password is refused");
        Check.Fails(await setPassword.Handle(
                new SetPasswordCommand(Guid.NewGuid(), collaborator.Value, "another-long-password"), default),
            "user.forbidden", "a stranger cannot change someone else's password");
        // A stolen session must not be enough to take the account over permanently.
        Check.Fails(await setPassword.Handle(
                new SetPasswordCommand(collaborator.Value, collaborator.Value, "another-long-password"), default),
            "auth.current_password_required", "changing your own password requires the current one");
        Check.Fails(await setPassword.Handle(
                new SetPasswordCommand(collaborator.Value, collaborator.Value, "another-long-password", "wrong-one"), default),
            "auth.current_password_required", "and the current one must actually be correct");
        Check.Ok(await setPassword.Handle(
                new SetPasswordCommand(collaborator.Value, collaborator.Value, "another-long-password", "correct-horse-battery"), default),
            "with the current password, the change goes through");
        Check.Ok(await setPassword.Handle(
                new SetPasswordCommand(owner, collaborator.Value, "owner-reset-password"), default),
            "an owner resets a forgotten password without knowing it");
        Check.Ok(await setPassword.Handle(
                new SetPasswordCommand(collaborator.Value, collaborator.Value, "another-long-password", "owner-reset-password"), default),
            "and the collaborator can set it back");
        Check.Ok(await signIn.Handle(new SignInCommand("mate@example.com", "another-long-password"), default),
            "the new password works");

        // Suspension has to revoke access, not merely mark a flag.
        await new SuspendUserHandler(w.Users, w.Uow)
            .Handle(new SuspendUserCommand(owner, collaborator.Value, "locked"), default);
        Check.Fails(await signIn.Handle(new SignInCommand("mate@example.com", "another-long-password"), default),
            "user.suspended", "a suspended account cannot sign in, and with the right password is told why");
        await new ReactivateUserHandler(w.Users, w.Uow)
            .Handle(new ReactivateUserCommand(owner, collaborator.Value), default);

        Check.Section("Password reset");

        var request = new RequestPasswordResetHandler(w.Users, w.Uow, w.Clock);
        var complete = new CompletePasswordResetHandler(w.Users, w.Hasher, w.Uow, w.Clock);

        // Silence is the point: a different answer for a missing address would enumerate accounts.
        Check.Ok(await request.Handle(new RequestPasswordResetCommand("nobody@example.com"), default),
            "a reset for an unknown address still answers success");

        Check.Ok(await request.Handle(new RequestPasswordResetCommand("mate@example.com"), default),
            "a reset is requested");

        var account = await w.Users.GetByEmail("mate@example.com", default);
        var issued = account!.DomainEvents.OfType<PasswordResetRequested>().Last();

        Check.Fails(await complete.Handle(
                new CompletePasswordResetCommand("mate@example.com", "not-the-token", "brand-new-password"), default),
            "auth.reset_invalid", "a wrong token is refused");
        Check.Fails(await complete.Handle(
                new CompletePasswordResetCommand("mate@example.com", issued.Token, "short"), default),
            "user.password_weak", "a weak new password is refused before the token is spent");

        Check.Ok(await complete.Handle(
                new CompletePasswordResetCommand("mate@example.com", issued.Token, "brand-new-password"), default),
            "the reset completes");
        Check.Ok(await signIn.Handle(new SignInCommand("mate@example.com", "brand-new-password"), default),
            "the new password works");

        // Replay is the classic failure of a reset flow; the token is cleared on success.
        Check.Fails(await complete.Handle(
                new CompletePasswordResetCommand("mate@example.com", issued.Token, "yet-another-password"), default),
            "auth.reset_not_requested", "the same token cannot be used twice");

        await request.Handle(new RequestPasswordResetCommand("mate@example.com"), default);
        w.Clock.Advance(TimeSpan.FromHours(2));
        var stale = account.DomainEvents.OfType<PasswordResetRequested>().Last();
        Check.Fails(await complete.Handle(
                new CompletePasswordResetCommand("mate@example.com", stale.Token, "expired-attempt-password"), default),
            "auth.reset_expired", "an hour-old link no longer works");

        Check.Section("Media upload");

        Check.Section("Disciplines");

        var createDiscipline = new CreateDisciplineHandler(w.Disciplines, w.Users, w.Uow);

        Check.Fails(await createDiscipline.Handle(
                new CreateDisciplineCommand(Guid.NewGuid(), "Storyboard", "storyboard", 0), default),
            "user.forbidden", "a stranger cannot add to the shared vocabulary");

        var storyboard = await createDiscipline.Handle(
            new CreateDisciplineCommand(owner, "Storyboard", "storyboard", 0), default);
        Check.Ok(storyboard, "discipline created");

        Check.Fails(await createDiscipline.Handle(
                new CreateDisciplineCommand(owner, "Storyboard", "storyboarding", 1), default),
            "taxonomy.name_taken", "a duplicate name is refused");

        // The slug is what a filter and a URL address, so two disciplines sharing one would make
        // a route ambiguous. Refused by name and by slug independently.
        Check.Fails(await createDiscipline.Handle(
                new CreateDisciplineCommand(owner, "Story Boarding", "storyboard", 1), default),
            "taxonomy.slug_taken", "a duplicate slug is refused even under a different name");

        // Slug normalises rather than rejects, here as everywhere: "Concept Art" becomes
        // "concept-art" instead of failing. What it refuses is input with nothing left after
        // normalisation, which is the case a caller cannot recover from by guessing.
        var normalised = await createDiscipline.Handle(
            new CreateDisciplineCommand(owner, "Concept Art", "Concept Art", 5), default);
        Check.Ok(normalised, "a slug with spaces and capitals is normalised, not refused");

        Check.Fails(await createDiscipline.Handle(
                new CreateDisciplineCommand(owner, "Bad", "!!", 0), default),
            "slug.too_short", "a slug with nothing left after normalisation is refused");

        var updateDiscipline = new UpdateDisciplineHandler(w.Disciplines, w.Users, w.Uow);
        Check.Ok(await updateDiscipline.Handle(
                new UpdateDisciplineCommand(owner, storyboard.Value, "Storyboarding", "storyboard", 2), default),
            "renaming without changing the slug does not collide with itself");
        Check.Fails(await updateDiscipline.Handle(
                new UpdateDisciplineCommand(owner, Guid.NewGuid(), "X", "x", 0), default),
            "discipline.not_found", "updating a discipline that is not there is refused");

        var listDisciplines = new ListDisciplinesHandler(w.Disciplines);
        await createDiscipline.Handle(new CreateDisciplineCommand(owner, "Shader Work", "shader-work", 1), default);
        var ordered = await listDisciplines.Handle(new ListDisciplinesQuery(), default);
        Check.True(
            ordered.Value.Select(d => d.Name).SequenceEqual(new[] { "Shader Work", "Storyboarding", "Concept Art" }),
            $"the list follows the taxonomy's own order, not insertion order "
            + $"(got {string.Join(", ", ordered.Value.Select(d => $"{d.Name}:{d.Order}"))})");

        var deleteDiscipline = new DeleteDisciplineHandler(w.Disciplines, w.Users, w.Guard, w.Uow);
        w.Guard.Usages[(ReferencedResource.Discipline, storyboard.Value)] = 3;
        Check.Fails(await deleteDiscipline.Handle(
                new DeleteDisciplineCommand(owner, storyboard.Value), default),
            "discipline.in_use", "a discipline still named by work, a facet or a section is not deletable");

        w.Guard.Usages.Remove((ReferencedResource.Discipline, storyboard.Value));
        Check.Ok(await deleteDiscipline.Handle(new DeleteDisciplineCommand(owner, storyboard.Value), default),
            "an unreferenced discipline is deletable");

        var upload = new UploadMediaAssetHandler(w.Storage, w.Media, w.Users, w.Uow);
        using var empty = new MemoryStream();
        Check.Fails(await upload.Handle(new UploadMediaAssetCommand(owner, empty, "empty.png", "Alt"), default),
            "media.empty", "an empty upload is refused");

        using var bytes = new MemoryStream(new byte[] { 0x89, 0x50, 0x4E, 0x47, 1, 2, 3 });
        Check.Fails(await upload.Handle(new UploadMediaAssetCommand(owner, bytes, "cover.png", null), default),
            "media.alt_required", "an image without alt text is refused after the bytes are written");
        Check.True(w.Storage.Files.Count == 0,
            "and the orphaned bytes are removed rather than left on disk");

        using var good = new MemoryStream(new byte[] { 0x89, 0x50, 0x4E, 0x47, 1, 2, 3 });
        var uploaded = await upload.Handle(
            new UploadMediaAssetCommand(owner, good, "cover.png", "Portfolio cover"), default);
        Check.Ok(uploaded, "a described image uploads");
        Check.True(uploaded.Value.Width == 1200 && w.Storage.Files.Count == 1,
            "dimensions are recorded and the file is stored once");
    }
}
