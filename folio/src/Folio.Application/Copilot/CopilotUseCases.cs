using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Application.Sharing;
using Folio.Domain.Common;
using Folio.Domain.Feedbacks;
using Folio.Domain.Work.Facets;

namespace Folio.Application.Copilot;

/// <summary>SPEC 16.3: this week against last, and what is worth the owner's attention, on demand.</summary>
public sealed record GetInsightsQuery(Guid ActorId, Guid PortfolioId, int? Days = null) : IQuery<CopilotInsightsDto>;

public sealed class GetInsightsHandler : IQueryHandler<GetInsightsQuery, CopilotInsightsDto>
{
    public const int DefaultDays = 14;

    private readonly IPortfolioRepository _portfolios;
    private readonly IVisitRollupRepository _rollups;
    private readonly IFeedbackRepository _feedback;
    private readonly IDateTimeProvider _clock;

    public GetInsightsHandler(IPortfolioRepository portfolios, IVisitRollupRepository rollups, IFeedbackRepository feedback, IDateTimeProvider clock)
    {
        _portfolios = portfolios;
        _rollups = rollups;
        _feedback = feedback;
        _clock = clock;
    }

    public async Task<Result<CopilotInsightsDto>> Handle(GetInsightsQuery q, CancellationToken ct)
    {
        var portfolio = await PortfolioAccess.ForOwner(_portfolios, q.PortfolioId, q.ActorId, ct);
        if (portfolio.IsFailure) return Result<CopilotInsightsDto>.Fail(portfolio.Error);

        var days = Math.Clamp(q.Days ?? DefaultDays, 7, 90);
        var today = DateOnly.FromDateTime(_clock.UtcNow.UtcDateTime);
        var weekStart = Digests.WeekStartOf(today);

        var window = await _rollups.ListBetween(portfolio.Value.Id, today.AddDays(-(days - 1)), today, ct);
        var thisWeek = await _rollups.ListBetween(portfolio.Value.Id, weekStart, weekStart.AddDays(6), ct);
        var lastWeek = await _rollups.ListBetween(portfolio.Value.Id, weekStart.AddDays(-7), weekStart.AddDays(-1), ct);
        var pending = await _feedback.CountPending(portfolio.Value.Id, ct);

        return Result<CopilotInsightsDto>.Ok(new CopilotInsightsDto(
            Digests.Build(weekStart, thisWeek, lastWeek, pending),
            Insights.From(window, pending, days)));
    }
}

/// <summary>SPEC 16.3: a reply drafted for the owner to edit and post; nothing is posted here.</summary>
public sealed record DraftFeedbackReplyQuery(Guid ActorId, Guid FeedbackId) : IQuery<ReplyDraftDto>;

public sealed class DraftFeedbackReplyHandler : IQueryHandler<DraftFeedbackReplyQuery, ReplyDraftDto>
{
    private readonly IFeedbackRepository _feedback;
    private readonly IPortfolioRepository _portfolios;
    private readonly IReplyDrafter _drafter;

    public DraftFeedbackReplyHandler(IFeedbackRepository feedback, IPortfolioRepository portfolios, IReplyDrafter drafter)
    {
        _feedback = feedback;
        _portfolios = portfolios;
        _drafter = drafter;
    }

    public async Task<Result<ReplyDraftDto>> Handle(DraftFeedbackReplyQuery q, CancellationToken ct)
    {
        var feedback = await _feedback.GetById(new FeedbackId(q.FeedbackId), ct);
        if (feedback is null) return Result<ReplyDraftDto>.Fail(ApplicationErrors.FeedbackNotFound);

        var portfolio = await _portfolios.GetById(feedback.PortfolioId, ct);
        if (portfolio is null) return Result<ReplyDraftDto>.Fail(ApplicationErrors.PortfolioNotFound);
        if (portfolio.OwnerId.Value != q.ActorId) return Result<ReplyDraftDto>.Fail(ApplicationErrors.PortfolioForbidden);

        var owner = portfolio.Profile.FullName;
        var drafted = _drafter.IsAvailable ? await _drafter.Draft(feedback, owner, ct) : null;

        return Result<ReplyDraftDto>.Ok(drafted is { Length: > 0 }
            ? new ReplyDraftDto(drafted, "model")
            : new ReplyDraftDto(ReplyDrafts.Template(feedback, owner), "template"));
    }
}

/// <summary>
/// SPEC 12.3: the vacancy's text in, the pieces that answer it out, and a share link made for
/// the interview with those pieces first. <paramref name="Create"/> false is the preview: the
/// matches without the link, for the owner to look at before anything is minted.
/// </summary>
public sealed record PrepareInterviewCommand(
    Guid ActorId, Guid PortfolioId, string JobText, string? Label = null, bool Create = true, int Days = 30)
    : ICommand<InterviewPrepDto>;

public sealed class PrepareInterviewHandler : ICommandHandler<PrepareInterviewCommand, InterviewPrepDto>
{
    private readonly IPortfolioRepository _portfolios;
    private readonly IWorkItemRepository _work;
    private readonly ITechnologyRepository _technologies;
    private readonly ICommandHandler<CreateShareLinkCommand, ShareLinkCreatedDto> _links;
    private readonly IDateTimeProvider _clock;

    public PrepareInterviewHandler(
        IPortfolioRepository portfolios, IWorkItemRepository work, ITechnologyRepository technologies,
        ICommandHandler<CreateShareLinkCommand, ShareLinkCreatedDto> links, IDateTimeProvider clock)
    {
        _portfolios = portfolios;
        _work = work;
        _technologies = technologies;
        _links = links;
        _clock = clock;
    }

    public async Task<Result<InterviewPrepDto>> Handle(PrepareInterviewCommand c, CancellationToken ct)
    {
        var portfolio = await PortfolioAccess.ForOwner(_portfolios, c.PortfolioId, c.ActorId, ct);
        if (portfolio.IsFailure) return Result<InterviewPrepDto>.Fail(portfolio.Error);

        var terms = InterviewMatcher.Terms(c.JobText);
        if (terms.Count == 0)
            return Result<InterviewPrepDto>.Fail(new Error("copilot.job_text_required",
                "Paste the vacancy's text; a few words of it are enough to match the work against."));

        var published = await _work.ListAll(portfolio.Value.Id, publishedOnly: true, ct);
        var ids = published.SelectMany(w => w.Facets.OfType<CodeFacet>().SelectMany(f => f.TechStack)).Distinct().ToList();
        var names = (await _technologies.GetByIds(ids, ct)).ToDictionary(t => t.Id, t => t.Name);

        var matches = InterviewMatcher.Match(terms, published,
            w => w.Facets.OfType<CodeFacet>().SelectMany(f => f.TechStack)
                .Select(id => names.TryGetValue(id, out var n) ? n : null).Where(n => n is not null).ToList()!);

        if (matches.Count == 0)
            return Result<InterviewPrepDto>.Fail(new Error("copilot.no_match",
                "Nothing published matches the vacancy's words; the link would show everything, which is the plain link."));

        if (!c.Create) return Result<InterviewPrepDto>.Ok(new InterviewPrepDto(terms, matches, null, null, null));

        var label = string.IsNullOrWhiteSpace(c.Label) ? LabelFrom(c.JobText) : c.Label.Trim();
        var days = Math.Clamp(c.Days, 1, 365);
        var link = await _links.Handle(new CreateShareLinkCommand(
            c.ActorId, c.PortfolioId, label, _clock.UtcNow.AddDays(days),
            matches.Select(m => m.Id).ToList(),
            $"Prepared for {label}: the pieces closest to what the role asks for, first.",
            "Recruiter"), ct);
        if (link.IsFailure) return Result<InterviewPrepDto>.Fail(link.Error);

        return Result<InterviewPrepDto>.Ok(new InterviewPrepDto(terms, matches, link.Value.ShareLinkId, link.Value.Url, label));
    }

    /// <summary>The first line of the vacancy, which is nearly always its title, capped to a label.</summary>
    public static string LabelFrom(string jobText)
    {
        var first = (jobText ?? string.Empty).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .FirstOrDefault(l => l.Length > 0) ?? "Interview";
        return first.Length <= 80 ? first : first[..80];
    }
}
