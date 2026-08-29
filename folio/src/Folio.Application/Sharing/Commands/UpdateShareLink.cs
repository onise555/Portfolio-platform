using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Domain.Common;
using Folio.Domain.Sharing;

namespace Folio.Application.Sharing;

public sealed record UpdateShareLinkCommand(
    Guid ActorId, Guid ShareLinkId, string Label, DateTimeOffset ExpiresAt,
    IReadOnlyList<Guid> HighlightedWorkItems, string? IntroMessage, string Lens) : ICommand<bool>;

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

        return link.Update(c.Label, c.ExpiresAt, _clock,
            c.HighlightedWorkItems.Select(id => new WorkItemId(id)).ToList(),
            c.IntroMessage, lens.Value);
    }
}
