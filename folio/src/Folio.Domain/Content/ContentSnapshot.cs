using System.Security.Cryptography;
using System.Text;
using Folio.Domain.Common;
using Folio.Domain.Presentation;

namespace Folio.Domain.Content;

/// <summary>
/// A full copy of a work item or a portfolio, written on publish so the edit that follows can be
/// undone.
///
/// <para>The copy is whole rather than a diff. Undo has to work when the thing being restored has
/// been republished a dozen times since, and a chain of diffs only restores while every link in
/// it survives; two megabytes of JSON is the cheaper side of that trade.</para>
///
/// <para><see cref="PayloadHash"/> is computed here and is not a parameter. A caller that could
/// pass a hash could pass the wrong one, and a hash that does not describe its payload is worse
/// than none: the question it exists to answer, whether this publish is identical to the last,
/// would then be answered confidently and wrongly, and a real edit would be discarded as a
/// duplicate.</para>
///
/// <para>Retention is not implemented here on purpose. How many revisions are kept, and for how
/// long, depends on the account and on what else is already stored, neither of which one snapshot
/// can see. That policy belongs to the handler that writes these; do not add pruning to this
/// type.</para>
/// </summary>
public sealed class ContentSnapshot : AggregateRoot<SnapshotId>
{
#pragma warning disable CS8618 // EF Core materialization
    private ContentSnapshot() { }
#pragma warning restore CS8618

    public const int MaxPayloadLength = 2_000_000;
    public const int MaxLabelLength = 80;

    private ContentSnapshot(
        SnapshotId id, WorkItemId? workItem, PortfolioId? portfolio, PresentationProfileId? profile,
        int revision, string payload, string payloadHash, UserId author, string? label,
        DateTimeOffset createdAt) : base(id)
    {
        WorkItem = workItem;
        Portfolio = portfolio;
        Profile = profile;
        Revision = revision;
        Payload = payload;
        PayloadHash = payloadHash;
        Author = author;
        Label = label;
        CreatedAt = createdAt;
    }

    /// <summary>The work item this copies, when it copies one. Null when it copies a portfolio.</summary>
    public WorkItemId? WorkItem { get; private set; }

    /// <summary>The portfolio this copies, when it copies one. Null when it copies a work item.</summary>
    public PortfolioId? Portfolio { get; private set; }

    /// <summary>
    /// The theme this copies, when it copies one.
    ///
    /// <para>BUILD-PLAN L8, and the argument is in <c>PortfolioContent</c>'s own comment: a
    /// portfolio snapshot deliberately leaves the theme out, because the theme is a separate
    /// aggregate the owner may have edited since. That is the right call for the portfolio and it
    /// left the theme with no history at all — a bad palette changes every page at once and
    /// nothing could put it back.</para>
    /// </summary>
    public PresentationProfileId? Profile { get; private set; }

    /// <summary>
    /// Counts from 1 and moves one at a time, so the history of a thing reads as a list with no
    /// gaps. A missing number is therefore a lost snapshot rather than a numbering style.
    /// </summary>
    public int Revision { get; private set; }

    /// <summary>The full JSON copy, exactly what a restore writes back.</summary>
    public string Payload { get; private set; }

    /// <summary>
    /// SHA-256 of <see cref="Payload"/> as lowercase hex. It turns "has anything actually
    /// changed" into a 64-character comparison instead of a two-megabyte one, which is what
    /// stops a publish that edited nothing from being stored again.
    /// </summary>
    public string PayloadHash { get; private set; }

    /// <summary>Who published the version this preserves, which is who undo answers to.</summary>
    public UserId Author { get; private set; }

    /// <summary>
    /// An optional human name for the version, such as "before the rewrite". Revision numbers
    /// tell you the order; only a label tells you which one you actually want back.
    /// </summary>
    public string? Label { get; private set; }

    /// <summary>
    /// Taken from the caller's clock rather than read here, so a test can place a history in time
    /// and an import can keep the dates it came with.
    /// </summary>
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>
    /// Copies a work item. Separate from <see cref="ForPortfolio"/> rather than one method over a
    /// nullable pair, because a pair lets a caller pass both targets or neither, and a snapshot
    /// pointing at nothing is a row nothing can ever restore.
    /// </summary>
    public static Result<ContentSnapshot> ForWorkItem(
        WorkItemId workItem, int revision, string payload, UserId author,
        IDateTimeProvider clock, string? label = null) =>
        Create(workItem, null, null, revision, payload, author, clock, label);

    /// <summary>Copies a portfolio. The work item form is <see cref="ForWorkItem"/>.</summary>
    public static Result<ContentSnapshot> ForPortfolio(
        PortfolioId portfolio, int revision, string payload, UserId author,
        IDateTimeProvider clock, string? label = null) =>
        Create(null, portfolio, null, revision, payload, author, clock, label);

    /// <summary>Copies a theme, so a palette can be put back the way it was.</summary>
    public static Result<ContentSnapshot> ForProfile(
        PresentationProfileId profile, int revision, string payload, UserId author,
        IDateTimeProvider clock, string? label = null) =>
        Create(null, null, profile, revision, payload, author, clock, label);

    private static Result<ContentSnapshot> Create(
        WorkItemId? workItem, PortfolioId? portfolio, PresentationProfileId? profile,
        int revision, string payload,
        UserId author, IDateTimeProvider clock, string? label)
    {
        // Unreachable through the three factories, and kept anyway: they are the guard, and this
        // is what the guard is guarding. A fourth caller added later, or a row materialised with
        // two columns filled, fails here instead of becoming a snapshot nothing can restore.
        //
        // Counted rather than compared, because the pairwise version of this check was already
        // the kind of expression that stops being read once there are three of them.
        var targets = (workItem.HasValue ? 1 : 0)
                      + (portfolio.HasValue ? 1 : 0)
                      + (profile.HasValue ? 1 : 0);

        if (targets != 1)
            return Fail(new Error("snapshot.target",
                "A snapshot copies exactly one of a work item, a portfolio or a theme."));

        if (revision < 1)
            return Fail(new Error("snapshot.revision", "Revision numbers start at 1."));

        if (string.IsNullOrWhiteSpace(payload))
            return Fail(new Error("snapshot.payload", "A snapshot with no payload restores nothing."));

        var body = payload.Trim();
        if (body.Length > MaxPayloadLength)
            return Fail(new Error("snapshot.payload", $"Payload is at most {MaxPayloadLength} chars."));

        var check = ValidateLabel(label);
        if (check.IsFailure) return Fail(check.Error);

        return Result<ContentSnapshot>.Ok(new ContentSnapshot(
            SnapshotId.New(), workItem, portfolio, profile, revision, body, HashOf(body),
            author, Clean(label), clock.UtcNow));
    }

    /// <summary>
    /// Whether two snapshots hold the same content. Compares hashes, never payloads: a publish
    /// that changed nothing is the ordinary case, and it should cost 64 characters to notice.
    /// </summary>
    public bool HasSamePayloadAs(ContentSnapshot other) =>
        other is not null && string.Equals(PayloadHash, other.PayloadHash, StringComparison.Ordinal);

    /// <summary>
    /// Renames the version. The payload and its hash are deliberately untouched: what a version
    /// is called is a note to whoever is choosing between versions, not part of the content, and
    /// renaming one must not make it look like a different publish.
    /// </summary>
    public Result Relabel(string? label)
    {
        var check = ValidateLabel(label);
        if (check.IsFailure) return check;

        Label = Clean(label);
        return Result.Ok();
    }

    private static Result ValidateLabel(string? label) =>
        label is not null && label.Trim().Length > MaxLabelLength
            ? Result.Fail(new Error("snapshot.label", $"Label is at most {MaxLabelLength} chars."))
            : Result.Ok();

    /// <summary>
    /// Lowercase hex, fixed here rather than left to the call site: the value is compared as a
    /// string, so one casing chosen once is what keeps two hashes of one payload equal.
    /// </summary>
    private static string HashOf(string payload) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(payload))).ToLowerInvariant();

    private static Result<ContentSnapshot> Fail(Error error) => Result<ContentSnapshot>.Fail(error);

    private static string? Clean(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
