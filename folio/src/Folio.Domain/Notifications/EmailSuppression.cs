using Folio.Domain.Common;

namespace Folio.Domain.Notifications;

/// <summary>Why an address stopped being written to. Each one has a different meaning for retrying.</summary>
public enum SuppressionReason
{
    /// <summary>The address does not exist. Permanent; retrying damages the sending reputation.</summary>
    HardBounce,

    /// <summary>Full mailbox, or a server that was briefly unwell. Worth clearing after a while.</summary>
    SoftBounce,

    /// <summary>The recipient pressed "this is spam". The most serious of the three.</summary>
    Complaint,

    /// <summary>The recipient asked not to be written to.</summary>
    Unsubscribed,

    /// <summary>The owner blocked the address by hand.</summary>
    Manual,
}

/// <summary>
/// An address this system will not write to again.
///
/// <para>SPEC 20 opens with the reason: <c>send_cv</c> is dead if the mail lands in spam. A
/// bounce or a complaint that is not acted on is not a one-off failure - mailbox providers score
/// a sender on exactly this, so writing again to an address that already bounced makes every
/// later message less likely to arrive, including the ones to people who wanted them.</para>
///
/// <para>A hard bounce or a complaint is permanent. A soft bounce is not: a full mailbox empties,
/// and a server that was briefly down comes back. Treating the two the same would either keep
/// mailing dead addresses or permanently lose reachable ones.</para>
/// </summary>
public sealed class EmailSuppression : AggregateRoot<EmailSuppressionId>
{
#pragma warning disable CS8618 // EF Core materialization
    private EmailSuppression() { }
#pragma warning restore CS8618

    /// <summary>How long a soft bounce keeps an address quiet before it is worth trying again.</summary>
    public static readonly TimeSpan SoftBounceCooldown = TimeSpan.FromDays(7);

    public const int MaxDetailLength = 500;

    private EmailSuppression(
        EmailSuppressionId id, string address, SuppressionReason reason,
        string? detail, DateTimeOffset suppressedAt, DateTimeOffset? expiresAt)
        : base(id)
    {
        Address = address;
        Reason = reason;
        Detail = detail;
        SuppressedAt = suppressedAt;
        ExpiresAt = expiresAt;
    }

    /// <summary>
    /// Stored lower case. Mailbox names are technically case-sensitive and in practice never
    /// are, and a suppression that missed because of a capital letter would defeat the point.
    /// </summary>
    public string Address { get; private set; }

    public SuppressionReason Reason { get; private set; }

    /// <summary>The provider's own message, kept so a puzzling suppression can be explained.</summary>
    public string? Detail { get; private set; }

    public DateTimeOffset SuppressedAt { get; private set; }

    /// <summary>Null for a permanent suppression. Set only for a soft bounce.</summary>
    public DateTimeOffset? ExpiresAt { get; private set; }

    public bool IsActive(IDateTimeProvider clock) => ExpiresAt is null || clock.UtcNow < ExpiresAt;

    public static Result<EmailSuppression> Create(
        string? address, SuppressionReason reason, string? detail, IDateTimeProvider clock)
    {
        var email = EmailAddress.Create(address);
        if (email.IsFailure) return Result<EmailSuppression>.Fail(email.Error);

        if (detail is { Length: > MaxDetailLength })
            detail = detail[..MaxDetailLength];

        var expires = reason == SuppressionReason.SoftBounce
            ? clock.UtcNow.Add(SoftBounceCooldown)
            : (DateTimeOffset?)null;

        return Result<EmailSuppression>.Ok(new EmailSuppression(
            EmailSuppressionId.New(), email.Value.Value.ToLowerInvariant(),
            reason, detail, clock.UtcNow, expires));
    }

    /// <summary>
    /// Re-suppresses an address that is already on the list. A soft bounce that recurs becomes
    /// a hard one: an address that keeps failing is an address that is gone, whatever the server
    /// said about it the first time.
    /// </summary>
    public Result Escalate(SuppressionReason reason, string? detail, IDateTimeProvider clock)
    {
        if (Reason == SuppressionReason.SoftBounce && reason == SuppressionReason.SoftBounce)
        {
            Reason = SuppressionReason.HardBounce;
            ExpiresAt = null;
        }
        else if (reason != SuppressionReason.SoftBounce)
        {
            Reason = reason;
            ExpiresAt = null;
        }

        Detail = detail is { Length: > MaxDetailLength } ? detail[..MaxDetailLength] : detail;
        SuppressedAt = clock.UtcNow;
        return Result.Ok();
    }

    /// <summary>
    /// Lifted by hand. Only ever the owner's decision: a bounce clears itself by expiring, and
    /// letting anything automatic un-suppress a complaint would undo the one signal that matters.
    /// </summary>
    public Result Lift()
    {
        if (Reason == SuppressionReason.Complaint)
            return Result.Fail(new Error("suppression.complaint",
                "An address that reported spam cannot be un-suppressed."));

        ExpiresAt = SuppressedAt;
        return Result.Ok();
    }
}
