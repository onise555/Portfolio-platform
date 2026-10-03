using Folio.Domain.Common;
using Folio.Domain.Sharing;
using Folio.TestKit;

namespace Folio.Domain.Tests;

/// <summary>The share link's remaining stable error codes, each provoked once (BUILD-PLAN C45).</summary>
public static class SharingErrorTests
{
    public static void Run()
    {
        Check.Section("Sharing / Error codes");

        Check.Fails(Pitch.Create(headline: new string('h', Pitch.MaxHeadline + 1)), "pitch.headline", "over-long pitch headline rejected");
        Check.Fails(Pitch.Create(bio: new string('b', Pitch.MaxBio + 1)), "pitch.bio", "over-long pitch bio rejected");

        var clock = new FixedClock();
        var pid = PortfolioId.New();
        var inWeek = clock.UtcNow.AddDays(7);
        Check.Fails(ShareLink.Create(pid, "TBC", inWeek, clock, introMessage: new string('i', 501)),
            "sharelink.intro_long", "501-character intro rejected at issue");
        var work = WorkItemId.New();
        Check.Fails(ShareLink.Create(pid, "TBC", inWeek, clock, highlighted: new[] { work, work }),
            "sharelink.highlight_duplicate", "the same item highlighted twice rejected at issue");
    }
}
