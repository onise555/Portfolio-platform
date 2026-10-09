using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;
using Folio.Domain.Sharing;

namespace Folio.Application.Sharing;

/// <summary>
/// A draft preview of one piece, for the owner to open on a phone or send to one person before
/// publishing - without making a share link that then sits in the list of links they sent.
///
/// <para>A share link underneath (<see cref="ShareLink.ForPreview"/>), so every public share
/// route already accepts it: scoped to the piece, drafts included, twenty-four hours. Each call
/// mints a new one; an old preview simply expires.</para>
/// </summary>
public sealed record CreateDraftPreviewCommand(Guid ActorId, Guid WorkItemId) : ICommand<DraftPreviewDto>;

public sealed class CreateDraftPreviewHandler : ICommandHandler<CreateDraftPreviewCommand, DraftPreviewDto>
{
    private readonly IWorkItemRepository _work;
    private readonly IPortfolioRepository _portfolios;
    private readonly IShareLinkRepository _links;
    private readonly IUnitOfWork _uow;
    private readonly IDateTimeProvider _clock;

    public CreateDraftPreviewHandler(
        IWorkItemRepository work, IPortfolioRepository portfolios, IShareLinkRepository links,
        IUnitOfWork uow, IDateTimeProvider clock)
    {
        _work = work;
        _portfolios = portfolios;
        _links = links;
        _uow = uow;
        _clock = clock;
    }

    public async Task<Result<DraftPreviewDto>> Handle(CreateDraftPreviewCommand c, CancellationToken ct)
    {
        var item = await WorkItemAccess.ForDraftEditor(_work, _portfolios, c.WorkItemId, c.ActorId, ct);
        if (item.IsFailure) return Result<DraftPreviewDto>.Fail(item.Error);

        var issued = ShareLink.ForPreview(item.Value.PortfolioId, item.Value.Id, _clock, new UserId(c.ActorId));
        if (issued.IsFailure) return Result<DraftPreviewDto>.Fail(issued.Error);

        _links.Add(issued.Value.Link);
        await _uow.SaveChangesAsync(ct);

        return Result<DraftPreviewDto>.Ok(new DraftPreviewDto(
            issued.Value.Plaintext, $"/s/{issued.Value.Plaintext}", issued.Value.Link.ExpiresAt));
    }
}

/// <summary>
/// Whether a token opens, without opening it: 200 while it does, 404 for a token that never
/// existed, 410 for one expired or revoked - the distinction the server rendering /s/{token}
/// needs to send the right status, which the opening route makes only after counting a view.
/// Reads nothing behind the link and records nothing.
/// </summary>
public sealed record GetShareLinkStatusQuery(string Token) : IQuery<ShareLinkStatusDto>;

public sealed class GetShareLinkStatusHandler : IQueryHandler<GetShareLinkStatusQuery, ShareLinkStatusDto>
{
    private readonly IShareLinkRepository _links;
    private readonly IDateTimeProvider _clock;

    public GetShareLinkStatusHandler(IShareLinkRepository links, IDateTimeProvider clock)
    {
        _links = links;
        _clock = clock;
    }

    public async Task<Result<ShareLinkStatusDto>> Handle(GetShareLinkStatusQuery q, CancellationToken ct)
    {
        var link = await _links.GetByToken(q.Token, ct);
        if (link is null) return Result<ShareLinkStatusDto>.Fail(ApplicationErrors.ShareLinkNotFound);

        // The same refusal, in the same words, that opening an inactive link answers with.
        return link.IsActive(_clock)
            ? Result<ShareLinkStatusDto>.Ok(new ShareLinkStatusDto(true))
            : Result<ShareLinkStatusDto>.Fail(new Error("sharelink.inactive", "This link is expired or revoked."));
    }
}
