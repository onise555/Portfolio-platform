using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Domain.Common;
using Folio.Domain.Sharing;

namespace Folio.Application.Sharing;

public sealed record UpdateShareLinkCommand(
    Guid ActorId, Guid ShareLinkId, string Label, DateTimeOffset ExpiresAt,
    IReadOnlyList<Guid> HighlightedWorkItems, string? IntroMessage, string Lens,
    // Null leaves the pitch as it is, rather than clearing it - an editor changing an expiry
    // has no reason to carry the owner's own words, and losing them to an omission would be
    // worse than being unable to blank them in one call.
    string? Headline = null, string? Bio = null,
    // The same rule for the owner's private note: null leaves it, an empty string clears it.
    string? PrivateNote = null) : ICommand<bool>;

/// <summary>
/// Completes the share-link lifecycle. Editing keeps the token, so a link already sent can be
/// extended, re-aimed at different work, or given a better intro without breaking the URL that
/// is sitting in someone's inbox.
/// </summary>
public sealed class UpdateShareLinkHandler : ShareLinkCommandHandler<UpdateShareLinkCommand>
{
    private readonly IDateTimeProvider _clock;

    public UpdateShareLinkHandler(
        IShareLinkRepository links, IPortfolioRepository portfolios, IUnitOfWork uow, IDateTimeProvider clock)
        : base(links, portfolios, uow) => _clock = clock;

    protected override Guid ActorOf(UpdateShareLinkCommand c) => c.ActorId;
    protected override Guid LinkOf(UpdateShareLinkCommand c) => c.ShareLinkId;

    protected override Result Apply(ShareLink link, UpdateShareLinkCommand c)
    {
        var lens = Mapping.ToEnum<AudienceLens>(c.Lens, "sharelink.lens");
        if (lens.IsFailure) return lens;

        Pitch? pitch = null;
        if (c.Headline is not null || c.Bio is not null)
        {
            var built = Pitch.Create(c.Headline, c.Bio);
            if (built.IsFailure) return built;
            pitch = built.Value;
        }

        return link.Update(c.Label, c.ExpiresAt, _clock,
            c.HighlightedWorkItems.Select(id => new WorkItemId(id)).ToList(),
            c.IntroMessage, lens.Value, pitch, c.PrivateNote);
    }
}
