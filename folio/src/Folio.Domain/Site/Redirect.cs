using Folio.Domain.Common;

namespace Folio.Domain.Site;

/// <summary>
/// A redirect the owner wrote, as opposed to one a slug change left behind.
///
/// <para>Those are different things and the system only had the second. A slug redirect is
/// automatic history; this is somebody deciding that an old address from a previous site, a
/// printed card or a talk slide should land somewhere sensible. Only a person knows those
/// exist.</para>
///
/// <para><see cref="HitCount"/> answers the question that otherwise never gets asked: is this
/// still needed. A redirect table nobody prunes becomes a list of guesses about the past.</para>
/// </summary>
public sealed class Redirect : AggregateRoot<RedirectId>
{
#pragma warning disable CS8618 // EF Core materialization
    private Redirect() { }
#pragma warning restore CS8618

    public const int MaxPath = 300;

    private Redirect(
        RedirectId id, PortfolioId portfolioId, string from, string to, int statusCode,
        DateTimeOffset createdAt) : base(id)
    {
        PortfolioId = portfolioId;
        FromPath = from;
        ToPath = to;
        StatusCode = statusCode;
        CreatedAt = createdAt;
    }

    public PortfolioId PortfolioId { get; private set; }
    public string FromPath { get; private set; }
    public string ToPath { get; private set; }

    /// <summary>301 or 302. Permanent is cached by browsers for a long time, so it is a decision.</summary>
    public int StatusCode { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }
    public int HitCount { get; private set; }

    public static Result<Redirect> Create(
        PortfolioId portfolioId, string from, string to, int statusCode, IDateTimeProvider clock)
    {
        var fromPath = NormalisePath(from);
        var toPath = NormalisePath(to);

        if (fromPath is null) return Fail("redirect.from", "A source path is required.");
        if (toPath is null) return Fail("redirect.to", "A destination path is required.");

        if (statusCode is not (301 or 302))
            return Fail("redirect.status", "A redirect is 301 or 302.");

        // A redirect to itself is a loop, and it is easy to create by editing one half of a pair.
        if (string.Equals(fromPath, toPath, StringComparison.OrdinalIgnoreCase))
            return Fail("redirect.loop", "A redirect cannot point at itself.");

        return Result<Redirect>.Ok(
            new Redirect(RedirectId.New(), portfolioId, fromPath, toPath, statusCode, clock.UtcNow));
    }

    public Result RecordHit()
    {
        HitCount++;
        return Result.Ok();
    }

    public Result Retarget(string to, int statusCode)
    {
        var toPath = NormalisePath(to);

        if (toPath is null)
            return Result.Fail(new Error("redirect.to", "A destination path is required."));
        if (statusCode is not (301 or 302))
            return Result.Fail(new Error("redirect.status", "A redirect is 301 or 302."));
        if (string.Equals(FromPath, toPath, StringComparison.OrdinalIgnoreCase))
            return Result.Fail(new Error("redirect.loop", "A redirect cannot point at itself."));

        ToPath = toPath;
        StatusCode = statusCode;
        return Result.Ok();
    }

    /// <summary>
    /// Leading slash, no trailing slash, lower case. Two spellings of one path would be two rows,
    /// and whichever the visitor typed would be the one that was not there.
    ///
    /// Public because a lookup has to spell the path exactly as the write did. A second copy of
    /// this rule anywhere would drift the day the rule changes, and the symptom would be a
    /// redirect that exists but never matches.
    /// </summary>
    public static string? NormalisePath(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;

        var path = raw.Trim().ToLowerInvariant();
        if (path[0] != '/') path = "/" + path;
        if (path.Length > 1) path = path.TrimEnd('/');
        if (path.Length is 0 or > MaxPath) return null;

        return path;
    }

    private static Result<Redirect> Fail(string code, string message) =>
        Result<Redirect>.Fail(new Error(code, message));
}
