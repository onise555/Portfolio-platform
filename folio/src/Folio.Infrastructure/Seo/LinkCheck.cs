using Folio.Domain.Common;

namespace Folio.Infrastructure.Seo;

/// <summary>
/// What one cited link last answered, so the checker can tell a blip from rot.
///
/// <para>An infrastructure row rather than part of the portfolio, deliberately. Whether a link
/// answered at 03:00 is not something the domain has an opinion about and not something an
/// invariant depends on - the portfolio's own rule is that a citation stays until the owner
/// removes it. Putting this in the aggregate would make every check a write to the portfolio and
/// an entry in its change history, which is a lot of noise about somebody else's server.</para>
///
/// <para>The state exists for one reason: to make the notification a transition. Without it the
/// owner is told about the same dead repository every night, which is how a useful notification
/// becomes one that gets muted - and a muted channel is worse than no channel, because the next
/// thing it carries is missed too.</para>
/// </summary>
public sealed class LinkCheck
{
    /// <summary>How many consecutive failures before the owner is told.</summary>
    public const int FailuresBeforeReporting = 3;

    private LinkCheck() { }

    public LinkCheck(PortfolioId portfolioId, string url, string where)
    {
        PortfolioId = portfolioId;
        Url = url;
        UrlHash = HashOf(url);
        Where = where;
    }

    /// <summary>
    /// The address, hashed, because the unique index has to be on something narrow.
    ///
    /// <para>SQL Server caps a non-clustered index key at 1,700 bytes. A portfolio id is sixteen
    /// of those and <c>nvarchar(2048)</c> is four thousand more, so a unique index over
    /// (PortfolioId, Url) is 4,112 - and the failure is not where it looks. SQL Server creates
    /// such an index with a warning nobody reads, so the migration applies and the deploy is
    /// green; it then refuses the individual INSERT whose key actually exceeds the limit, with
    /// error 1946. The table would have worked for short addresses and failed for any URL past
    /// about 842 characters, which is the length a store listing or an embed reaches, months
    /// after the deploy that looked fine.</para>
    ///
    /// <para>Lower-cased before hashing, so the index agrees with the case-insensitive comparison
    /// the checker uses when it matches a stored row to a cited link. If they disagreed, the same
    /// link written two ways would be two rows, each counting failures separately, and neither
    /// would ever reach the threshold that tells the owner.</para>
    /// </summary>
    public string UrlHash { get; private set; } = string.Empty;

    public static string HashOf(string url) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(url.Trim().ToLowerInvariant())));

    public int Id { get; private set; }

    public PortfolioId PortfolioId { get; private set; }

    /// <summary>The address as the owner wrote it, which is what any message about it must say.</summary>
    public string Url { get; private set; } = string.Empty;

    /// <summary>Where in the portfolio it is cited - "a repository link", "a store page" - so the
    /// owner can find it without hunting.</summary>
    public string Where { get; private set; } = string.Empty;

    public DateTimeOffset? LastCheckedAt { get; private set; }
    public int LastStatus { get; private set; }
    public int ConsecutiveFailures { get; private set; }

    /// <summary>When the owner was told. Cleared the moment it answers again, so a link that comes
    /// back and dies later is reported twice rather than once.</summary>
    public DateTimeOffset? ReportedAt { get; private set; }

    /// <summary>
    /// Records an answer and says whether this is the moment to tell somebody.
    ///
    /// <para>True exactly once per stretch of being dead: on the check that reaches the threshold,
    /// and not again until it has answered in between.</para>
    /// </summary>
    public bool Record(bool reachable, int status, string where, DateTimeOffset at)
    {
        LastCheckedAt = at;
        LastStatus = status;
        Where = where;

        if (reachable)
        {
            ConsecutiveFailures = 0;
            ReportedAt = null;
            return false;
        }

        ConsecutiveFailures++;

        if (ConsecutiveFailures < FailuresBeforeReporting || ReportedAt is not null) return false;

        ReportedAt = at;
        return true;
    }
}
