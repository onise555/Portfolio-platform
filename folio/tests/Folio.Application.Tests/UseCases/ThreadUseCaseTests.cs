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
                "Pipelines", "The same shape of thinking, three times.", 0,
                new[]
                {
                    new ThreadEvidenceDto(workItemId, engineering, "CI/CD.", null),
                    new ThreadEvidenceDto(Guid.NewGuid(), engineering, "Deployment.", null)
                }), default),
            "thread.single_discipline", "evidence from one practice is refused");

        Check.Fails(await create.Handle(new CreateThreadCommand(owner, portfolioId,
                "Pipelines", "Only one proof.", 0,
                new[] { new ThreadEvidenceDto(workItemId, engineering, "CI/CD.", null) }), default),
            "thread.evidence", "a single piece of evidence is refused");

        Check.Fails(await create.Handle(new CreateThreadCommand(owner, portfolioId,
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
            "Pipelines", "The same shape of thinking, proved in two practices.", 0, evidence), default);
        Check.Ok(thread, "a throughline with evidence from two practices is accepted");

        Check.Fails(await create.Handle(new CreateThreadCommand(Guid.NewGuid(), portfolioId,
                "Not mine", "Someone else's claim.", 1, evidence), default),
            "portfolio.forbidden", "a stranger cannot make a claim about somebody else");

        var update = new UpdateThreadHandler(w.Threads, w.Portfolios, w.Uow);

        // The refused edit must leave the thread as it was. Replacing evidence first is what
        // makes that true: a rename applied before a rejected replacement would half-land.
        Check.Fails(await update.Handle(new UpdateThreadCommand(owner, thread.Value,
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
                "Pipelines", "One shape of thinking, proved in two practices.", 2, evidence), default),
            "a valid edit lands");

        Check.Fails(await update.Handle(new UpdateThreadCommand(owner, Guid.NewGuid(),
                "X", "Y", 0, evidence), default),
            "thread.not_found", "editing a thread that is not there is refused");

        var delete = new DeleteThreadHandler(w.Threads, w.Portfolios, w.Uow);
        Check.Fails(await delete.Handle(new DeleteThreadCommand(Guid.NewGuid(), thread.Value), default),
            "portfolio.forbidden", "a stranger cannot delete a claim");
        Check.Ok(await delete.Handle(new DeleteThreadCommand(owner, thread.Value), default),
            "the owner can withdraw a claim");
    }
}
