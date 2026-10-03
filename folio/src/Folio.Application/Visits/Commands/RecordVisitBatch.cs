using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;
using Folio.Domain.Visits;

namespace Folio.Application.Visits;

/// <summary>
/// One batch from the browser. <paramref name="Referer"/> and <paramref name="Country"/> are the
/// raw header values; what is kept of them is decided by <see cref="ReferrerHost"/> and
/// <see cref="CountryCode"/>, never here and never by the client.
/// </summary>
public sealed record RecordVisitBatchCommand(
    string PortfolioSlug, string SessionId, DateTimeOffset StartedAt,
    string Device, int ViewportWidth, string? Connection,
    string? Referer, string? Country,
    string? UtmSource, string? UtmMedium, string? UtmCampaign,
    bool Returning,
    IReadOnlyList<PageVisitDto>? Pages,
    IReadOnlyList<InteractionEventDto>? Events) : ICommand<bool>;

/// <summary>
/// Public. Upserts the session by (portfolio, session id), appends the batch, lets the aggregate
/// recompute the score and decide about the alert, then tells the live stream.
///
/// <para>The stream is told after the save, not before: a pulse for a batch the database
/// refused would show the owner a visit that never existed.</para>
/// </summary>
public sealed class RecordVisitBatchHandler : ICommandHandler<RecordVisitBatchCommand, bool>
{
    private readonly IPortfolioRepository _portfolios;
    private readonly IVisitSessionRepository _sessions;
    private readonly IEngagementPolicy _policy;
    private readonly IVisitStream _stream;
    private readonly IUnitOfWork _uow;
    private readonly IDateTimeProvider _clock;

    public RecordVisitBatchHandler(
        IPortfolioRepository portfolios, IVisitSessionRepository sessions, IEngagementPolicy policy,
        IVisitStream stream, IUnitOfWork uow, IDateTimeProvider clock)
    {
        _portfolios = portfolios;
        _sessions = sessions;
        _policy = policy;
        _stream = stream;
        _uow = uow;
        _clock = clock;
    }

    public async Task<Result<bool>> Handle(RecordVisitBatchCommand c, CancellationToken ct)
    {
        var portfolio = await _portfolios.GetBySlug(c.PortfolioSlug, ct);
        if (portfolio is null) return Result<bool>.Fail(ApplicationErrors.PortfolioNotFound);

        var device = Mapping.ToEnum<DeviceClass>(c.Device, "visit.device");
        if (device.IsFailure) return Result<bool>.Fail(device.Error);

        var connection = Mapping.ToOptionalEnum<ConnectionType>(c.Connection, "visit.connection");
        if (connection.IsFailure) return Result<bool>.Fail(connection.Error);

        var utm = UtmParams.Create(c.UtmSource, c.UtmMedium, c.UtmCampaign);
        if (utm.IsFailure) return Result<bool>.Fail(utm.Error);

        var now = _clock.UtcNow;

        var pages = Mapping.All(c.Pages, p => PageVisit.Create(p.Path, p.DwellMs, p.MaxScroll, p.At ?? now));
        if (pages.IsFailure) return Result<bool>.Fail(pages.Error);

        var events = Mapping.All(c.Events, e =>
        {
            var kind = Mapping.ToEnum<InteractionKind>(e.Kind, "visit.event_kind");
            return kind.IsFailure
                ? Result<InteractionEvent>.Fail(kind.Error)
                : InteractionEvent.Create(kind.Value, e.Subject, e.Value, e.At ?? now);
        });
        if (events.IsFailure) return Result<bool>.Fail(events.Error);

        var session = await _sessions.GetBySession(portfolio.Id, c.SessionId, ct);

        if (session is null)
        {
            // A browser clock ahead of ours would make a session start in the future and read as
            // negative age on the dashboard; the server's now is the latest a visit can begin.
            var started = c.StartedAt > now ? now : c.StartedAt;

            var fresh = VisitSession.Start(
                portfolio.Id, c.SessionId, started, CountryCode.Parse(c.Country),
                device.Value, Viewport.Bucket(c.ViewportWidth), connection.Value,
                ReferrerHost.FromReferer(c.Referer), utm.Value, c.Returning);

            if (fresh.IsFailure) return Result<bool>.Fail(fresh.Error);

            session = fresh.Value;
            _sessions.Add(session);
        }

        var recorded = session.Record(pages.Value, events.Value, _policy.Weights, _policy.HighIntentThreshold, _clock);
        if (recorded.IsFailure) return Result<bool>.Fail(recorded.Error);

        await _uow.SaveChangesAsync(ct);

        _stream.Publish(new VisitPulse(
            portfolio.Id.Value, session.CurrentPath ?? "/", session.Country, session.Device.ToString(),
            session.Score, session.HighIntentRaisedAt is not null, now));

        return Result<bool>.Ok(true);
    }
}
