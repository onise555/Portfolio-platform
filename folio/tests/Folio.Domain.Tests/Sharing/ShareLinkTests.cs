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

        var (stored1, plain1) = ShareToken.Generate();
        var (stored2, plain2) = ShareToken.Generate();
        Check.True(plain1.Length >= 40, $"token has >= 40 chars (got {plain1.Length})");
        Check.True(plain1 != plain2, "two generated tokens differ");
        Check.True(!plain1.Contains('+') && !plain1.Contains('/') && !plain1.Contains('='),
            "token is url-safe");

        // The stored half is a hash of the plaintext and nothing else. Two links minted a
        // microsecond apart must not collide, and neither hash may be the token it came from.
        Check.True(stored1.Hash.Length == ShareToken.HashLength, "the stored form is a fixed-length digest");
        Check.True(stored1.Hash != plain1, "the stored form is not the token");
        Check.True(stored1.Hash != stored2.Hash, "two tokens hash to two values");
        Check.True(ShareToken.FromPlaintext(plain1).Value.Hash == stored1.Hash,
            "hashing the same token again reaches the same stored value");
        Check.Fails(ShareToken.FromStoredHash(plain1), "sharelink.token_hash",
            "a plaintext token is refused where a stored hash is expected");

        Check.Fails(ShareLink.Create(pid, " ", inWeek, clock), "sharelink.label", "blank label rejected");
        Check.Fails(ShareLink.Create(pid, "TBC", clock.UtcNow.AddMinutes(-1), clock),
            "sharelink.expiry", "past expiry rejected");

        var many = Enumerable.Range(0, 11).Select(_ => WorkItemId.New()).ToList();
        Check.Fails(ShareLink.Create(pid, "TBC", inWeek, clock, many),
            "sharelink.highlight_limit", "11 highlighted items rejected");

        var link = ShareLink.Create(pid, "TBC Bank — Backend role", inWeek, clock,
            introMessage: "Hi! These three projects match your vacancy.", lens: AudienceLens.Recruiter).Value.Link;

        Check.Ok(link.RecordView(clock), "active link records a view");
        Check.True(link.ViewCount == 1, "view count incremented");
        Check.True(link.DomainEvents.Any(e => e is ShareLinkOpened), "view raised ShareLinkOpened");

        clock.Advance(TimeSpan.FromDays(8));
        Check.Fails(link.RecordView(clock), "sharelink.inactive", "expired link rejects views");

        var link2 = ShareLink.Create(pid, "Backup", clock.UtcNow.AddDays(3), clock).Value.Link;
        Check.Ok(link2.Revoke(clock), "link revoked");
        Check.Fails(link2.RecordView(clock), "sharelink.inactive", "revoked link rejects views");
    }
}
