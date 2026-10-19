using System.Text;
using Folio.Application.Contracts;
using Folio.Application.Feedbacks;
using Folio.Application.Media;
using Folio.Application.Notifications;
using Folio.Application.Portfolios;
using Folio.Application.Work;
using Folio.Domain.Common;
using Folio.Domain.Users;
using Folio.Domain.Work;
using Folio.TestKit;

namespace Folio.Application.Tests;

/// <summary>
/// docs/ROLES.md, use case by use case: the owner lets an account help; that account makes and
/// edits drafts, hands them over and adds pictures to the owner's library; it cannot publish,
/// cannot change what is published, cannot read the Inbox, and owns no portfolio of its own.
/// </summary>
public static class CollaboratorUseCaseTests
{
    public static async Task Run()
    {
        var w = new TestWorld();

        var owner = Some.User().WithEmail("collab-owner@example.com").Named("Onise").Build();
        var helper = Some.User().WithEmail("nino@example.com").Named("Nino").AsRole(UserRole.Collaborator).Build();
        var plainOwner = Some.User().WithEmail("another-owner@example.com").Build();
        var stranger = Some.User().WithEmail("collab-stranger@example.com").AsRole(UserRole.Collaborator).Build();
        foreach (var u in new[] { owner, helper, plainOwner, stranger }) w.Users.Items[u.Id] = u;

        var portfolio = Some.Portfolio().OwnedBy(owner.Id).At("collab").Build();
        w.Portfolios.Items[portfolio.Id] = portfolio;
        var published = Some.WorkItem().In(portfolio.Id).At("signal-loss").Titled("Signal Loss").WithFilm().Published(w.Clock).Build();
        w.Work.Items[published.Id] = published;

        Check.Section("Roles / the owner lets someone help");

        var add = new AddPortfolioCollaboratorHandler(w.Portfolios, w.Uow, w.Versions, w.Preconditions, w.Users, w.Clock);
        AddPortfolioCollaboratorCommand Add(Guid actor, string email) => new(actor, portfolio.Id.Value, email);

        Check.Fails(await add.Handle(Add(helper.Id.Value, "nino@example.com"), default),
            "portfolio.forbidden", "only the owner decides who helps");
        Check.Fails(await add.Handle(Add(owner.Id.Value, "nobody@example.com"), default),
            "portfolio.collaborator_no_account", "an email no account has is refused - this never makes an account");
        Check.Fails(await add.Handle(Add(owner.Id.Value, "another-owner@example.com"), default),
            "portfolio.collaborator_role", "an account whose role is not Collaborator cannot be added");
        Check.Ok(await add.Handle(Add(owner.Id.Value, "  nino@example.com "), default),
            "an active Collaborator account is added by its email");
        Check.Fails(await add.Handle(Add(owner.Id.Value, "nino@example.com"), default),
            "portfolio.collaborator_exists", "and not twice");
        Check.Fails(portfolio.AddCollaborator(owner.Id, w.Clock), "portfolio.collaborator_owner",
            "the owner cannot also be a collaborator on their own portfolio");

        Check.Section("Roles / what someone who helps sees");

        var list = await new ListPortfoliosHandler(w.Portfolios).Handle(new ListPortfoliosQuery(helper.Id.Value), default);
        Check.True(list.Value.Count == 1 && list.Value[0] is { Slug: "collab", Role: "Collaborator" },
            "the portfolios they help on are listed, each marked with their role");

        var read = new GetPortfolioByIdHandler(w.Portfolios, w.Technologies, w.Users);
        var asHelper = await read.Handle(new GetPortfolioByIdQuery(helper.Id.Value, portfolio.Id.Value), default);
        Check.True(asHelper.IsSuccess && asHelper.Value.Collaborators is null,
            "they read the portfolio the editor needs, without the list of who else helps");
        var asOwner = await read.Handle(new GetPortfolioByIdQuery(owner.Id.Value, portfolio.Id.Value), default);
        Check.True(asOwner.Value.Collaborators is [{ DisplayName: "Nino", Email: "nino@example.com" }],
            "the owner sees who helps, by name and email");
        Check.Fails(await read.Handle(new GetPortfolioByIdQuery(stranger.Id.Value, portfolio.Id.Value), default),
            "portfolio.forbidden", "a Collaborator nobody added reads nothing");

        Check.Section("Roles / drafts only");

        var practice = Folio.Domain.Taxonomy.Discipline.Create("AI film", Slug.Create("ai-film").Value, 0).Value;
        w.Disciplines.Add(practice);
        var create = new CreateWorkItemHandler(w.Portfolios, w.Work, w.Uow);
        var made = await create.Handle(new CreateWorkItemCommand(helper.Id.Value, portfolio.Id.Value, "Harbour", "A ninety-second explainer.",
            "harbour", new DateOnly(2026, 1, 1), null, new[] { practice.Id.Value }), default);
        Check.True(made.IsSuccess, $"they make a piece ({(made.IsFailure ? made.Error.Code : "ok")})");
        var draft = w.Work.Items[new WorkItemId(made.Value)];
        Check.True(draft.State == PublicationState.Draft, "and it is a draft");

        var basics = new UpdateWorkItemBasicsHandler(w.Work, w.Portfolios, w.Uow);
        Check.Ok(await basics.Handle(new UpdateWorkItemBasicsCommand(helper.Id.Value, draft.Id.Value, "Harbour", "A port, explained.",
            new DateOnly(2026, 1, 1), null), default), "they edit the draft");
        Check.Fails(await basics.Handle(new UpdateWorkItemBasicsCommand(helper.Id.Value, published.Id.Value, "Signal", "Changed.",
            new DateOnly(2026, 1, 1), null), default),
            "work.forbidden", "but not a published piece: only the owner changes what readers see");
        Check.Ok(await basics.Handle(new UpdateWorkItemBasicsCommand(owner.Id.Value, published.Id.Value, published.Title, published.Summary,
            published.Period.Start, published.Period.End), default), "the owner still edits everything");

        var publish = new PublishWorkItemHandler(w.Work, w.Portfolios, w.Uow, w.Clock);
        Check.Fails(await publish.Handle(new PublishWorkItemCommand(helper.Id.Value, draft.Id.Value), default),
            "portfolio.forbidden", "they cannot publish, even their own draft");

        var got = await new GetWorkItemByIdHandler(w.Work, w.Portfolios, w.Media).Handle(new GetWorkItemByIdQuery(helper.Id.Value, published.Id.Value), default);
        Check.True(got.IsSuccess, "a published piece is theirs to read, not to change");

        Check.Section("Roles / the hand-over");

        var ready = new MarkWorkItemReadyHandler(w.Work, w.Portfolios, w.Uow, w.Clock);
        Check.Ok(await ready.Handle(new MarkWorkItemReadyCommand(helper.Id.Value, draft.Id.Value), default),
            "they mark their draft ready for the owner");
        Check.True(draft.ReadyAt is not null && draft.ReadyBy == helper.Id, "and the piece says when, and who");
        Check.Fails(await ready.Handle(new MarkWorkItemReadyCommand(owner.Id.Value, published.Id.Value), default),
            "work.ready_not_draft", "only a draft can be handed over");
        Check.Ok(await new ClearWorkItemReadyHandler(w.Work, w.Portfolios, w.Uow).Handle(
            new ClearWorkItemReadyCommand(owner.Id.Value, draft.Id.Value), default), "the owner sends it back");
        Check.True(draft.ReadyAt is null && draft.ReadyBy is null, "and the mark is gone");

        Check.Section("Roles / the owner's library, shared");

        var upload = new UploadMediaAssetHandler(w.Storage, w.Media, w.Users, w.Uow, w.Portfolios);
        var picture = await upload.Handle(new UploadMediaAssetCommand(helper.Id.Value,
            new MemoryStream(Encoding.UTF8.GetBytes("png")), "harbour.png", "A harbour at night"), default);
        Check.True(picture.IsSuccess && w.Media.Items[new MediaId(picture.Value.Id)].OwnerId == owner.Id,
            "a picture they add belongs to the portfolio's owner, so it stays when they go");
        var library = await new ListMediaAssetsHandler(w.Media, w.Users, w.Guard, w.Portfolios)
            .Handle(new ListMediaAssetsQuery(helper.Id.Value, null, null, null), default);
        Check.True(library.Value.Items.Any(m => m.Id == picture.Value.Id), "and they work in the owner's library");

        Check.Section("Roles / not the visitors' data, not a portfolio of their own");

        Check.Fails(await new ListFeedbackHandler(w.Feedback, w.Portfolios, w.Work).Handle(
            new ListFeedbackQuery(helper.Id.Value, portfolio.Id.Value, null, null, null), default),
            "portfolio.forbidden", "the Inbox is the owner's: names and emails of the people who wrote");
        Check.Fails(await new CreatePortfolioHandler(w.Portfolios, w.Uow, w.Users).Handle(
            new CreatePortfolioCommand(helper.Id.Value, "nino", "Nino", null, "nino@example.com"), default),
            "portfolio.collaborator_owns_none", "a Collaborator keeps no portfolio of their own");

        // Doors that only asked for an active account, so a Collaborator walked through them:
        // found by calling every route as one (tools/verify/api-sweep.py).
        Check.Fails(await new ListMediaCollectionsHandler(w.Collections, w.Users).Handle(
            new ListMediaCollectionsQuery(helper.Id.Value), default),
            "user.collaborator_forbidden", "collections reach published pages, so they are the owner's");
        Check.Fails(await new CreateMediaCollectionHandler(w.Collections, w.Users, w.Uow).Handle(
            new CreateMediaCollectionCommand(helper.Id.Value, "Boards", "Board", null), default),
            "user.collaborator_forbidden", "and a Collaborator does not start one");
        Check.Fails(await new ListSuppressionsHandler(new NoSuppressions(), w.Users, w.Clock).Handle(
            new ListSuppressionsQuery(helper.Id.Value), default),
            "user.forbidden", "the addresses the site stopped writing to are visitors' data");
        Check.Fails(await new SuppressAddressHandler(new NoSuppressions(), w.Users, w.Uow, w.Clock).Handle(
            new SuppressAddressCommand(helper.Id.Value, "someone@example.com", "Manual", null), default),
            "user.forbidden", "nor can one stop the site writing to somebody");
        Check.Fails(await new LiftSuppressionHandler(new NoSuppressions(), w.Users, w.Uow).Handle(
            new LiftSuppressionCommand(helper.Id.Value, "someone@example.com"), default),
            "user.forbidden", "or let it write again");
        // The installation's list holds every tenant's visitors, so it is the administrator's, not
        // an owner's: an owner who does not run the site is refused too.
        Check.Fails(await new ListSuppressionsHandler(new NoSuppressions(), w.Users, w.Clock).Handle(
            new ListSuppressionsQuery(plainOwner.Id.Value), default),
            "user.forbidden", "nor does an owner who is not the administrator read the installation's list");
        Check.Fails(await new CreateMediaAssetHandler(w.Media, w.Users, w.Uow).Handle(
            new CreateMediaAssetCommand(helper.Id.Value, "Image", "elsewhere/cover.png", "A cover", 10, 10), default),
            "user.forbidden", "registering a stored file is the administrator's: it can name any file on the disk");
        Check.Fails(await new CreateMediaAssetHandler(w.Media, w.Users, w.Uow).Handle(
            new CreateMediaAssetCommand(plainOwner.Id.Value, "Image", "elsewhere/cover.png", "A cover", 10, 10), default),
            "user.forbidden", "an owner who is not an administrator cannot either");

        Check.Section("Roles / when they stop helping");

        var remove = new RemovePortfolioCollaboratorHandler(w.Portfolios, w.Uow, w.Versions, w.Preconditions);
        Check.Ok(await remove.Handle(new RemovePortfolioCollaboratorCommand(owner.Id.Value, portfolio.Id.Value, helper.Id.Value), default),
            "the owner stops them helping");
        Check.Fails(await remove.Handle(new RemovePortfolioCollaboratorCommand(owner.Id.Value, portfolio.Id.Value, helper.Id.Value), default),
            "portfolio.collaborator_not_found", "and cannot stop it twice");
        Check.Fails(await basics.Handle(new UpdateWorkItemBasicsCommand(helper.Id.Value, draft.Id.Value, "Harbour", "Again.",
            new DateOnly(2026, 1, 1), null), default),
            "portfolio.forbidden", "after which the drafts are closed to them");
        Check.True(w.Work.Items.ContainsKey(draft.Id) && w.Media.Items.ContainsKey(new MediaId(picture.Value.Id)),
            "and what they made stays: it was the owner's all along");

        var full = Some.Portfolio().OwnedBy(plainOwner.Id).At("full").Build();
        for (var i = 0; i < 10; i++) Check.Ok(full.AddCollaborator(UserId.New(), w.Clock), $"helper {i + 1} of ten");
        Check.Fails(full.AddCollaborator(UserId.New(), w.Clock), "portfolio.collaborators_limit",
            "an eleventh is refused: past ten the owner no longer knows who is in their drafts");

        var suspended = Some.User().WithEmail("suspended@example.com").AsRole(UserRole.Collaborator).Build();
        suspended.Suspend("Checking the rule");
        w.Users.Items[suspended.Id] = suspended;
        Check.Fails(await add.Handle(Add(owner.Id.Value, "suspended@example.com"), default),
            "portfolio.collaborator_inactive", "a suspended account cannot be let in");
    }

    private sealed class NoSuppressions : Application.Abstractions.IEmailSuppressionRepository
    {
        public Task<Domain.Notifications.EmailSuppression?> ByAddress(string address, CancellationToken ct) =>
            Task.FromResult<Domain.Notifications.EmailSuppression?>(null);

        public Task<IReadOnlyList<Domain.Notifications.EmailSuppression>> List(CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<Domain.Notifications.EmailSuppression>>(Array.Empty<Domain.Notifications.EmailSuppression>());

        public void Add(Domain.Notifications.EmailSuppression suppression) { }
    }
}
