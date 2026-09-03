using Folio.Domain.Common;
using Folio.Domain.Threads;
using Folio.TestKit;
using Thread = Folio.Domain.Threads.Thread;

namespace Folio.Domain.Tests;

public static class ThreadTests
{
    private static readonly PortfolioId Portfolio = PortfolioId.New();
    private static readonly DisciplineId Backend = DisciplineId.New();
    private static readonly DisciplineId Games = DisciplineId.New();
    private static readonly DisciplineId Film = DisciplineId.New();
    private static readonly DisciplineId[] Practices = { Backend, Games, Film };

    public static void Run()
    {
        Check.Section("Threads / evidence");
        EvidenceRules();

        Check.Section("Threads / title, claim and order");
        NamingRules();

        Check.Section("Threads / the two-discipline invariant");
        ThroughlineRules();

        Check.Section("Threads / replacing evidence");
        ReplacementRules();

        Check.Section("Threads / a whole thread");
        FullThread();
    }

    private static void EvidenceRules()
    {
        var work = WorkItemId.New();

        Check.Fails(ThreadEvidence.Create(work, Backend, "   "),
            "evidence.note", "a proof that says nothing rejected");
        Check.Ok(ThreadEvidence.Create(work, Backend, new string('n', 300)),
            "a note at the limit accepted");
        Check.Fails(ThreadEvidence.Create(work, Backend, new string('n', 301)),
            "evidence.note", "an over-long note rejected");

        var anchor = BlockId.New();
        var anchored = ThreadEvidence.Create(work, Backend, "  Deploys on every merge.  ", anchor);
        Check.Ok(anchored, "a proof anchored to one block accepted");
        Check.True(anchored.Value.Note == "Deploys on every merge.", "a note is trimmed");
        Check.True(anchored.Value.Anchor == anchor, "the anchor points at the block it was given");
        Check.True(anchored.Value.Work == work && anchored.Value.Discipline == Backend,
            "a proof keeps the work it cites and the discipline it cites it as");

        var plain = ThreadEvidence.Create(work, Backend, "Deploys on every merge.").Value;
        Check.True(plain.Anchor is null, "an anchor is optional");
    }

    private static void NamingRules()
    {
        Check.Fails(NewThread(title: "  "), "thread.title", "an unnamed thread rejected");
        Check.Ok(NewThread(title: new string('t', 80)), "a title at the limit accepted");
        Check.Fails(NewThread(title: new string('t', 81)),
            "thread.title", "an over-long title rejected");

        Check.Fails(NewThread(claim: " "), "thread.claim", "a thread that claims nothing rejected");
        Check.Ok(NewThread(claim: new string('c', 300)), "a claim at the limit accepted");
        Check.Fails(NewThread(claim: new string('c', 301)),
            "thread.claim", "an over-long claim rejected");

        Check.Ok(NewThread(order: 0), "the first position accepted");
        Check.Fails(NewThread(order: -1), "thread.order", "a negative order rejected");

        var thread = NewThread().Value;

        Check.Fails(thread.Rename("   ", "One chain, three practices."),
            "thread.title", "renaming to nothing rejected");
        Check.Fails(thread.Rename(new string('t', 81), "One chain, three practices."),
            "thread.title", "renaming to an over-long title rejected");
        Check.Ok(thread.Rename(new string('t', 80), new string('c', 300)),
            "renaming at both limits accepted");
        Check.Ok(thread.Rename("  Pipelines  ", "  One chain, three practices.  "),
            "renaming accepted");
        Check.True(thread.Title == "Pipelines" && thread.Claim == "One chain, three practices.",
            "a rename trims and keeps both halves");

        Check.Fails(thread.Rename("Iteration", new string('c', 301)),
            "thread.claim", "renaming to an over-long claim rejected");
        Check.True(thread.Title == "Pipelines" && thread.Claim == "One chain, three practices.",
            "a rejected rename changes nothing");

        Check.Fails(thread.Reorder(-1),
            "thread.order", "reordering to a negative position rejected");
        Check.True(thread.Order == 0, "a rejected reorder leaves the position alone");
        Check.Ok(thread.Reorder(4), "reordering accepted");
        Check.True(thread.Order == 4, "the new position is kept");
    }

    private static void ThroughlineRules()
    {
        Check.Fails(NewThread(evidence: new[] { Proof(Backend) }),
            "thread.evidence", "a single proof rejected");
        Check.Ok(NewThread(evidence: new[] { Proof(Backend), Proof(Games) }),
            "two proofs across two disciplines accepted");
        Check.Ok(NewThread(evidence: Spread(12)), "twelve proofs accepted");
        Check.Fails(NewThread(evidence: Spread(13)), "thread.evidence", "thirteen proofs rejected");

        // One discipline is a tag, not a throughline, however many times it is repeated.
        Check.Fails(NewThread(evidence: new[] { Proof(Games), Proof(Games) }),
            "thread.single_discipline", "two proofs from one discipline rejected");
        Check.Fails(NewThread(evidence: new[] { Proof(Backend), Proof(Backend), Proof(Backend) }),
            "thread.single_discipline", "three proofs from one discipline are still a tag");
        Check.Ok(NewThread(evidence: new[] { Proof(Backend), Proof(Games), Proof(Film) }),
            "three disciplines accepted");

        // Citing one project twice does not make a second proof, even when the project honestly
        // belongs to both practices.
        var shared = WorkItemId.New();
        Check.Fails(NewThread(evidence: new[] { Proof(shared, Backend), Proof(shared, Games) }),
            "thread.evidence_duplicate", "the same work item cited twice rejected");

        var mutable = new List<ThreadEvidence> { Proof(Backend), Proof(Games) };
        var copied = NewThread(evidence: mutable).Value;
        mutable.Add(Proof(Film));
        Check.True(copied.Evidence.Count == 2, "the evidence is copied on the way in");
    }

    private static void ReplacementRules()
    {
        var thread = NewThread(evidence: new[] { Proof(Backend), Proof(Games) }).Value;

        Check.Fails(thread.ReplaceEvidence(new[] { Proof(Backend) }),
            "thread.evidence", "replacing with a single proof rejected");
        Check.Fails(thread.ReplaceEvidence(Spread(13)),
            "thread.evidence", "replacing with thirteen proofs rejected");

        // The invariant is not a creation-time formality: it holds for every later set too.
        Check.Fails(thread.ReplaceEvidence(new[] { Proof(Film), Proof(Film) }),
            "thread.single_discipline", "replacing down to one discipline rejected");

        var shared = WorkItemId.New();
        Check.Fails(thread.ReplaceEvidence(new[] { Proof(shared, Backend), Proof(shared, Film) }),
            "thread.evidence_duplicate", "replacing with the same work item twice rejected");

        Check.True(thread.Evidence.Count == 2,
            "a rejected replacement leaves the evidence as it was");

        Check.Ok(thread.ReplaceEvidence(new[] { Proof(Backend), Proof(Games) }),
            "replacing at the lower bound accepted");
        Check.Ok(thread.ReplaceEvidence(Spread(12)), "replacing at the upper bound accepted");
        Check.True(thread.Evidence.Count == 12, "the new evidence is kept");
    }

    private static void FullThread()
    {
        var portfolio = PortfolioId.New();
        var anchor = BlockId.New();
        var api = WorkItemId.New();
        var game = WorkItemId.New();
        var film = WorkItemId.New();

        var created = Thread.Create(portfolio, Slug.Create("pipelines").Value, "  Pipelines  ",
            "  The same chain built three times: commits, assets, and script to cut.  ", 2,
            new[]
            {
                ThreadEvidence.Create(api, Backend, "Every merge deploys itself.", anchor).Value,
                ThreadEvidence.Create(game, Games, "Addressables built per platform.").Value,
                ThreadEvidence.Create(film, Film, "Script to still to clip to cut, nightly.").Value
            });

        Check.Ok(created, "a fully described thread accepted");

        var thread = created.Value;
        Check.True(thread.PortfolioId == portfolio,
            "the thread belongs to the portfolio it was made for");
        Check.True(thread.Title == "Pipelines", "the title survives, trimmed");
        Check.True(
            thread.Claim == "The same chain built three times: commits, assets, and script to cut.",
            "the claim survives, trimmed");
        Check.True(thread.Order == 2, "the order survives");
        Check.True(thread.Evidence.Count == 3, "all three proofs survive");
        Check.True(thread.Evidence[0].Work == api && thread.Evidence[0].Anchor == anchor,
            "the first proof keeps its work item and its anchor");
        Check.True(thread.Evidence[2].Note == "Script to still to clip to cut, nightly.",
            "the last proof keeps its note");
        Check.True(thread.Evidence.Select(e => e.Discipline).Distinct().Count() == 3,
            "one skill, proved in three disciplines");
    }

    private static Result<Thread> NewThread(
        string title = "Pipelines",
        string claim = "One chain, three practices.",
        int order = 0,
        IReadOnlyList<ThreadEvidence>? evidence = null) =>
        Thread.Create(Portfolio, Slug.Create("pipelines").Value, title, claim, order, evidence ?? Spread(2));

    private static ThreadEvidence Proof(DisciplineId discipline) =>
        Proof(WorkItemId.New(), discipline);

    private static ThreadEvidence Proof(WorkItemId work, DisciplineId discipline) =>
        ThreadEvidence.Create(work, discipline, "Proves the claim here.").Value;

    private static IReadOnlyList<ThreadEvidence> Spread(int count) =>
        Enumerable.Range(0, count)
            .Select(i => ThreadEvidence.Create(
                WorkItemId.New(), Practices[i % Practices.Length], $"Proof {i}.").Value)
            .ToList();
}
