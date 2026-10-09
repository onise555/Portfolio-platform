using Folio.Application.Contracts;
using Folio.Application.Threads;
using Folio.TestKit;

namespace Folio.Application.Tests;

/// <summary>
/// The throughline, end to end through the handlers.
///
/// <para>The rule the whole type exists for is that evidence spans two disciplines, and it is
/// worth reaching through the application layer rather than only the domain: this is a claim the
/// owner makes about themselves, so the two places it can go wrong are the invariant and who is
/// allowed to assert it.</para>
/// </summary>
public static class ThreadUseCaseTests
{
    public static async Task Run(TestWorld w, Guid owner, Guid portfolioId, Guid workItemId)
    {
        Check.Section("Threads");

        var engineering = Guid.NewGuid();
        var games = Guid.NewGuid();

        var create = new CreateThreadHandler(w.Threads, w.Portfolios, w.Uow);

        // One discipline is a tag, not a throughline. This is the assertion the type is for.
        Check.Fails(await create.Handle(new CreateThreadCommand(owner, portfolioId,
                "thread-1",
                "Pipelines", "The same shape of thinking, three times.", 0,
                new[]
                {
                    new ThreadEvidenceDto(workItemId, engineering, "CI/CD.", null),
                    new ThreadEvidenceDto(Guid.NewGuid(), engineering, "Deployment.", null)
                }), default),
            "thread.single_discipline", "evidence from one practice is refused");

        Check.Fails(await create.Handle(new CreateThreadCommand(owner, portfolioId,
                "thread-2",
                "Pipelines", "Only one proof.", 0,
                new[] { new ThreadEvidenceDto(workItemId, engineering, "CI/CD.", null) }), default),
            "thread.evidence", "a single piece of evidence is refused");

        Check.Fails(await create.Handle(new CreateThreadCommand(owner, portfolioId,
                "thread-3",
                "Pipelines", "Cited twice.", 0,
                new[]
                {
                    new ThreadEvidenceDto(workItemId, engineering, "CI/CD.", null),
                    new ThreadEvidenceDto(workItemId, games, "Asset pipeline.", null)
                }), default),
            "thread.evidence_duplicate", "the same work cited twice is not two proofs");

        var evidence = new[]
        {
            new ThreadEvidenceDto(workItemId, engineering, "CI/CD from the backend.", null),
            new ThreadEvidenceDto(Guid.NewGuid(), games, "The asset pipeline in Unity.", null)
        };

        var thread = await create.Handle(new CreateThreadCommand(owner, portfolioId,
                "thread-4",
            "Pipelines", "The same shape of thinking, proved in two practices.", 0, evidence), default);
        Check.Ok(thread, "a throughline with evidence from two practices is accepted");

        Check.Fails(await create.Handle(new CreateThreadCommand(Guid.NewGuid(), portfolioId,
                "thread-5",
                "Not mine", "Someone else's claim.", 1, evidence), default),
            "portfolio.forbidden", "a stranger cannot make a claim about somebody else");

        var update = new UpdateThreadHandler(w.Threads, w.Portfolios, w.SiteRedirects, w.Uow, w.Clock);

        // The refused edit must leave the thread as it was. Replacing evidence first is what
        // makes that true: a rename applied before a rejected replacement would half-land.
        Check.Fails(await update.Handle(new UpdateThreadCommand(owner, thread.Value,
                "thread-6",
                "Renamed", "Rewritten.", 3,
                new[]
                {
                    new ThreadEvidenceDto(workItemId, engineering, "One.", null),
                    new ThreadEvidenceDto(Guid.NewGuid(), engineering, "Two.", null)
                }), default),
            "thread.single_discipline", "an edit that would break the rule is refused");

        var stored = await w.Threads.GetById(new Folio.Domain.Common.ThreadId(thread.Value), default);
        Check.True(stored!.Title == "Pipelines" && stored.Order == 0,
            "the refused edit changed nothing, not even the parts that were valid");

        Check.Ok(await update.Handle(new UpdateThreadCommand(owner, thread.Value,
                "thread-7",
                "Pipelines", "One shape of thinking, proved in two practices.", 2, evidence), default),
            "a valid edit lands");
        Check.True(!w.SiteRedirects.Items.Values.Any(r => r.ToPath == "/threads/thread-6"),
            "the refused edit wrote no redirect to the address it was refused");
        Check.True(w.SiteRedirects.Items.Values.Any(r =>
                r.FromPath == "/threads/thread-4" && r.ToPath == "/threads/thread-7" && r.StatusCode == 301),
            "the old address answers with the new one, so a link already sent keeps working");

        Check.Section("Threads / the address a link uses");

        // ARCHITECTURE 19 T10 is a page about one throughline. Until a thread had a slug the only
        // public way to reach one was to fetch every thread the portfolio has and pick, so the
        // single thing here most worth sending to somebody had nothing to send.

        var second = await create.Handle(new CreateThreadCommand(owner, portfolioId,
            "iteration", "Iteration", "Shipping small, three times over.", 4, evidence), default);
        Check.Ok(second, "a second throughline is accepted at its own address");

        Check.Fails(await create.Handle(new CreateThreadCommand(owner, portfolioId,
                "iteration", "Iteration again", "The same address.", 5, evidence), default),
            "thread.slug_taken", "two threads cannot answer to one address");

        Check.Fails(await create.Handle(new CreateThreadCommand(owner, portfolioId,
                "X", "Too short", "The slug rules are the domain's, not this handler's.", 6, evidence), default),
            "slug.too_short", "and the address has to be a slug");

        // Renaming and re-addressing are separate acts, so a heading can be rewritten without
        // breaking a link that was already sent.
        Check.Ok(await update.Handle(new UpdateThreadCommand(owner, second.Value,
                "iteration", "Iterating", "Renamed, same address.", 4, evidence), default),
            "a thread keeps its address across a rename");

        Check.Fails(await update.Handle(new UpdateThreadCommand(owner, second.Value,
                "thread-7", "Iterating", "Moving onto another thread's address.", 4, evidence), default),
            "thread.slug_taken", "and cannot be moved onto an address another thread holds");

        // Read rather than assumed: an earlier suite renames the portfolio, and asking the public
        // route for the wrong slug would answer not-found for a reason that is not the one here.
        var portfolioSlug = w.Portfolios.Items[new Folio.Domain.Common.PortfolioId(portfolioId)].Slug.Value;

        var read = new GetThreadHandler(w.Threads, w.Portfolios, w.Work, w.Media, w.Technologies);
        var fetched = await read.Handle(new GetThreadQuery(portfolioSlug, "iteration"), default);
        Check.Ok(fetched, "one throughline is readable by name");
        Check.True(fetched.Value.Slug == "iteration" && fetched.Value.Evidence.Count == 2,
            "and arrives with its evidence, which is the whole of what the page renders");

        Check.Fails(await read.Handle(new GetThreadQuery(portfolioSlug, "no-such-thread"), default),
            "thread.not_found", "an unknown name answers not-found");

        // SPEC 19: the title and claim in Georgian.
        var translate = new SetThreadTranslationHandler(w.Threads, w.Portfolios, w.Uow);
        Check.Fails(await translate.Handle(new SetThreadTranslationCommand(owner, second.Value, "en", "Iterating", "Again."), default),
            "translation.primary", "the portfolio's own language is not a translation");
        Check.Ok(await translate.Handle(new SetThreadTranslationCommand(owner, second.Value, "ka", "იტერაცია", "იგივე მისამართი, ახალი სათაური."), default),
            "a Georgian title and claim are attached");
        var inGeorgian = await read.Handle(new GetThreadQuery(portfolioSlug, "iteration", "ka"), default);
        Check.True(inGeorgian.IsSuccess && inGeorgian.Value.Title == "იტერაცია" && inGeorgian.Value.Language == "ka",
            "asked for in Georgian, the throughline answers in Georgian and says so");
        Check.True(fetched.Value.Language == "en", "unasked, it is in the portfolio's own language");
        var listed = await new ListThreadsHandler(w.Threads, w.Portfolios, w.Work, w.Media, w.Technologies).Handle(new ListThreadsQuery(portfolioSlug, "ka"), default);
        Check.True(listed.Value.Any(t => t.Title == "იტერაცია"), "the list answers in the same language");
        var inList = listed.Value.Single(t => t.Slug == "iteration");
        Check.True(inList.Evidence.Count(e => e.Work is not null) == fetched.Value.Evidence.Count(e => e.Work is not null)
                   && inList.Evidence.Where(e => e.Work is not null).All(e => e.Work!.Id == e.WorkItemId),
            "and each throughline in it carries its published pieces, as its own page does - the index judges which can be followed by them");
        Check.Ok(await new RemoveThreadTranslationHandler(w.Threads, w.Portfolios, w.Uow)
            .Handle(new RemoveThreadTranslationCommand(owner, second.Value, "ka"), default), "the translation can be removed");

        Check.Fails(await update.Handle(new UpdateThreadCommand(owner, Guid.NewGuid(),
                "thread-8",
                "X", "Y", 0, evidence), default),
            "thread.not_found", "editing a thread that is not there is refused");

        var delete = new DeleteThreadHandler(w.Threads, w.Portfolios, w.Uow);
        Check.Fails(await delete.Handle(new DeleteThreadCommand(Guid.NewGuid(), thread.Value), default),
            "portfolio.forbidden", "a stranger cannot delete a claim");
        Check.Ok(await delete.Handle(new DeleteThreadCommand(owner, thread.Value), default),
            "the owner can withdraw a claim");
    }
}
