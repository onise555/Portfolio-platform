using System.Security.Cryptography;
using Folio.Domain.Common;

namespace Folio.Domain.Sharing;

public sealed class ShareLink : AggregateRoot<ShareLinkId>
{
#pragma warning disable CS8618 // EF Core materialization
    private ShareLink() { }
#pragma warning restore CS8618

    public const int MaxHighlighted = 10;

    private readonly List<WorkItemId> _highlighted = new();

    private ShareLink(
        ShareLinkId id, PortfolioId portfolioId, ShareToken token, string label,
        DateTimeOffset expiresAt, string? introMessage, AudienceLens lens, DateTimeOffset createdAt) : base(id)
    {
        PortfolioId = portfolioId;
        Token = token;
        Label = label;
        ExpiresAt = expiresAt;
        IntroMessage = introMessage;
        Lens = lens;
        CreatedAt = createdAt;
    }

    public PortfolioId PortfolioId { get; private set; }
    public ShareToken Token { get; private set; }
    public string Label { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
    public DateTimeOffset? RevokedAt { get; private set; }
    public string? IntroMessage { get; private set; }
    public AudienceLens Lens { get; private set; }
    public int ViewCount { get; private set; }
    public DateTimeOffset? LastViewedAt { get; private set; }

    public IReadOnlyList<WorkItemId> Highlighted => _highlighted;

    public static Result<ShareLink> Create(
        PortfolioId portfolioId, string label, DateTimeOffset expiresAt, IDateTimeProvider clock,
        IReadOnlyList<WorkItemId>? highlighted = null, string? introMessage = null,
        AudienceLens lens = AudienceLens.None)
    {
        if (string.IsNullOrWhiteSpace(label) || label.Trim().Length > 80)
            return Result<ShareLink>.Fail(new Error("sharelink.label", "Label is required (max 80 chars)."));
        if (expiresAt <= clock.UtcNow)
            return Result<ShareLink>.Fail(new Error("sharelink.expiry", "Expiry must be in the future."));
        if (introMessage is { Length: > 500 })
            return Result<ShareLink>.Fail(new Error("sharelink.intro_long", "Intro message exceeds 500 characters."));

        var items = highlighted ?? Array.Empty<WorkItemId>();
        if (items.Count > MaxHighlighted)
            return Result<ShareLink>.Fail(new Error("sharelink.highlight_limit",
                $"At most {MaxHighlighted} items can be highlighted."));
        if (items.Distinct().Count() != items.Count)
            return Result<ShareLink>.Fail(new Error("sharelink.highlight_duplicate",
                "Highlighted items must be unique."));

        var link = new ShareLink(ShareLinkId.New(), portfolioId, ShareToken.Generate(),
            label.Trim(), expiresAt, introMessage?.Trim(), lens, clock.UtcNow);
        link._highlighted.AddRange(items);
        return Result<ShareLink>.Ok(link);
    }

    /// <summary>
    /// Re-aims an existing link without minting a new token, so a URL already sent keeps working.
    /// A revoked link stays revoked: editing must not be a way to quietly bring one back.
    /// </summary>
    public Result Update(
        string label, DateTimeOffset expiresAt, IDateTimeProvider clock,
        IReadOnlyList<WorkItemId> highlighted, string? introMessage, AudienceLens lens)
    {
        if (RevokedAt is not null)
            return Result.Fail(new Error("sharelink.revoked", "A revoked link cannot be edited."));

        if (string.IsNullOrWhiteSpace(label) || label.Trim().Length > 80)
            return Result.Fail(new Error("sharelink.label", "Label is required (max 80 chars)."));

        if (expiresAt <= clock.UtcNow)
            return Result.Fail(new Error("sharelink.expiry", "Expiry must be in the future."));

        if (introMessage is { Length: > 500 })
            return Result.Fail(new Error("sharelink.intro_long", "Intro message exceeds 500 characters."));

        if (highlighted.Count > MaxHighlighted)
            return Result.Fail(new Error("sharelink.highlight_limit",
                $"At most {MaxHighlighted} items can be highlighted."));

        if (highlighted.Distinct().Count() != highlighted.Count)
            return Result.Fail(new Error("sharelink.highlight_duplicate", "Highlighted items must be unique."));

        var copy = highlighted.ToList();

        Label = label.Trim();
        ExpiresAt = expiresAt;
        IntroMessage = introMessage?.Trim();
        Lens = lens;
        _highlighted.Clear();
        _highlighted.AddRange(copy);

        return Result.Ok();
    }

    public bool IsActive(IDateTimeProvider clock) => RevokedAt is null && ExpiresAt > clock.UtcNow;

    public Result Revoke(IDateTimeProvider clock)
    {
        if (RevokedAt is not null)
            return Result.Fail(new Error("sharelink.revoked", "Link is already revoked."));
        RevokedAt = clock.UtcNow;
        return Result.Ok();
    }

    public Result RecordView(IDateTimeProvider clock)
    {
        if (!IsActive(clock))
            return Result.Fail(new Error("sharelink.inactive", "This link is expired or revoked."));
        ViewCount++;
        LastViewedAt = clock.UtcNow;
        Raise(new ShareLinkOpened(Id, PortfolioId, clock.UtcNow));
        return Result.Ok();
    }
}
