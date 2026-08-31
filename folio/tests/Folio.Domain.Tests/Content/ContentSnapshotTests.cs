using Folio.Domain.Common;
using Folio.Domain.Content;
using Folio.TestKit;

namespace Folio.Domain.Tests;

public static class ContentSnapshotTests
{
    private const string Json = "{\"title\":\"Ashes\"}";
    private const string JsonHash = "e86e81f82c148a88f5d979271ef852e8e209758dba9ed233b9022b7962d0c84d";

    public static void Run()
    {
        Check.Section("Content snapshots / target");
        TargetRules();

        Check.Section("Content snapshots / revision and payload");
        RevisionAndPayloadRules();

        Check.Section("Content snapshots / the computed hash");
        HashRules();

        Check.Section("Content snapshots / labels");
        LabelRules();

        Check.Section("Content snapshots / a full snapshot");
        FullSnapshot();
    }

    private static void TargetRules()
    {
        var clock = new FixedClock();
        var work = WorkItemId.New();
        var portfolio = PortfolioId.New();
        var author = UserId.New();

        // Exactly one target, guaranteed by there being two factories instead of a nullable pair.
        // Neither factory can produce a snapshot with both sides set or both empty, which is why
        // "snapshot.target" has no failing case to reach from out here.
        var onWork = ContentSnapshot.ForWorkItem(work, 1, Json, author, clock);
        Check.Ok(onWork, "a work item snapshot is created");
        Check.True(onWork.Value.WorkItem == work, "the work item target is kept");
        Check.True(onWork.Value.Portfolio is null, "a work item snapshot leaves the portfolio unset");

        var onPortfolio = ContentSnapshot.ForPortfolio(portfolio, 1, Json, author, clock);
        Check.Ok(onPortfolio, "a portfolio snapshot is created");
        Check.True(onPortfolio.Value.Portfolio == portfolio, "the portfolio target is kept");
        Check.True(onPortfolio.Value.WorkItem is null, "a portfolio snapshot leaves the work item unset");
    }

    private static void RevisionAndPayloadRules()
    {
        var clock = new FixedClock();
        var work = WorkItemId.New();
        var portfolio = PortfolioId.New();
        var author = UserId.New();

        Check.Fails(ContentSnapshot.ForWorkItem(work, 0, Json, author, clock),
            "snapshot.revision", "revision zero rejected");
        Check.Fails(ContentSnapshot.ForPortfolio(portfolio, -1, Json, author, clock),
            "snapshot.revision", "a negative revision rejected");
        Check.Ok(ContentSnapshot.ForWorkItem(work, 1, Json, author, clock),
            "revision one accepted");

        Check.Fails(ContentSnapshot.ForWorkItem(work, 1, "", author, clock),
            "snapshot.payload", "an empty payload rejected");
        Check.Fails(ContentSnapshot.ForWorkItem(work, 1, "   \n ", author, clock),
            "snapshot.payload", "a whitespace payload rejected");
        Check.Ok(ContentSnapshot.ForWorkItem(work, 1, new string('x', 2_000_000), author, clock),
            "a payload of exactly 2,000,000 chars accepted");
        Check.Fails(ContentSnapshot.ForWorkItem(work, 1, new string('x', 2_000_001), author, clock),
            "snapshot.payload", "a payload of 2,000,001 chars rejected");
    }

    private static void HashRules()
    {
        var clock = new FixedClock();
        var work = WorkItemId.New();
        var portfolio = PortfolioId.New();
        var author = UserId.New();

        var first = ContentSnapshot.ForWorkItem(work, 1, Json, author, clock).Value;
        Check.True(first.PayloadHash == JsonHash,
            "the hash is the sha-256 of the payload in lowercase hex");
        Check.True(first.PayloadHash.Length == 64,
            "the hash is 64 characters");
        Check.True(first.PayloadHash.All(c => (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f')),
            "the hash contains only lowercase hex digits");

        // The point of the field: an identical publish is recognised without comparing payloads,
        // whatever it is a snapshot of and whichever revision it is.
        var elsewhere = ContentSnapshot.ForPortfolio(portfolio, 9, Json, author, clock).Value;
        Check.True(first.HasSamePayloadAs(elsewhere), "an identical payload compares equal");

        var edited = ContentSnapshot.ForWorkItem(work, 2, "{\"title\":\"Ashes II\"}", author, clock).Value;
        Check.True(!first.HasSamePayloadAs(edited), "a changed payload compares unequal");

        var padded = ContentSnapshot.ForWorkItem(work, 3, "  " + Json + "\n", author, clock).Value;
        Check.True(padded.Payload == Json, "the payload is trimmed on the way in");
        Check.True(padded.HasSamePayloadAs(first), "surrounding whitespace is not a new version");
    }

    private static void LabelRules()
    {
        var clock = new FixedClock();
        var work = WorkItemId.New();
        var author = UserId.New();

        Check.Ok(ContentSnapshot.ForWorkItem(work, 1, Json, author, clock, new string('l', 80)),
            "an 80-character label accepted");
        Check.Fails(ContentSnapshot.ForWorkItem(work, 1, Json, author, clock, new string('l', 81)),
            "snapshot.label", "an 81-character label rejected");

        var blank = ContentSnapshot.ForWorkItem(work, 1, Json, author, clock, "   ").Value;
        Check.True(blank.Label is null, "a whitespace label is stored as null");

        var snapshot = ContentSnapshot
            .ForWorkItem(work, 2, Json, author, clock, "  Before the rewrite  ").Value;
        Check.True(snapshot.Label == "Before the rewrite", "the label is trimmed on the way in");

        Check.Fails(snapshot.Relabel(new string('l', 81)), "snapshot.label", "an 81-character relabel rejected");
        Check.True(snapshot.Label == "Before the rewrite", "a rejected relabel leaves the label alone");
        Check.Ok(snapshot.Relabel(new string('l', 80)), "an 80-character relabel accepted");

        Check.Ok(snapshot.Relabel("  Ashes, first cut  "), "a relabel is accepted");
        Check.True(snapshot.Label == "Ashes, first cut", "the new label is trimmed");

        Check.Ok(snapshot.Relabel(null), "a label can be cleared");
        Check.True(snapshot.Label is null, "clearing leaves no label");
        Check.Ok(snapshot.Relabel("   "), "a whitespace relabel accepted");
        Check.True(snapshot.Label is null, "a whitespace relabel clears the label");

        // Renaming a version is a note about it, not an edit of it.
        Check.True(snapshot.Payload == Json && snapshot.PayloadHash == JsonHash,
            "relabelling leaves the payload and its hash untouched");
    }

    private static void FullSnapshot()
    {
        var clock = new FixedClock();
        var work = WorkItemId.New();
        var author = UserId.New();
        clock.Advance(TimeSpan.FromHours(3));

        var created = ContentSnapshot.ForWorkItem(
            work, 7, "  " + Json + "  ", author, clock, "Before the rewrite");
        Check.Ok(created, "a fully populated snapshot is created");

        var snapshot = created.Value;
        Check.True(snapshot.WorkItem == work, "the work item survived");
        Check.True(snapshot.Portfolio is null, "the portfolio stayed unset");
        Check.True(snapshot.Revision == 7, "the revision survived");
        Check.True(snapshot.Payload == Json, "the payload survived");
        Check.True(snapshot.PayloadHash == JsonHash, "the hash describes the stored payload");
        Check.True(snapshot.Author == author, "the author survived");
        Check.True(snapshot.Label == "Before the rewrite", "the label survived");
        Check.True(snapshot.CreatedAt == clock.UtcNow,
            "created at came from the caller's clock, not the wall clock");
    }
}
