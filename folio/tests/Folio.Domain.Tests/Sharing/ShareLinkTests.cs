using Folio.Domain.Common;
using Folio.Domain.Sharing;
using Folio.TestKit;

namespace Folio.Domain.Tests;

public static class ShareLinkTests
{
    public static void Run()
    {
        Check.Section("Share links");

        var clock = new FixedClock();
        var pid = PortfolioId.New();
        var inWeek = clock.UtcNow.AddDays(7);

        var t1 = ShareToken.Generate();
        var t2 = ShareToken.Generate();
        Check.True(t1.Value.Length >= 40, $"token has >= 40 chars (got {t1.Value.Length})");
        Check.True(t1.Value != t2.Value, "two generated tokens differ");
        Check.True(!t1.Value.Contains('+') && !t1.Value.Contains('/') && !t1.Value.Contains('='),
            "token is url-safe");

        Check.Fails(ShareLink.Create(pid, " ", inWeek, clock), "sharelink.label", "blank label rejected");
        Check.Fails(ShareLink.Create(pid, "TBC", clock.UtcNow.AddMinutes(-1), clock),
            "sharelink.expiry", "past expiry rejected");

        var many = Enumerable.Range(0, 11).Select(_ => WorkItemId.New()).ToList();
        Check.Fails(ShareLink.Create(pid, "TBC", inWeek, clock, many),
            "sharelink.highlight_limit", "11 highlighted items rejected");

        var link = ShareLink.Create(pid, "TBC Bank — Backend role", inWeek, clock,
            introMessage: "Hi! These three projects match your vacancy.", lens: AudienceLens.Recruiter).Value;

        Check.Ok(link.RecordView(clock), "active link records a view");
        Check.True(link.ViewCount == 1, "view count incremented");
        Check.True(link.DomainEvents.Any(e => e is ShareLinkOpened), "view raised ShareLinkOpened");

        clock.Advance(TimeSpan.FromDays(8));
        Check.Fails(link.RecordView(clock), "sharelink.inactive", "expired link rejects views");

        var link2 = ShareLink.Create(pid, "Backup", clock.UtcNow.AddDays(3), clock).Value;
        Check.Ok(link2.Revoke(clock), "link revoked");
        Check.Fails(link2.RecordView(clock), "sharelink.inactive", "revoked link rejects views");
    }
}
